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
/// </remarks>
public static class ThreeWayMerger
{
	private static readonly DiffOptions s_options = new() { ComputeInlineChanges = false };

	/// <summary>Merges two texts that both derive from a base text.</summary>
	/// <param name="baseText">The common ancestor.</param>
	/// <param name="currentText">Our edit of the base.</param>
	/// <param name="incomingText">Their edit of the base.</param>
	/// <returns>The merge, with every conflict still undecided.</returns>
	/// <exception cref="ArgumentNullException">A text is <see langword="null"/>.</exception>
	public static MergeResult Merge(string baseText, string currentText, string incomingText)
	{
		ArgumentNullException.ThrowIfNull(baseText);
		ArgumentNullException.ThrowIfNull(currentText);
		ArgumentNullException.ThrowIfNull(incomingText);

		return Merge(LineSplitter.Split(baseText), LineSplitter.Split(currentText), LineSplitter.Split(incomingText));
	}

	/// <summary>Merges the lines of two texts that both derive from a base text.</summary>
	/// <param name="baseLines">The lines of the common ancestor, with their terminators.</param>
	/// <param name="currentLines">The lines of our edit.</param>
	/// <param name="incomingLines">The lines of their edit.</param>
	/// <returns>The merge, with every conflict still undecided.</returns>
	/// <exception cref="ArgumentNullException">A list, or a line in a list, is <see langword="null"/>.</exception>
	public static MergeResult Merge(IReadOnlyList<string> baseLines, IReadOnlyList<string> currentLines, IReadOnlyList<string> incomingLines)
	{
		ArgumentNullException.ThrowIfNull(baseLines);
		ArgumentNullException.ThrowIfNull(currentLines);
		ArgumentNullException.ThrowIfNull(incomingLines);

		DiffResult ours = LineDiffer.Compare(baseLines, currentLines, s_options);
		DiffResult theirs = LineDiffer.Compare(baseLines, incomingLines, s_options);

		string[] baseArray = [.. baseLines];
		string[] ourArray = [.. currentLines];
		string[] theirArray = [.. incomingLines];

		IReadOnlyList<MergeSegment> segments = BuildSegments(
			baseLines: baseArray,
			currentLines: ourArray,
			incomingLines: theirArray,
			currentHunks: ours.Hunks,
			incomingHunks: theirs.Hunks
		);

		return new MergeResult(
			segments,
			decisions: FrozenDictionary<int, MergeDecision>.Empty,
			lineTerminator: FindLineTerminator(baseArray, ourArray, theirArray),
			hitTimeout: ours.HitTimeout || theirs.HitTimeout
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
		int our = 0;
		int their = 0;

		while (our < currentHunks.Count || their < incomingHunks.Count)
		{
			int firstOur = our;
			int firstTheir = their;

			DiffHunk first;

			if (their >= incomingHunks.Count || (our < currentHunks.Count && Precedes(currentHunks[our], incomingHunks[their])))
				first = currentHunks[our++];
			else
				first = incomingHunks[their++];

			int regionStart = first.Original.Start;
			int regionEnd = first.Original.End;

			for (bool grew = true; grew; )
			{
				grew = false;

				if (our < currentHunks.Count && Overlaps(regionStart, regionEnd, currentHunks[our]))
				{
					regionEnd = Math.Max(regionEnd, currentHunks[our].Original.End);
					our++;
					grew = true;
				}

				if (their < incomingHunks.Count && Overlaps(regionStart, regionEnd, incomingHunks[their]))
				{
					regionEnd = Math.Max(regionEnd, incomingHunks[their].Original.End);
					their++;
					grew = true;
				}
			}

			if (regionStart > baseIndex)
				segments.Add(Unchanged(index: segments.Count, baseLines, start: baseIndex, end: regionStart));

			string[] regionBase = baseLines[regionStart..regionEnd];
			string[] ourSide = Apply(baseLines, regionStart, regionEnd, sideLines: currentLines, hunks: currentHunks, from: firstOur, to: our);
			string[] theirSide = Apply(baseLines, regionStart, regionEnd, sideLines: incomingLines, hunks: incomingHunks, from: firstTheir, to: their);

			MergeSegmentKind kind;

			if (their == firstTheir)
				kind = MergeSegmentKind.ChangedByCurrent;
			else if (our == firstOur)
				kind = MergeSegmentKind.ChangedByIncoming;
			else if (ourSide.AsSpan().SequenceEqual(theirSide))
				kind = MergeSegmentKind.ChangedByBoth;
			else
				kind = MergeSegmentKind.Conflict;

			segments.Add(new MergeSegment(Index: segments.Count, kind, BaseLines: regionBase, CurrentLines: ourSide, IncomingLines: theirSide));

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
	private static string FindLineTerminator(string[] baseLines, string[] currentLines, string[] incomingLines)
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
