using System.Buffers;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>Finds the best approximate occurrence of a query inside a longer text, so a query with a typo still finds its target.</summary>
/// <remarks>
/// <para>
/// The distance is a Levenshtein distance over the occurrence. Substituting a character, deleting one from the text and inserting one of the query
/// each cost 1. An occurrence that starts at the beginning of the text or right after a whitespace character costs nothing to start, and one that
/// starts inside a word costs 1, so <c>map</c> in <c>level map</c> is at distance 0 and <c>ap</c> is at distance 1. The text after the occurrence
/// is free, so an occurrence also ends anywhere.
/// </para>
/// <para>
/// Where several end positions share the lowest distance, the first wins. Where several alignments that end there share it, the one that starts
/// last wins, so the range is the shortest one and a leading character that the alignment would delete stays out of it.
/// </para>
/// <para>
/// The search takes time proportional to the product of the two lengths and memory proportional to the query, and it allocates nothing for a
/// query of ordinary length. <see cref="FuzzyMatcher"/> scores a query whose characters all appear in order, while this matcher also accepts
/// a missing, an extra or a mistyped character.
/// </para>
/// </remarks>
public static class ApproximateMatcher
{
	// The working rows live on the stack up to this size and come from the shared pool beyond it.
	private const int MaxStackInts = 1024;

	/// <summary>Finds the best approximate occurrence of a query in a text.</summary>
	/// <param name="query">The text to look for. It may be empty, which is found at distance 0.</param>
	/// <param name="text">The text to look in. It may be empty, in which case every character of the query is inserted.</param>
	/// <param name="comparison">
	/// How characters compare: <see cref="StringComparison.Ordinal"/> compares UTF-16 units as they are, and
	/// <see cref="StringComparison.OrdinalIgnoreCase"/> compares the invariant upper case of each unit.
	/// </param>
	/// <returns>
	/// The distance and the range of <paramref name="text"/> that the best occurrence covers. The range is empty at offset 0 when the best occurrence
	/// covers no character, which is the case for an empty query or an empty text.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="query"/> or <paramref name="text"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="comparison"/> is neither <see cref="StringComparison.Ordinal"/> nor <see cref="StringComparison.OrdinalIgnoreCase"/>.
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

		int width = query.Length + 1;
		int[]? rented = null;
		Span<int> rows = width * 4 <= MaxStackInts ? stackalloc int[width * 4] : (rented = ArrayPool<int>.Shared.Rent(width * 4)).AsSpan(0, width * 4);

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

	// The table of the Levenshtein distance has a row per text character and a column per query character. Only the previous row is needed, so two
	// rows of costs live here, each with the start of the best alignment that reaches the cell, which replaces a traceback through the whole table.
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
				textCharacter = char.ToUpperInvariant(textCharacter);

			for (int column = 1; column < width; column++)
			{
				char queryCharacter = query[column - 1];

				if (ignoreCase)
					queryCharacter = char.ToUpperInvariant(queryCharacter);

				int cost = previousCost[column - 1] + (queryCharacter == textCharacter ? 0 : 1);
				int start = previousStart[column - 1];

				Improve(previousCost[column] + 1, previousStart[column], ref cost, ref start);
				Improve(currentCost[column - 1] + 1, currentStart[column - 1], ref cost, ref start);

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
