using System.Collections.Frozen;

namespace Nickelony.Toolkit.TextDiff;

/// <summary>Merges two edits of one base text, and reports the regions where the edits disagree as conflicts.</summary>
/// <remarks>
/// <para>
/// Each side's change is the list of line hunks that <see cref="LineDiffer"/> finds against the base, with the line
/// terminators compared as part of the lines. A hunk that overlaps no hunk of the other side is applied, and two sides
/// that change one region to the same lines change it once. Hunks overlap when they replace a common base line,
/// insert at the same point, or one inserts strictly inside the lines the other replaces; an insertion at the edge
/// of a replaced run lands beside it.
/// </para>
/// <para>
/// Only a region whose two sides differ conflicts. The merge always compares lines exactly, because a merged text
/// must keep the whitespace of each side.
/// </para>
/// <para>
/// The diff of each side against the base has a time budget of five seconds, which an overload that takes
/// <see cref="MergeOptions"/> changes. A diff that runs out of time can turn a change into a larger conflict, and
/// <see cref="MergeResult.HitTimeout"/> says so.
/// </para>
/// </remarks>
public static class ThreeWayMerger
{
	/// <summary>
	/// Merges two texts that both derive from a base text; the diff of each side against the base may run for five
	/// seconds.
	/// </summary>
	/// <param name="baseText">The common ancestor.</param>
	/// <param name="currentText">The current edit of the base.</param>
	/// <param name="incomingText">The incoming edit of the base.</param>
	/// <returns>The merge, with every conflict still undecided.</returns>
	/// <exception cref="ArgumentNullException">A text is <see langword="null"/>.</exception>
	public static MergeResult Merge(string baseText, string currentText, string incomingText)
		=> Merge(baseText, currentText, incomingText, MergeOptions.Default);

	/// <summary>
	/// Merges two texts that both derive from a base text, with a time budget of the caller's choice.
	/// </summary>
	/// <param name="baseText">The common ancestor.</param>
	/// <param name="currentText">The current edit of the base.</param>
	/// <param name="incomingText">The incoming edit of the base.</param>
	/// <param name="options">The time budget of the diff of each side.</param>
	/// <returns>The merge, with every conflict still undecided.</returns>
	/// <exception cref="ArgumentNullException">
	/// A text, or <paramref name="options"/>, is <see langword="null"/>.
	/// </exception>
	public static MergeResult Merge(string baseText, string currentText, string incomingText, MergeOptions options)
	{
		ArgumentNullException.ThrowIfNull(baseText);
		ArgumentNullException.ThrowIfNull(currentText);
		ArgumentNullException.ThrowIfNull(incomingText);
		ArgumentNullException.ThrowIfNull(options);

		return Merge(LineSplitter.Split(baseText), LineSplitter.Split(currentText), LineSplitter.Split(incomingText), options);
	}

	/// <summary>
	/// Merges the lines of two texts that both derive from a base text; the diff of each side against the base may run
	/// for five seconds.
	/// </summary>
	/// <param name="baseLines">The lines of the common ancestor, with their terminators.</param>
	/// <param name="currentLines">The lines of the current edit.</param>
	/// <param name="incomingLines">The lines of the incoming edit.</param>
	/// <returns>The merge, with every conflict still undecided.</returns>
	/// <exception cref="ArgumentNullException">A list, or a line in a list, is <see langword="null"/>.</exception>
	public static MergeResult Merge(IReadOnlyList<string> baseLines, IReadOnlyList<string> currentLines, IReadOnlyList<string> incomingLines)
		=> Merge(baseLines, currentLines, incomingLines, MergeOptions.Default);

	/// <summary>
	/// Merges the lines of two texts that both derive from a base text, with a time budget of the caller's choice.
	/// </summary>
	/// <param name="baseLines">The lines of the common ancestor, with their terminators.</param>
	/// <param name="currentLines">The lines of the current edit.</param>
	/// <param name="incomingLines">The lines of the incoming edit.</param>
	/// <param name="options">The time budget of the diff of each side.</param>
	/// <returns>The merge, with every conflict still undecided.</returns>
	/// <exception cref="ArgumentNullException">
	/// A list, a line in a list, or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	public static MergeResult Merge(
		IReadOnlyList<string> baseLines,
		IReadOnlyList<string> currentLines,
		IReadOnlyList<string> incomingLines,
		MergeOptions options
	)
	{
		ArgumentNullException.ThrowIfNull(baseLines);
		ArgumentNullException.ThrowIfNull(currentLines);
		ArgumentNullException.ThrowIfNull(incomingLines);
		ArgumentNullException.ThrowIfNull(options);

		var diffOptions = new DiffOptions { ComputeInlineChanges = false, MaxComputationTime = options.MaxComputationTime };

		DiffResult currentDiff = LineDiffer.Compare(baseLines, currentLines, diffOptions);
		DiffResult incomingDiff = LineDiffer.Compare(baseLines, incomingLines, diffOptions);

		string[] baseArray = [.. baseLines];
		string[] currentArray = [.. currentLines];
		string[] incomingArray = [.. incomingLines];

		IReadOnlyList<MergeSegment> segments = BuildSegments(
			baseLines: baseArray,
			currentLines: currentArray,
			incomingLines: incomingArray,
			currentHunks: currentDiff.Hunks,
			incomingHunks: incomingDiff.Hunks
		);

		return new MergeResult(
			segments,
			decisions: FrozenDictionary<int, MergeDecision>.Empty,
			lineTerminator: GetLineTerminator(baseArray, currentArray, incomingArray),
			hitTimeout: currentDiff.HitTimeout || incomingDiff.HitTimeout
		);
	}

	// Walks the hunks of both sides in base order, grows a region while a hunk of either side overlaps it, and keeps the base lines between the
	// regions as unchanged segments.
	private static List<MergeSegment> BuildSegments(
		string[] baseLines,
		string[] currentLines,
		string[] incomingLines,
		IReadOnlyList<DiffHunk> currentHunks,
		IReadOnlyList<DiffHunk> incomingHunks
	)
	{
		var segments = new List<MergeSegment>();

		int baseIndex = 0;
		int currentIndex = 0;
		int incomingIndex = 0;

		while (currentIndex < currentHunks.Count || incomingIndex < incomingHunks.Count)
		{
			int firstCurrent = currentIndex;
			int firstIncoming = incomingIndex;

			DiffHunk first;

			if (incomingIndex >= incomingHunks.Count || (currentIndex < currentHunks.Count && Precedes(currentHunks[currentIndex], incomingHunks[incomingIndex])))
				first = currentHunks[currentIndex++];
			else
				first = incomingHunks[incomingIndex++];

			int regionStart = first.Original.Start;
			int regionEnd = first.Original.End;

			for (bool grew = true; grew; )
			{
				grew = false;

				if (currentIndex < currentHunks.Count && Overlaps(regionStart, regionEnd, currentHunks[currentIndex]))
				{
					regionEnd = Math.Max(regionEnd, currentHunks[currentIndex].Original.End);
					currentIndex++;
					grew = true;
				}

				if (incomingIndex < incomingHunks.Count && Overlaps(regionStart, regionEnd, incomingHunks[incomingIndex]))
				{
					regionEnd = Math.Max(regionEnd, incomingHunks[incomingIndex].Original.End);
					incomingIndex++;
					grew = true;
				}
			}

			if (regionStart > baseIndex)
				segments.Add(Unchanged(index: segments.Count, baseLines, start: baseIndex, end: regionStart));

			string[] regionBase = baseLines[regionStart..regionEnd];
			string[] currentSide = Apply(baseLines, regionStart, regionEnd, sideLines: currentLines, hunks: currentHunks, from: firstCurrent, to: currentIndex);
			string[] incomingSide = Apply(baseLines, regionStart, regionEnd, sideLines: incomingLines, hunks: incomingHunks, from: firstIncoming, to: incomingIndex);

			MergeSegmentKind kind;

			if (incomingIndex == firstIncoming)
				kind = MergeSegmentKind.ChangedByCurrent;
			else if (currentIndex == firstCurrent)
				kind = MergeSegmentKind.ChangedByIncoming;
			else if (currentSide.AsSpan().SequenceEqual(incomingSide))
				kind = MergeSegmentKind.ChangedByBoth;
			else
				kind = MergeSegmentKind.Conflict;

			segments.Add(new MergeSegment(Index: segments.Count, kind, BaseLines: regionBase, CurrentLines: currentSide, IncomingLines: incomingSide));

			baseIndex = regionEnd;
		}

		if (baseIndex < baseLines.Length)
			segments.Add(Unchanged(index: segments.Count, baseLines, start: baseIndex, end: baseLines.Length));

		return segments;
	}

	private static MergeSegment Unchanged(int index, string[] baseLines, int start, int end)
	{
		string[] lines = baseLines[start..end];
		return new MergeSegment(index, Kind: MergeSegmentKind.Unchanged, BaseLines: lines, CurrentLines: lines, IncomingLines: lines);
	}

	// An insertion at a point comes before a run that starts there, so the run's region does not swallow it.
	private static bool Precedes(DiffHunk candidate, DiffHunk other)
	{
		return candidate.Original.Start < other.Original.Start
			|| (candidate.Original.Start == other.Original.Start && candidate.Original.Count <= other.Original.Count);
	}

	private static bool Overlaps(int regionStart, int regionEnd, DiffHunk hunk)
	{
		int hunkStart = hunk.Original.Start;
		int hunkEnd = hunk.Original.End;

		if (regionStart == regionEnd)
			return hunkStart == hunkEnd ? hunkStart == regionStart : hunkStart < regionStart && regionStart < hunkEnd;

		return hunkStart == hunkEnd ? regionStart < hunkStart && hunkStart < regionEnd : hunkStart < regionEnd && regionStart < hunkEnd;
	}

	// Writes the base lines of the region with the side's hunks of the region applied.
	private static string[] Apply(
		string[] baseLines,
		int regionStart,
		int regionEnd,
		string[] sideLines,
		IReadOnlyList<DiffHunk> hunks,
		int from,
		int to
	)
	{
		var side = new List<string>();
		int baseIndex = regionStart;

		for (int index = from; index < to; index++)
		{
			DiffHunk hunk = hunks[index];

			side.AddRange(baseLines.AsSpan(baseIndex, hunk.Original.Start - baseIndex));
			side.AddRange(sideLines.AsSpan(hunk.Modified.Start, hunk.Modified.Count));

			baseIndex = hunk.Original.End;
		}

		side.AddRange(baseLines.AsSpan(baseIndex, regionEnd - baseIndex));

		return [.. side];
	}

	// The terminator the markers of an undecided conflict use: the first one any side has, or LF.
	private static string GetLineTerminator(string[] baseLines, string[] currentLines, string[] incomingLines)
	{
		foreach (string[] lines in (string[][])[baseLines, currentLines, incomingLines])
		{
			foreach (string line in lines)
			{
				if (line.EndsWith("\r\n", StringComparison.Ordinal))
					return "\r\n";

				if (line.EndsWith('\n'))
					return "\n";

				if (line.EndsWith('\r'))
					return "\r";
			}
		}

		return "\n";
	}
}
