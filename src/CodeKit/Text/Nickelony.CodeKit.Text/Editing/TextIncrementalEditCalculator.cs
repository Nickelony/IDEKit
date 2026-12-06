using Nickelony.Toolkit.TextDiff;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text.Editing;

/// <summary>
/// Computes minimal document changes: one range by common-prefix and common-suffix scans, or one range
/// per changed line, or per changed run of lines that adds or removes lines.
/// </summary>
public static class TextIncrementalEditCalculator
{
	// The calculator maps whole lines, so it asks for no words inside them and no moved blocks.
	private static readonly DiffOptions s_lineOnlyOptions = new() { ComputeInlineChanges = false };

	/// <summary>
	/// The largest number of lines, on either side, that <see cref="ComputeHunkEdits"/> compares;
	/// a change whose region, the whole lines from the first changed line to the last, is longer on either side gets
	/// the single range of <see cref="Compute"/> instead.
	/// </summary>
	public static int MaxDiffLines => 100_000;

	/// <summary>
	/// Computes the minimal edits that transform the old content into the new content, one per changed line,
	/// or per changed run of lines that adds or removes lines.
	/// </summary>
	/// <returns>
	/// The edits in ascending order of their ranges in the old content, which never overlap; an empty list
	/// for equal contents.
	/// </returns>
	/// <remarks>
	/// A <see langword="null"/> content is treated as empty. A region of more than <see cref="MaxDiffLines"/>
	/// lines on either side is not compared at all: the result is the single range of <see cref="Compute"/>.
	/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/TextGuide.md#text-edits">text guide</see>
	/// owns how a region pairs its lines and trims each edit.
	/// </remarks>
	public static IReadOnlyList<TextIncrementalEdit> ComputeHunkEdits(string? oldText, string? newText)
	{
		oldText ??= string.Empty;
		newText ??= string.Empty;

		TextIncrementalEdit span = Compute(oldText, newText);

		if (span.Range.Length == 0 && span.NewText.Length == 0)
			return [];

		// A change that holds no line terminator on either side leaves the lines as they are.
		if (
			!LineTerminatorOperations.ContainsTerminator(oldText.AsSpan(span.Range.Offset, span.Range.Length))
			&& !LineTerminatorOperations.ContainsTerminator(span.NewText)
		)
		{
			return [span];
		}

		int regionStart = StartOfLine(oldText, span.Range.Offset);
		int oldRegionEnd = EndOfLine(oldText, span.Range.EndOffset);
		int newRegionEnd = oldRegionEnd + (newText.Length - oldText.Length);

		string oldRegion = oldText[regionStart..oldRegionEnd];
		string newRegion = newText[regionStart..newRegionEnd];

		var oldLines = LineLayout.Create(oldRegion);
		var newLines = LineLayout.Create(newRegion);

		if (oldLines.Count > MaxDiffLines || newLines.Count > MaxDiffLines)
			return [span];

		List<TextIncrementalEdit> edits = [];

		if (oldLines.Count == newLines.Count)
		{
			for (int index = 0; index < oldLines.Count; index++)
				AddRunEdit(edits, regionStart, oldRegion, oldLines, oldFirst: index, oldCount: 1, newRegion, newLines, newFirst: index, newCount: 1);

			return edits;
		}

		IReadOnlyList<DiffHunk> hunks = LineDiffer.Compare(oldLines.Contents, newLines.Contents, s_lineOnlyOptions).Hunks;

		int oldIndex = 0;
		int newIndex = 0;

		foreach (DiffHunk hunk in hunks)
		{
			while (oldIndex < hunk.Original.Start)
				AddTerminatorEdit(edits, regionStart, oldRegion, oldLines, oldIndex: oldIndex++, newRegion, newLines, newIndex: newIndex++);

			if (hunk.Original.Count == hunk.Modified.Count)
			{
				for (int offset = 0; offset < hunk.Original.Count; offset++)
				{
					AddRunEdit(
						edits,
						regionStart,
						oldRegion,
						oldLines,
						oldFirst: hunk.Original.Start + offset,
						oldCount: 1,
						newRegion,
						newLines,
						newFirst: hunk.Modified.Start + offset,
						newCount: 1
					);
				}
			}
			else
			{
				AddRunEdit(
					edits,
					regionStart,
					oldRegion,
					oldLines,
					oldFirst: hunk.Original.Start,
					oldCount: hunk.Original.Count,
					newRegion,
					newLines,
					newFirst: hunk.Modified.Start,
					newCount: hunk.Modified.Count
				);
			}

			oldIndex = hunk.Original.End;
			newIndex = hunk.Modified.End;
		}

		while (oldIndex < oldLines.Count)
			AddTerminatorEdit(edits, regionStart, oldRegion, oldLines, oldIndex: oldIndex++, newRegion, newLines, newIndex: newIndex++);

		return edits;
	}

	private static void AddTerminatorEdit(
		List<TextIncrementalEdit> edits,
		int regionStart,
		string oldRegion,
		LineLayout oldLines,
		int oldIndex,
		string newRegion,
		LineLayout newLines,
		int newIndex
	)
	{
		ReadOnlySpan<char> oldTerminator = oldRegion.AsSpan(
			oldLines.Starts[oldIndex] + oldLines.ContentLengths[oldIndex],
			oldLines.TerminatorLength(oldIndex, oldRegion.Length)
		);

		ReadOnlySpan<char> newTerminator = newRegion.AsSpan(
			newLines.Starts[newIndex] + newLines.ContentLengths[newIndex],
			newLines.TerminatorLength(newIndex, newRegion.Length)
		);

		if (!oldTerminator.SequenceEqual(newTerminator))
		{
			int offset = regionStart + oldLines.Starts[oldIndex] + oldLines.ContentLengths[oldIndex];
			edits.Add(new TextIncrementalEdit(new TextRange(offset, oldTerminator.Length), newTerminator.ToString()));
		}
	}

	// Replaces the run of old lines with the run of new lines, trimmed to the characters that differ.
	private static void AddRunEdit(
		List<TextIncrementalEdit> edits,
		int regionStart,
		string oldRegion,
		LineLayout oldLines,
		int oldFirst,
		int oldCount,
		string newRegion,
		LineLayout newLines,
		int newFirst,
		int newCount
	)
	{
		(int oldStart, int oldEnd) = oldLines.Bounds(oldFirst, oldCount, oldRegion.Length);
		(int newStart, int newEnd) = newLines.Bounds(newFirst, newCount, newRegion.Length);

		TextIncrementalEdit change = Compute(oldRegion[oldStart..oldEnd], newRegion[newStart..newEnd]);

		if (change.Range.Length == 0 && change.NewText.Length == 0)
			return;

		edits.Add(new TextIncrementalEdit(new TextRange(regionStart + oldStart + change.Range.Offset, change.Range.Length), change.NewText));
	}

	// The offset of the first character of the line that holds the offset.
	private static int StartOfLine(string text, int offset)
	{
		int index = offset;

		while (index > 0 && !LineTerminatorOperations.IsTerminator(text[index - 1]))
			index--;

		return index;
	}

	// The offset behind the line terminator of the line that holds the offset, or the end of the text.
	private static int EndOfLine(string text, int offset)
	{
		int found = text.AsSpan(offset).IndexOfAny('\r', '\n');

		if (found < 0)
			return text.Length;

		int index = offset + found;

		return index + LineTerminatorOperations.GetTerminatorLength(text, index);
	}

	// The lines of a text as their contents without terminators, with the offset of each line and the length of its content.
	private sealed class LineLayout
	{
		private LineLayout(int[] starts, int[] contentLengths, string[] contents)
		{
			Starts = starts;
			ContentLengths = contentLengths;
			Contents = contents;
		}

		internal int[] Starts { get; }

		internal int[] ContentLengths { get; }

		internal string[] Contents { get; }

		internal int Count => Starts.Length;

		internal static LineLayout Create(string text)
		{
			(int[] starts, int[] lengths) = TextLineIndexBuilder.Build(text);
			string[] contents = new string[starts.Length];

			for (int index = 0; index < contents.Length; index++)
				contents[index] = text.Substring(starts[index], lengths[index]);

			return new LineLayout(starts, lengths, contents);
		}

		internal int TerminatorLength(int index, int textLength) =>
			(index + 1 < Starts.Length ? Starts[index + 1] : textLength) - Starts[index] - ContentLengths[index];

		// The offsets of a run of lines with their terminators.
		internal (int Start, int End) Bounds(int first, int count, int textLength)
		{
			if (count == 0)
			{
				int at = first < Starts.Length ? Starts[first] : textLength;
				return (at, at);
			}

			int last = first + count - 1;

			return (Starts[first], last + 1 < Starts.Length ? Starts[last + 1] : textLength);
		}
	}

	/// <summary>
	/// Computes the minimal single-range replacement that transforms the old content into the new content.
	/// </summary>
	/// <param name="oldText">The old document content; <see langword="null"/> is treated as empty.</param>
	/// <param name="newText">The updated document content; <see langword="null"/> is treated as empty.</param>
	/// <returns>The replacement range and text. The range is expressed in UTF-16 offsets.</returns>
	/// <remarks>
	/// The range start and end never split a UTF-16 surrogate pair or a CRLF sequence: a minimal boundary
	/// that would split one is widened, never narrowed, to include the whole unit, so offsets stay on character
	/// and line boundaries.
	/// </remarks>
	public static TextIncrementalEdit Compute(string? oldText, string? newText)
	{
		oldText ??= string.Empty;
		newText ??= string.Empty;

		int prefixLength = ComputeCommonPrefixLength(oldText, newText);
		int suffixLength = ComputeCommonSuffixLength(oldText, newText, prefixLength);
		int oldEnd = oldText.Length - suffixLength;
		int newEnd = newText.Length - suffixLength;

		// Move the start before any text unit that straddles it.
		while (prefixLength > 0 && SplitsTextUnit(oldText, prefixLength))
			prefixLength--;

		// Move both ends past any text unit that straddles them. The ends move in lockstep, so the
		// shared tail stays identical in both texts and keeps the same length in each.
		while (oldEnd < oldText.Length && SplitsTextUnit(oldText, oldEnd))
		{
			oldEnd++;
			newEnd++;
		}

		string replacement = newEnd > prefixLength ? newText[prefixLength..newEnd] : string.Empty;

		return new(TextRange.FromBounds(prefixLength, oldEnd), replacement);
	}

	/// <summary>
	/// Determines whether the boundary between <paramref name="boundary"/> - 1 and <paramref name="boundary"/> falls
	/// inside a UTF-16 surrogate pair or between the CR and LF of a CRLF sequence.
	/// </summary>
	private static bool SplitsTextUnit(string text, int boundary)
	{
		if (boundary <= 0 || boundary >= text.Length)
			return false;

		char before = text[boundary - 1];
		char after = text[boundary];

		return LineTerminatorOperations.IsCrLfPair(before, after) || (char.IsHighSurrogate(before) && char.IsLowSurrogate(after));
	}

	private static int ComputeCommonPrefixLength(string first, string second) => first.AsSpan().CommonPrefixLength(second.AsSpan());

	private static int ComputeCommonSuffixLength(string first, string second, int prefixLength)
	{
		int maxSuffixLength = Math.Min(first.Length, second.Length) - prefixLength;
		int index = 0;

		while (index < maxSuffixLength && first[first.Length - 1 - index] == second[second.Length - 1 - index])
			index++;

		return index;
	}
}
