using System.Text;
using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Plans the transforms that reorder, remove or trim the lines of a block.</summary>
/// <remarks>
/// A unit is one line, or the lines of a collapsed fold, which move and compare as one. The terminators stay
/// where they are, so a reorder leaves the text without a final terminator as it was, and a mixed text keeps
/// the terminator that follows each position.
/// </remarks>
internal static class LineBlockPlanner
{
	/// <summary>
	/// Sorts the units by the text of their first line, in ordinal order, which compares UTF-16 code units,
	/// and keeps equal lines in their order.
	/// </summary>
	internal static LineEditPlan? Sort(ITextSnapshot snapshot, IReadOnlyList<(int First, int Last)> units, bool descending)
	{
		string[] keys = [.. units.Select(unit => GetLineText(snapshot, unit.First))];
		IEnumerable<int> positions = Enumerable.Range(0, units.Count);

		IOrderedEnumerable<int> sorted = descending
			? positions.OrderByDescending(position => keys[position], StringComparer.Ordinal)
			: positions.OrderBy(position => keys[position], StringComparer.Ordinal);

		return Reorder(snapshot, units, [.. sorted]);
	}

	/// <summary>Reverses the order of the units.</summary>
	internal static LineEditPlan? Reverse(ITextSnapshot snapshot, IReadOnlyList<(int First, int Last)> units) =>
		Reorder(snapshot, units, [.. Enumerable.Range(0, units.Count).Reverse()]);

	/// <summary>
	/// Removes every unit whose text an earlier unit of the block already has, together with its terminator.
	/// </summary>
	internal static LineEditPlan? RemoveDuplicates(ITextSnapshot snapshot, IReadOnlyList<(int First, int Last)> units)
	{
		var seen = new HashSet<string>(StringComparer.Ordinal);
		bool[] repeated = [.. units.Select(unit => !seen.Add(GetUnitText(snapshot, unit)))];

		var edits = new List<TextIncrementalEdit>();

		for (int index = 0; index < units.Count; index++)
		{
			if (!repeated[index])
				continue;

			int run = index;

			// A run of removed units goes as one edit, so no two edits touch the same terminator.
			while (run + 1 < units.Count && repeated[run + 1])
				run++;

			TextRange removed = GetRemovedRange(snapshot, units[index].First, units[run].Last);

			edits.Add(new TextIncrementalEdit(removed, string.Empty));

			index = run;
		}

		if (edits.Count == 0)
			return null;

		int blockStart = snapshot.GetLineByNumber(units[0].First).Offset;

		// The block ends where its last kept unit ends. A removal takes the terminator before or after the unit it removes, and the two can differ
		// in length, so the end maps through the removals instead of subtracting their total length.
		int lastKept = Array.FindLastIndex(repeated, isRepeated => !isRepeated);
		int blockEnd = MapThroughRemovals(edits, snapshot.GetLineByNumber(units[lastKept].Last).EndOffset);

		return new LineEditPlan(edits, new EditorSelection(blockEnd, TextRange.FromBounds(blockStart, blockEnd)));
	}

	/// <summary>Removes the spaces and tabs that end each line of the block.</summary>
	internal static LineEditPlan? TrimTrailingWhitespace(ITextSnapshot snapshot, int firstLineNumber, int lastLineNumber, EditorSelection selection)
	{
		var edits = new List<TextIncrementalEdit>();

		for (int number = firstLineNumber; number <= lastLineNumber; number++)
		{
			ITextLine line = snapshot.GetLineByNumber(number);
			int start = line.EndOffset;

			while (start > line.Offset && WhitespaceScan.IsSpaceOrTab(snapshot.GetCharAt(start - 1)))
				start--;

			if (start < line.EndOffset)
				edits.Add(new TextIncrementalEdit(TextRange.FromBounds(start, line.EndOffset), string.Empty));
		}

		if (edits.Count == 0)
			return null;

		int selectionStart = MapThroughRemovals(edits, selection.Selection.Offset);
		int selectionEnd = MapThroughRemovals(edits, selection.Selection.EndOffset);

		return new LineEditPlan(
			edits,
			new EditorSelection(MapThroughRemovals(edits, selection.CaretOffset), TextRange.FromBounds(selectionStart, selectionEnd))
		);
	}

	private static LineEditPlan? Reorder(ITextSnapshot snapshot, IReadOnlyList<(int First, int Last)> units, int[] order)
	{
		string[] texts = [.. units.Select(unit => GetUnitText(snapshot, unit))];

		int firstChanged = -1;
		int lastChanged = -1;

		for (int position = 0; position < order.Length; position++)
		{
			if (string.Equals(texts[order[position]], texts[position], StringComparison.Ordinal))
				continue;

			if (firstChanged < 0)
				firstChanged = position;

			lastChanged = position;
		}

		if (firstChanged < 0)
			return null;

		var reordered = new StringBuilder();

		for (int position = firstChanged; position <= lastChanged; position++)
		{
			reordered.Append(texts[order[position]]);

			if (position < lastChanged)
				reordered.Append(GetTerminatorAfter(snapshot, units[position].Last));
		}

		int blockStart = snapshot.GetLineByNumber(units[0].First).Offset;
		int blockEnd = snapshot.GetLineByNumber(units[^1].Last).EndOffset;

		var replaced = TextRange.FromBounds(
			snapshot.GetLineByNumber(units[firstChanged].First).Offset,
			snapshot.GetLineByNumber(units[lastChanged].Last).EndOffset
		);

		// The units keep their lengths in total, so the block ends where it ended, and the selection covers it whole.
		return new LineEditPlan(
			[new TextIncrementalEdit(replaced, reordered.ToString())],
			new EditorSelection(blockEnd, TextRange.FromBounds(blockStart, blockEnd))
		);
	}

	// A run that ends the text takes the terminator before it along, so the line above becomes the last line; any other run takes its own.
	private static TextRange GetRemovedRange(ITextSnapshot snapshot, int firstLineNumber, int lastLineNumber)
	{
		if (lastLineNumber < snapshot.LineCount)
			return TextRange.FromBounds(snapshot.GetLineByNumber(firstLineNumber).Offset, snapshot.GetLineByNumber(lastLineNumber + 1).Offset);

		return TextRange.FromBounds(snapshot.GetLineByNumber(firstLineNumber - 1).EndOffset, snapshot.GetLineByNumber(lastLineNumber).EndOffset);
	}

	private static int MapThroughRemovals(List<TextIncrementalEdit> removals, int offset)
	{
		int removed = 0;

		foreach (TextIncrementalEdit removal in removals)
		{
			if (offset > removal.Range.Offset)
				removed += Math.Min(offset, removal.Range.EndOffset) - removal.Range.Offset;
		}

		return offset - removed;
	}

	private static string GetLineText(ITextSnapshot snapshot, int number)
	{
		ITextLine line = snapshot.GetLineByNumber(number);
		return snapshot.GetText(line.Offset, line.Length);
	}

	private static string GetUnitText(ITextSnapshot snapshot, (int First, int Last) unit)
	{
		int start = snapshot.GetLineByNumber(unit.First).Offset;
		return snapshot.GetText(start, snapshot.GetLineByNumber(unit.Last).EndOffset - start);
	}

	private static string GetTerminatorAfter(ITextSnapshot snapshot, int number)
	{
		int end = snapshot.GetLineByNumber(number).EndOffset;
		return snapshot.GetText(end, LineTerminatorProbe.GetTerminatorLength(snapshot, end));
	}
}
