using Nickelony.CodeKit.Editor.Editing;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Runs a line command over marked text, so a test states the text and the selection
/// before and after as one string each.
/// </summary>
internal static class LineEditPlannerTestHelpers
{
	/// <summary>The answer when the command plans nothing.</summary>
	internal const string Unchanged = "<unchanged>";

	/// <summary>
	/// Plans the command and applies its edits; the caret is marked <c>|</c>
	/// and a selection <c>[</c>...<c>]</c> in the text.
	/// </summary>
	/// <param name="marked">The text with its caret or selection marked.</param>
	/// <param name="kind">The command to plan.</param>
	/// <param name="folds">The collapsed fold ranges, in offsets of the unmarked text.</param>
	internal static string Run(string marked, LineEditKind kind, params TextRange[] folds)
	{
		(string text, EditorSelection selection) = Parse(marked);
		return Run(text, selection, kind, folds);
	}

	/// <summary>Plans the command for a selection whose caret is at its start and applies its edits.</summary>
	internal static string RunBackwards(string marked, LineEditKind kind)
	{
		(string text, EditorSelection selection) = Parse(marked);
		return Run(text, selection: new EditorSelection(selection.Selection.Offset, selection.Selection), kind, folds: []);
	}

	private static string Run(string text, EditorSelection selection, LineEditKind kind, TextRange[] folds)
	{
		var snapshot = new StringTextSnapshot(text);
		var request = new LineEditRequest(snapshot, selection, kind) { FoldedRanges = folds };

		if (!LineEditPlanner.TryPlan(request, out LineEditPlan plan))
			return Unchanged;

		return Mark(TextEditKernel.Prepare(snapshot, plan.Edits).Edits.ApplyTo(text), plan.Selection);
	}

	private static (string Text, EditorSelection Selection) Parse(string marked)
	{
		int open = marked.IndexOf('[', StringComparison.Ordinal);

		if (open >= 0)
		{
			int close = marked.IndexOf(']', StringComparison.Ordinal);
			string text = marked.Remove(close, 1).Remove(open, 1);

			return (text, new EditorSelection(close - 1, TextRange.FromBounds(open, close - 1)));
		}

		int caret = marked.IndexOf('|', StringComparison.Ordinal);

		return (marked.Remove(caret, 1), new EditorSelection(caret, new TextRange(caret, 0)));
	}

	private static string Mark(string text, EditorSelection selection)
	{
		if (selection.Selection.IsEmpty)
			return text.Insert(selection.CaretOffset, "|");

		string marked = text.Insert(selection.Selection.EndOffset, "]").Insert(selection.Selection.Offset, "[");

		// A caret at the start of the selection is shown as a second mark, because the brackets alone cannot say which end holds it.
		return selection.CaretOffset == selection.Selection.Offset ? "<" + marked : marked;
	}
}
