using System.Buffers;
using System.Diagnostics;

namespace Nickelony.Toolkit.TextDiff;

/// <summary>
/// Matches two sequences of interned items by the linear-space refinement of the Myers diff algorithm.
/// </summary>
/// <remarks>
/// The search divides and conquers around a middle snake, so it keeps space proportional to the compared slices.
/// A match is a pair of indexes whose items are equal, and the matches are strictly increasing on both sides.
/// A search that runs out of time keeps the matches it found, so the unmatched items it leaves are a superset
/// of the minimal difference.
/// </remarks>
internal static class SequenceMatcher
{
	/// <summary>Bounds the recursion depth of the refinement, keeping it within the default thread stack.</summary>
	private const int MaxRecursionDepth = 2048;

	/// <summary>The deadline of a search that has no time budget.</summary>
	internal const long NoDeadline = long.MaxValue;

	// A pair of aligned slices of the two sequences, so a subproblem carries them as one value.
	private readonly record struct Slice(int FirstStart, int FirstCount, int SecondStart, int SecondCount);

	// The mutable search state shared by the whole recursion: the rented scratch vectors, the diagonal offset and the deadline.
	private readonly struct SearchState(int[] forward, int[] backward, int offset, long deadline)
	{
		internal int[] Forward { get; } = forward;
		internal int[] Backward { get; } = backward;
		internal int Offset { get; } = offset;
		internal long Deadline { get; } = deadline;
	}

	/// <summary>Converts a time budget to the timestamp at which a search must stop.</summary>
	/// <remarks>
	/// <see cref="Timeout.InfiniteTimeSpan"/> and a budget past the range of the clock give no deadline. The
	/// comparison is made in <see cref="double"/>, because the product of such a budget and the clock frequency
	/// overflows a <see cref="long"/>.
	/// </remarks>
	internal static long GetDeadline(TimeSpan budget)
	{
		if (budget == Timeout.InfiniteTimeSpan)
			return NoDeadline;

		double ticks = budget.TotalSeconds * Stopwatch.Frequency;
		long now = Stopwatch.GetTimestamp();

		return ticks >= (double)(NoDeadline - now) ? NoDeadline : now + (long)ticks;
	}

	/// <summary>Appends the matches of the two sequences to <paramref name="matches"/>, in increasing order.</summary>
	/// <returns>
	/// <see langword="true"/> when the search finished; otherwise, <see langword="false"/> because the deadline passed.
	/// </returns>
	internal static bool TryMatch(int[] first, int[] second, long deadline, List<(int First, int Second)> matches)
	{
		int prefix = 0;
		int limit = Math.Min(first.Length, second.Length);

		while (prefix < limit && first[prefix] == second[prefix])
			prefix++;

		int suffix = 0;

		while (
			suffix < first.Length - prefix
			&& suffix < second.Length - prefix
			&& first[first.Length - 1 - suffix] == second[second.Length - 1 - suffix]
		)
		{
			suffix++;
		}

		for (int index = 0; index < prefix; index++)
			matches.Add((index, index));

		var middle = new Slice(
			FirstStart: prefix,
			FirstCount: first.Length - prefix - suffix,
			SecondStart: prefix,
			SecondCount: second.Length - prefix - suffix
		);

		bool completed = true;

		if (middle.FirstCount > 0 && middle.SecondCount > 0)
			completed = MatchMiddle(first, second, slice: middle, deadline, matches);

		for (int index = suffix; index > 0; index--)
			matches.Add((first.Length - index, second.Length - index));

		return completed;
	}

	private static bool MatchMiddle(int[] first, int[] second, Slice slice, long deadline, List<(int First, int Second)> matches)
	{
		// The scratch vectors are sized once for the whole middle; every recursive subproblem is a sub-slice of it and reuses the same
		// storage. They are rented because a large middle pushes each vector past the large-object heap threshold. Every diagonal is
		// written before it is read, so stale entries from an earlier rent are never observed.
		int maxD = ((slice.FirstCount + slice.SecondCount + 1) / 2) + 1;

		int[] forward = ArrayPool<int>.Shared.Rent((2 * maxD) + 1);
		int[] backward = ArrayPool<int>.Shared.Rent((2 * maxD) + 1);

		try
		{
			var state = new SearchState(forward, backward, offset: maxD, deadline);
			return Match(first, second, slice, state, matches, depth: 0);
		}
		finally
		{
			ArrayPool<int>.Shared.Return(forward);
			ArrayPool<int>.Shared.Return(backward);
		}
	}

	// Aligns one slice pair around its middle snake. The matches of the trimmed prefix come first, then those of the two halves, then those
	// of the trimmed suffix, so the list stays ordered even when the search stops early.
	private static bool Match(int[] first, int[] second, Slice slice, SearchState state, List<(int First, int Second)> matches, int depth)
	{
		if (depth > MaxRecursionDepth || Stopwatch.GetTimestamp() >= state.Deadline)
			return false;

		int firstStart = slice.FirstStart;
		int firstCount = slice.FirstCount;
		int secondStart = slice.SecondStart;
		int secondCount = slice.SecondCount;

		int prefix = 0;
		int prefixLimit = Math.Min(firstCount, secondCount);

		while (prefix < prefixLimit && first[firstStart + prefix] == second[secondStart + prefix])
			prefix++;

		for (int index = 0; index < prefix; index++)
			matches.Add((firstStart + index, secondStart + index));

		firstStart += prefix;
		firstCount -= prefix;
		secondStart += prefix;
		secondCount -= prefix;

		int suffix = 0;
		int suffixLimit = Math.Min(firstCount, secondCount);

		while (suffix < suffixLimit && first[firstStart + firstCount - 1 - suffix] == second[secondStart + secondCount - 1 - suffix])
			suffix++;

		firstCount -= suffix;
		secondCount -= suffix;

		bool completed = true;

		if (firstCount > 0 && secondCount > 0)
		{
			var trimmed = new Slice(firstStart, firstCount, secondStart, secondCount);

			completed =
				FindMiddleSnake(first, second, slice: trimmed, state, out int splitFirst, out int splitSecond)
				// A split that makes no progress on either side would recurse forever, so it counts as a search that gave up.
				&& !(splitFirst <= firstStart && splitSecond <= secondStart)
				&& !(splitFirst >= firstStart + firstCount && splitSecond >= secondStart + secondCount)
				&& Match(
					first,
					second,
					slice: new Slice(firstStart, FirstCount: splitFirst - firstStart, secondStart, SecondCount: splitSecond - secondStart),
					state,
					matches,
					depth: depth + 1
				)
				&& Match(
					first,
					second,

					slice: new Slice(
						FirstStart: splitFirst,
						FirstCount: firstStart + firstCount - splitFirst,
						SecondStart: splitSecond,
						SecondCount: secondStart + secondCount - splitSecond
					),

					state,
					matches,
					depth: depth + 1
				);
		}

		for (int index = 0; index < suffix; index++)
			matches.Add((firstStart + firstCount + index, secondStart + secondCount + index));

		return completed;
	}

	// Finds the middle snake of the slice pair, the endpoints of a central diagonal run on an optimal edit path. It searches forward from the
	// start and backward from the end until the furthest-reaching paths overlap.
	private static bool FindMiddleSnake(int[] first, int[] second, Slice slice, SearchState state, out int splitFirst, out int splitSecond)
	{
		int firstStart = slice.FirstStart;
		int secondStart = slice.SecondStart;
		int n = slice.FirstCount;
		int m = slice.SecondCount;
		int delta = n - m;

		bool odd = (delta & 1) != 0;

		int maxD = ((n + m + 1) / 2) + 1;
		int offset = state.Offset;

		// The vectors are indexed by the diagonal k = x - y, from -offset to offset. The forward vector holds the furthest x of a path of
		// the current cost, and the backward vector the furthest x from the end, in reversed coordinates.
		int[] forward = state.Forward;
		int[] backward = state.Backward;

		// The search starts from the points (0, -1) and (n, m + 1).
		forward[offset + 1] = 0;
		backward[offset + 1] = 0;

		// Only the diagonals of the current cost hold fresh values, so the other parity carries the previous cost, which the recurrence reads.
		for (int d = 0; d < maxD; d++)
		{
			if (Stopwatch.GetTimestamp() >= state.Deadline)
				break;

			for (int k = -d; k <= d; k += 2)
			{
				int x =
					k == -d || (k != d && forward[offset + k - 1] < forward[offset + k + 1]) ? forward[offset + k + 1] : forward[offset + k - 1] + 1;

				int y = x - k;
				int snakeStartX = x;

				while (x < n && y < m && first[firstStart + x] == second[secondStart + y])
				{
					x++;
					y++;
				}

				forward[offset + k] = x;

				// Only an odd-length optimal path can be found from the forward side, and only when the reciprocal backward diagonal has been
				// visited.
				if (odd && Math.Abs(k - delta) <= d - 1 && forward[offset + k] + backward[offset - (k - delta)] >= n)
				{
					splitFirst = firstStart + snakeStartX;
					splitSecond = secondStart + snakeStartX - k;

					return true;
				}
			}

			for (int k = -d; k <= d; k += 2)
			{
				int x =
					k == -d || (k != d && backward[offset + k - 1] < backward[offset + k + 1])
						? backward[offset + k + 1]
						: backward[offset + k - 1] + 1;

				int y = x - k;

				while (x < n && y < m && first[firstStart + n - 1 - x] == second[secondStart + m - 1 - y])
				{
					x++;
					y++;
				}

				backward[offset + k] = x;

				if (!odd && Math.Abs(k - delta) <= d && backward[offset + k] + forward[offset - (k - delta)] >= n)
				{
					splitFirst = firstStart + n - x;
					splitSecond = secondStart + m - y;

					return true;
				}
			}
		}

		splitFirst = 0;
		splitSecond = 0;

		return false;
	}
}
