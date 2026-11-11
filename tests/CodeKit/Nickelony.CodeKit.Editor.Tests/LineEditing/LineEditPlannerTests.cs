namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies the line commands over text snapshots: the selected lines, the first and last line, terminators and folds.</summary>
[TestClass]
public sealed class LineEditPlannerTests
{
	private const string Unchanged = "<unchanged>";

	/// <summary>Plans the command and applies its edits; the caret is marked <c>|</c> and a selection <c>[</c>...<c>]</c> in the text.</summary>
	/// <param name="marked">The text with its caret or selection marked.</param>
	/// <param name="kind">The command to plan.</param>
	/// <param name="folds">The collapsed fold ranges, in offsets of the unmarked text.</param>
	private static string Run(string marked, LineEditKind kind, params TextRange[] folds)
	{
		(string text, EditorSelection selection) = Parse(marked);

		var snapshot = new StringTextSnapshot(text);
		var request = new LineEditRequest(snapshot, selection, kind) { FoldedRanges = folds };

		if (!LineEditPlanner.TryPlan(request, out LineEditPlan plan))
			return Unchanged;

		PreparedTextEdits edits = TextEditKernel.Prepare(snapshot, plan.Edits).Edits;

		return Mark(edits.ApplyTo(text), plan.Selection);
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

		return text.Insert(selection.Selection.EndOffset, "]").Insert(selection.Selection.Offset, "[");
	}

	[TestMethod]
	public void DuplicateDown_CopiesTheCaretLineBelowAndMovesTheCaretToTheCopy() =>
		Assert.AreEqual("a\nbc\nb|c\nd", Run("a\nb|c\nd", LineEditKind.DuplicateDown));

	[TestMethod]
	public void DuplicateUp_CopiesTheCaretLineAboveAndKeepsTheCaretOnTheUpperCopy() =>
		Assert.AreEqual("a\nb|c\nbc\nd", Run("a\nb|c\nd", LineEditKind.DuplicateUp));

	[TestMethod]
	public void DuplicateDown_OfTheLastLineWithoutATerminator_AddsOneBetweenTheCopies() =>
		Assert.AreEqual("a\r\nb\r\nb|", Run("a\r\nb|", LineEditKind.DuplicateDown));

	[TestMethod]
	public void DuplicateUp_OfTheFirstLine_InsertsAtTheStart() => Assert.AreEqual("a|\na\nb", Run("a|\nb", LineEditKind.DuplicateUp));

	[TestMethod]
	public void DuplicateDown_OfASelectionAcrossLines_CopiesEveryTouchedLine() =>
		Assert.AreEqual("a\r\nb\r\nc\r\n[b\r\nc]\r\nd", Run("a\r\n[b\r\nc]\r\nd", LineEditKind.DuplicateDown));

	[TestMethod]
	public void DuplicateDown_OfASelectionEndingAtALineStart_LeavesThatLineOut() =>
		Assert.AreEqual("a\nb\n[b\n]c", Run("a\n[b\n]c", LineEditKind.DuplicateDown));

	[TestMethod]
	public void DuplicateDown_InAnEmptyText_UsesThePlatformTerminator() =>
		Assert.AreEqual(Environment.NewLine + "|", Run("|", LineEditKind.DuplicateDown));

	[TestMethod]
	public void MoveUp_SwapsTheCaretLineWithTheLineAbove() => Assert.AreEqual("b|c\na\nd", Run("a\nb|c\nd", LineEditKind.MoveUp));

	[TestMethod]
	public void MoveUp_OfTheFirstLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a|\nb", LineEditKind.MoveUp));

	[TestMethod]
	public void MoveUp_OfTheLastLineWithoutATerminator_KeepsTheTextWithoutOne() => Assert.AreEqual("b|\r\na", Run("a\r\nb|", LineEditKind.MoveUp));

	[TestMethod]
	public void MoveUp_OfASelectedBlock_MovesTheBlockAndKeepsTheSelectionOnIt() =>
		Assert.AreEqual("[b\nc]\na\nd", Run("a\n[b\nc]\nd", LineEditKind.MoveUp));

	[TestMethod]
	public void MoveUp_OfAnEmptyLine_SwapsItWithTheLineAbove() => Assert.AreEqual("|\na\nb", Run("a\n|\nb", LineEditKind.MoveUp));

	[TestMethod]
	public void MoveUp_OfAnEmptyLastLine_SwapsItWithTheLineAbove() => Assert.AreEqual("|\na", Run("a\n|", LineEditKind.MoveUp));

	[TestMethod]
	public void MoveDown_SwapsTheCaretLineWithTheLineBelow() => Assert.AreEqual("a\nd\nb|c", Run("a\nb|c\nd", LineEditKind.MoveDown));

	[TestMethod]
	public void MoveDown_OfTheLastLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a\nb|", LineEditKind.MoveDown));

	[TestMethod]
	public void MoveDown_IntoTheLastLineWithoutATerminator_KeepsTheTextWithoutOne() =>
		Assert.AreEqual("b\r\na|", Run("a|\r\nb", LineEditKind.MoveDown));

	[TestMethod]
	public void MoveDown_OfAnEmptyLine_SwapsItWithTheLineBelow() => Assert.AreEqual("a\nc\n|", Run("a\n|\nc", LineEditKind.MoveDown));

	[TestMethod]
	public void MoveDown_OfASelectedBlock_MovesTheBlockAndKeepsTheSelectionOnIt() =>
		Assert.AreEqual("d\n[a\nb]\nc", Run("[a\nb]\nd\nc", LineEditKind.MoveDown));

	[TestMethod]
	public void MoveDown_OverAFoldedRange_StepsOverTheWholeFold()
	{
		// Line b stays visible and lines c and d are hidden by the fold, so the fold counts as one line.
		Assert.AreEqual("b\nc\nd\na|\ne", Run("a|\nb\nc\nd\ne", LineEditKind.MoveDown, new TextRange(3, 4)));
	}

	[TestMethod]
	public void MoveUp_OverAFoldedRange_StepsOverTheWholeFold() =>
		Assert.AreEqual("a\ne|\nb\nc\nd", Run("a\nb\nc\nd\ne|", LineEditKind.MoveUp, new TextRange(3, 4)));

	[TestMethod]
	public void MoveDown_OfAFoldedHeaderLine_MovesTheWholeFold() =>
		Assert.AreEqual("a\nd\n|b\nc", Run("a\n|b\nc\nd", LineEditKind.MoveDown, new TextRange(3, 2)));

	[TestMethod]
	public void Delete_RemovesTheCaretLineAndKeepsTheColumnOnTheLineThatTakesItsPlace() =>
		Assert.AreEqual("a\nde|f\nghi", Run("a\nbc|\ndef\nghi", LineEditKind.Delete));

	[TestMethod]
	public void Delete_KeepsTheLineEndWhenTheLineThatTakesTheColumnIsShorter() =>
		Assert.AreEqual("a\nd|\nghi", Run("a\nbcd|\nd\nghi", LineEditKind.Delete));

	[TestMethod]
	public void Delete_OfTheLastLine_RemovesTheTerminatorBeforeIt() => Assert.AreEqual("a\nb|", Run("a\nb\nc|", LineEditKind.Delete));

	[TestMethod]
	public void Delete_OfTheOnlyLine_EmptiesTheText() => Assert.AreEqual("|", Run("abc|", LineEditKind.Delete));

	[TestMethod]
	public void Delete_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.Delete));

	[TestMethod]
	public void Delete_OfASelectedBlock_RemovesEveryTouchedLine() => Assert.AreEqual("a\nd|", Run("a\n[b\nc]\nd", LineEditKind.Delete));

	[TestMethod]
	public void Delete_OfAFoldedHeaderLine_RemovesTheWholeFold() =>
		Assert.AreEqual("a\n|e", Run("a\n|b\nc\nd\ne", LineEditKind.Delete, new TextRange(3, 4)));

	[TestMethod]
	public void Join_JoinsTheCaretLineWithTheNextAndTrimsItsIndentation() => Assert.AreEqual("a| b\nc", Run("a|\n    b\nc", LineEditKind.Join));

	[TestMethod]
	public void Join_AfterTrailingWhitespace_AddsNoSpace() => Assert.AreEqual("a |b", Run("a |\nb", LineEditKind.Join));

	[TestMethod]
	public void Join_WithABlankNextLine_RemovesTheBlankLine() => Assert.AreEqual("a|\n  \nc", Run("a|\n  \n  \nc", LineEditKind.Join));

	[TestMethod]
	public void Join_OfASelectionAcrossLines_JoinsThemAllAndKeepsTheLastJunction() =>
		Assert.AreEqual("a b| c\r\nd", Run("[a\r\nb\r\nc]\r\nd", LineEditKind.Join));

	[TestMethod]
	public void Join_OnTheLastLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a\nb|", LineEditKind.Join));

	[TestMethod]
	public void Join_WithAnEmptyFirstLine_AddsNoSpace() => Assert.AreEqual("|b", Run("|\nb", LineEditKind.Join));

	[TestMethod]
	public void TryPlan_WithAnUnknownCommand_Throws()
	{
		var request = new LineEditRequest(new StringTextSnapshot("a"), default, (LineEditKind)99);
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LineEditPlanner.TryPlan(request, out _));
	}

	[TestMethod]
	public void TryPlan_WithoutASnapshot_Throws()
	{
		LineEditRequest request = default;
		Assert.ThrowsExactly<ArgumentNullException>(() => LineEditPlanner.TryPlan(request, out _));
	}
}
