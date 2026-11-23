using System.Buffers;

namespace Nickelony.Toolkit.FuzzyMatching;

/// <summary>
/// Measures how many edits turn one whole string into another, so a host can tell how close a typed name is to a known one.
/// </summary>
/// <remarks>
/// <para>
/// The distance is the optimal string alignment distance: an insertion, a deletion, a substitution and the swap of
/// two neighboring characters each cost 1, so <c>tset</c> is one edit from <c>test</c>, where the Levenshtein
/// distance counts two. No substring is edited twice, so <c>ca</c> to <c>abc</c> costs 3, as it does not in the
/// unrestricted Damerau-Levenshtein distance.
/// </para>
/// <para>
/// Both strings are compared as a whole, which makes this the counterpart of <see cref="ApproximateMatcher"/>, where
/// the query may match a part of a longer text. The calculation visits only the cells within the bound of the diagonal
/// and stops as soon as no alignment can stay within it, so it takes time proportional to the length of the strings
/// times the bound and allocates nothing for a string of ordinary length.
/// </para>
/// <para>
/// The calculator is stateless and safe to call from several threads. Each character compares as one UTF-16
/// unit, so a swap of the two halves of a surrogate pair costs 1, as any other swap of neighboring units does.
/// <see cref="StringComparison.OrdinalIgnoreCase"/> folds the case of each unit on its own, so two characters above
/// the Basic Multilingual Plane that differ only in case, such as U+10400 and U+10428, are one substitution apart,
/// although <see cref="string.Equals(string, string, StringComparison)"/> reports them as equal.
/// </para>
/// </remarks>
public static class EditDistanceCalculator
{
	// The working rows live on the stack up to this size and come from the shared pool beyond it.
	private const int MaxStackInts = 1024;

	// The table needs the row above, the row two above for a swap, and the row being filled.
	private const int RowCount = 3;

	/// <summary>Measures the edit distance of two strings when it is within a bound.</summary>
	/// <param name="source">The first string, such as the text the user typed.</param>
	/// <param name="target">The second string, such as a known name.</param>
	/// <param name="maxDistance">
	/// The largest distance of interest, which is not negative; <c>0</c> asks whether the strings are equal.
	/// </param>
	/// <param name="comparison">
	/// The comparison, which is <see cref="StringComparison.Ordinal"/> or
	/// <see cref="StringComparison.OrdinalIgnoreCase"/>; the second folds each UTF-16 unit on its own, so it differs
	/// from <see cref="string.Equals(string, string, StringComparison)"/> above the Basic Multilingual Plane.
	/// </param>
	/// <param name="distance">
	/// The edit distance when the method returns <see langword="true"/>, and <c>0</c> otherwise.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the distance is at most <paramref name="maxDistance"/>; <see langword="false"/> when
	/// it is larger, in which case the calculation stopped early and the true distance is not known.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="source"/> or <paramref name="target"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="maxDistance"/> is negative, or <paramref name="comparison"/> is neither
	/// <see cref="StringComparison.Ordinal"/> nor <see cref="StringComparison.OrdinalIgnoreCase"/>.
	/// </exception>
	public static bool TryCalculate(string source, string target, int maxDistance, StringComparison comparison, out int distance)
	{
		ArgumentNullException.ThrowIfNull(source);
		ArgumentNullException.ThrowIfNull(target);

		ArgumentOutOfRangeException.ThrowIfNegative(maxDistance);

		bool ignoreCase = comparison switch
		{
			StringComparison.Ordinal => false,
			StringComparison.OrdinalIgnoreCase => true,
			_ => throw new ArgumentOutOfRangeException(nameof(comparison), comparison, "The comparison must be Ordinal or OrdinalIgnoreCase."),
		};

		distance = 0;

		// A distance never exceeds the longer length, so a larger bound adds nothing, and clamping it keeps the sentinel below from overflowing.
		int bound = Math.Min(maxDistance, Math.Max(source.Length, target.Length));

		if (Math.Abs(source.Length - target.Length) > bound)
			return false;

		if (source.Length == 0 || target.Length == 0)
		{
			distance = Math.Max(source.Length, target.Length);
			return true;
		}

		int rowsLength = (target.Length + 1) * RowCount;
		int[]? rented = null;

		Span<int> rows =
			rowsLength <= MaxStackInts ? stackalloc int[rowsLength] : (rented = ArrayPool<int>.Shared.Rent(rowsLength)).AsSpan(0, rowsLength);

		try
		{
			int calculated = Calculate(source, target, bound, ignoreCase, rows);

			if (calculated > bound)
				return false;

			distance = calculated;
			return true;
		}
		finally
		{
			if (rented is not null)
				ArrayPool<int>.Shared.Return(rented);
		}
	}

	// A table cell holds the distance between a prefix of the source and a prefix of the target. Only a cell within the bound of the diagonal can
	// hold a value within it, so every other cell counts as one past the bound, and the three rows rotate instead of the table being kept whole.
	private static int Calculate(string source, string target, int bound, bool ignoreCase, Span<int> rows)
	{
		int width = target.Length + 1;
		int beyond = bound + 1;

		Span<int> older = rows[..width];
		Span<int> previous = rows[width..(width * 2)];
		Span<int> current = rows[(width * 2)..];

		for (int column = 0; column < width; column++)
			previous[column] = Math.Min(column, beyond);

		int previousRowMinimum = 0;

		for (int row = 1; row <= source.Length; row++)
		{
			int first = Math.Max(1, row - bound);
			int last = Math.Min(target.Length, row + bound);

			current[0] = Math.Min(row, beyond);

			// The cells next to the band are read by this row and the next one, so they hold the sentinel instead of a stale value.
			if (first > 1)
				current[first - 1] = beyond;

			if (last < target.Length)
				current[last + 1] = beyond;

			char sourceCharacter = ignoreCase ? CaseFolding.Fold(source[row - 1]) : source[row - 1];
			int rowMinimum = current[0];

			for (int column = first; column <= last; column++)
			{
				char targetCharacter = ignoreCase ? CaseFolding.Fold(target[column - 1]) : target[column - 1];
				int cost = sourceCharacter == targetCharacter ? 0 : 1;

				int value = Math.Min(Math.Min(previous[column] + 1, current[column - 1] + 1), previous[column - 1] + cost);

				if (row > 1 && column > 1 && cost == 1 && SwapsWith(source, target, row, column, ignoreCase))
					value = Math.Min(value, older[column - 2] + 1);

				value = Math.Min(value, beyond);
				current[column] = value;
				rowMinimum = Math.Min(rowMinimum, value);
			}

			// A swap makes a cell depend on the row two above, so the calculation stops only when both rows are out of reach.
			if (Math.Min(rowMinimum, previousRowMinimum) > bound)
				return beyond;

			previousRowMinimum = rowMinimum;

			Span<int> finished = current;

			current = older;
			older = previous;
			previous = finished;
		}

		return previous[target.Length];
	}

	// The last two characters of both prefixes are the same two, in the opposite order.
	private static bool SwapsWith(string source, string target, int row, int column, bool ignoreCase)
	{
		char sourceLast = source[row - 1];
		char sourceBefore = source[row - 2];
		char targetLast = target[column - 1];
		char targetBefore = target[column - 2];

		if (ignoreCase)
		{
			sourceLast = CaseFolding.Fold(sourceLast);
			sourceBefore = CaseFolding.Fold(sourceBefore);
			targetLast = CaseFolding.Fold(targetLast);
			targetBefore = CaseFolding.Fold(targetBefore);
		}

		return sourceLast == targetBefore && sourceBefore == targetLast;
	}
}
