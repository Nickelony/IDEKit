using System.Buffers;
using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Finds the best approximate occurrence of a query inside a longer text, so a query with a typo still finds its target.</summary>
/// <remarks>
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FuzzyMatchingGuide.md#match-a-query-with-a-typo">fuzzy matching guide</see>
/// owns the cost model and the rules that pick one occurrence among equals. The matcher is stateless and safe to call from several threads.
/// The search takes time proportional to the product of the two lengths and memory proportional to the query, and it allocates nothing for a query
/// of ordinary length.
/// </remarks>
public static class ApproximateMatcher
{
	// The working rows live on the stack up to this size and come from the shared pool beyond it.
	private const int MaxStackInts = 1024;

	// The cost and the start of the previous row and of the current row.
	private const int RowCount = 4;

	/// <summary>Finds the best approximate occurrence of a query in a text.</summary>
	/// <param name="query">The characters to look for, which may differ from their occurrence in <paramref name="text"/> by typos.</param>
	/// <param name="text">The text to search, which the occurrence may start in and end in at any offset.</param>
	/// <param name="comparison">
	/// How characters compare, one UTF-16 unit at a time.
	/// <see cref="StringComparison.OrdinalIgnoreCase"/> agrees with <see cref="string.Equals(string, string, StringComparison)"/> for every pair
	/// of units that are not surrogates, so a character outside the Basic Multilingual Plane matches only in its exact case.
	/// </param>
	/// <returns>
	/// The distance and the range of <paramref name="text"/> that the best occurrence covers. The range is empty at offset
	/// 0 when it covers no character, as for an empty query, an empty text, or a query that resembles nothing in the text. It counts UTF-16 units,
	/// so it can end between the halves of a surrogate pair.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="comparison"/> is neither <see cref="StringComparison.Ordinal"/> nor <see cref="StringComparison.OrdinalIgnoreCase"/>,
	/// or <paramref name="query"/> is too long for its working rows to be allocated.
	/// </exception>
	public static ApproximateMatch Find(string query, string text, StringComparison comparison)
	{
		ArgumentNullException.ThrowIfNull(query);
		ArgumentNullException.ThrowIfNull(text);

		bool ignoreCase = comparison switch
		{
			StringComparison.Ordinal => false,
			StringComparison.OrdinalIgnoreCase => true,
			_ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "The comparison must be Ordinal or OrdinalIgnoreCase."),
		};

		int rowsLength = GetRowsLength(query.Length, nameof(query));
		int[]? rented = null;

		Span<int> rows =
			rowsLength <= MaxStackInts ? stackalloc int[rowsLength] : (rented = ArrayPool<int>.Shared.Rent(rowsLength)).AsSpan(0, rowsLength);

		try
		{
			return Search(query, text, ignoreCase, rows);
		}
		finally
		{
			if (rented is not null)
				ArrayPool<int>.Shared.Return(rented);
		}
	}

	// The rows must fit in one array, which also keeps the product from overflowing.
	private static int GetRowsLength(int queryLength, string queryName)
	{
		if (queryLength >= Array.MaxLength / RowCount)
			throw new ArgumentOutOfRangeException(queryName, queryLength, "The query is too long to search.");

		return (queryLength + 1) * RowCount;
	}

	// The table of the Levenshtein distance has a row per text character and a column per query character. Only the previous row is needed, so two
	// rows of costs live here, each with the start of the best alignment that reaches the cell, so the range needs no traceback.
	private static ApproximateMatch Search(string query, string text, bool ignoreCase, Span<int> rows)
	{
		int width = query.Length + 1;

		Span<int> previousCost = rows[..width];
		Span<int> previousStart = rows[width..(width * 2)];
		Span<int> currentCost = rows[(width * 2)..(width * 3)];
		Span<int> currentStart = rows[(width * 3)..];

		// Row 0 holds the occurrences that start at the beginning of the text; each query character before the first text character is inserted.
		for (int column = 0; column < width; column++)
		{
			previousCost[column] = column;
			previousStart[column] = 0;
		}

		int bestDistance = previousCost[width - 1];
		int bestStart = 0;
		int bestEnd = 0;

		for (int row = 1; row <= text.Length; row++)
		{
			char textCharacter = text[row - 1];

			// An occurrence that starts after this character costs nothing after whitespace and 1 inside a word.
			currentCost[0] = char.IsWhiteSpace(textCharacter) ? 0 : 1;
			currentStart[0] = row;

			if (ignoreCase)
				textCharacter = FoldCase(textCharacter);

			for (int column = 1; column < width; column++)
			{
				char queryCharacter = query[column - 1];

				if (ignoreCase)
					queryCharacter = FoldCase(queryCharacter);

				int cost = previousCost[column - 1] + (queryCharacter == textCharacter ? 0 : 1);
				int start = previousStart[column - 1];

				Improve(candidateCost: previousCost[column] + 1, candidateStart: previousStart[column], ref cost, ref start);
				Improve(candidateCost: currentCost[column - 1] + 1, candidateStart: currentStart[column - 1], ref cost, ref start);

				currentCost[column] = cost;
				currentStart[column] = start;
			}

			// A strict comparison keeps the first end among equal distances.
			if (currentCost[width - 1] < bestDistance)
			{
				bestDistance = currentCost[width - 1];
				bestStart = currentStart[width - 1];
				bestEnd = row;
			}

			Span<int> finishedCost = currentCost;
			Span<int> finishedStart = currentStart;

			currentCost = previousCost;
			currentStart = previousStart;
			previousCost = finishedCost;
			previousStart = finishedStart;
		}

		return new ApproximateMatch(bestDistance, new MatchRange(bestStart, bestEnd - bestStart));
	}

	// Two units fold to the same value exactly when string.Equals with OrdinalIgnoreCase calls them equal. The invariant upper case matches it for
	// every unit except the long s, which the invariant upper case maps to S while string.Equals keeps it apart; a surrogate folds to itself.
	[MethodImpl(MethodImplOptions.AggressiveInlining)]
	private static char FoldCase(char character) => character == '\x017F' ? character : char.ToUpperInvariant(character);

	// Takes a candidate path into a cell when it is cheaper, or when it costs the same and starts later.
	private static void Improve(int candidateCost, int candidateStart, ref int cost, ref int start)
	{
		if (candidateCost < cost || (candidateCost == cost && candidateStart > start))
		{
			cost = candidateCost;
			start = candidateStart;
		}
	}
}
