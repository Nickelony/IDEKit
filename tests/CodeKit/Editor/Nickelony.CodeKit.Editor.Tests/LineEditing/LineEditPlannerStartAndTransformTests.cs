using Nickelony.CodeKit.Editor.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the commands that start a line, delete to the end of a line and toggle case, over text snapshots.
/// </summary>
[TestClass]
public sealed class LineEditPlannerStartAndTransformTests
{
	private const string Unchanged = "<unchanged>";
	private const string Unit = "    ";

	/// <summary>
	/// Plans the command and applies its edits; the caret is marked <c>|</c>
	/// and a selection <c>[</c>...<c>]</c> in the text.
	/// </summary>
	private static string Run(string marked, LineEditKind kind, IIndentationPolicy? policy = null, LineTerminatorStyle? fallback = null)
	{
		(string text, EditorSelection selection) = Parse(marked);

		var snapshot = new StringTextSnapshot(text);

		var request = new LineEditRequest(snapshot, selection, kind)
		{
			FallbackLineTerminator = fallback,
			IndentationPolicy = policy,
			IndentationUnit = policy is null ? null : Unit,
		};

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

		return text.Insert(selection.Selection.EndOffset, "]").Insert(selection.Selection.Offset, "[");
	}

	[TestMethod]
	public void InsertLineBelow_StartsAnEmptyLineBelowTheCaretLineWithTheCaretOnIt() =>
		Assert.AreEqual("a\n|\nb", Run("a|\nb", LineEditKind.InsertLineBelow));

	[TestMethod]
	public void InsertLineBelow_WithoutAPolicy_CopiesTheIndentationOfTheCaretLine() =>
		Assert.AreEqual("  a\n  |\nb", Run("  a|\nb", LineEditKind.InsertLineBelow));

	[TestMethod]
	public void InsertLineBelow_WhenTheCaretIsInTheMiddleOfTheLine_LeavesTheRestOfTheLineAlone() =>
		Assert.AreEqual("\ta1\n\t|\na2", Run("\ta|1\na2", LineEditKind.InsertLineBelow));

	[TestMethod]
	public void InsertLineBelow_OfALineWithAnotherTerminator_TakesThatTerminator() =>
		Assert.AreEqual("a\r\n|\r\nb", Run("a|\r\nb", LineEditKind.InsertLineBelow));

	[TestMethod]
	public void InsertLineBelow_OfTheLastLineWithoutATerminator_TakesTheFallbackLineTerminator() =>
		Assert.AreEqual("a\r\n|", Run("a|", LineEditKind.InsertLineBelow, fallback: LineTerminatorStyle.CrLf));

	[TestMethod]
	public void InsertLineBelow_OfASelection_StartsTheLineBelowTheLastSelectedLine() =>
		Assert.AreEqual("a\nb\n|\nc", Run("[a\nb]\nc", LineEditKind.InsertLineBelow));

	[TestMethod]
	public void InsertLineBelow_WithAPolicyThatIndents_IndentsTheNewLineOneLevelDeeper() =>
		Assert.AreEqual("if x then\n    |\nb", Run("if x then|\nb", LineEditKind.InsertLineBelow, new StubPolicy(EnterAction.Indent)));

	[TestMethod]
	public void InsertLineBelow_WithAPolicyThatAppendsText_StartsTheLineWithThatText()
	{
		Assert.AreEqual(
			"-- note\n-- |\nb",
			Run("-- note|\nb", LineEditKind.InsertLineBelow, new StubPolicy(EnterAction.None with { AppendText = "-- " }))
		);
	}

	[TestMethod]
	public void InsertLineBelow_WithAPolicyThatKeeps_CopiesTheIndentationOfTheCaretLine() =>
		Assert.AreEqual("  a\n  |\nb", Run("  a|\nb", LineEditKind.InsertLineBelow, new StubPolicy(EnterAction.LeaveUnchanged)));

	[TestMethod]
	public void InsertLineBelow_InAnEmptyText_StartsASecondLine() =>
		Assert.AreEqual("\n|", Run("|", LineEditKind.InsertLineBelow, fallback: LineTerminatorStyle.Lf));

	[TestMethod]
	public void InsertLineAbove_StartsAnEmptyLineAboveTheCaretLineWithTheCaretOnIt() =>
		Assert.AreEqual("a\n|\nb", Run("a\nb|", LineEditKind.InsertLineAbove));

	[TestMethod]
	public void InsertLineAbove_WithoutAPolicy_CopiesTheIndentationOfTheCaretLine() =>
		Assert.AreEqual("a\n  |\n  b", Run("a\n  b|", LineEditKind.InsertLineAbove));

	[TestMethod]
	public void InsertLineAbove_OfTheFirstLine_InsertsAtTheStartWithTheIndentationOfThatLine() =>
		Assert.AreEqual("  |\n  a", Run("  a|", LineEditKind.InsertLineAbove, fallback: LineTerminatorStyle.Lf));

	[TestMethod]
	public void InsertLineAbove_WithAPolicy_AsksForTheLineAfterTheOneAbove() =>
		Assert.AreEqual("if x then\n    |\n  b", Run("if x then\n  b|", LineEditKind.InsertLineAbove, new StubPolicy(EnterAction.Indent)));

	[TestMethod]
	public void InsertLineAbove_OfALineWithAnotherTerminator_TakesThatTerminator() =>
		Assert.AreEqual("a\r\n|\r\nb", Run("a\r\nb|", LineEditKind.InsertLineAbove));

	[TestMethod]
	public void DeleteToLineEnd_RemovesTheTextAfterTheCaretAndKeepsTheCaret() =>
		Assert.AreEqual("ab|\nef", Run("ab|cd\nef", LineEditKind.DeleteToLineEnd));

	[TestMethod]
	public void DeleteToLineEnd_AtTheEndOfALine_RemovesTheLineBreakSoTheNextLineJoins() =>
		Assert.AreEqual("ab|cd", Run("ab|\ncd", LineEditKind.DeleteToLineEnd));

	[TestMethod]
	public void DeleteToLineEnd_AtTheEndOfALineWithACrlf_RemovesBothCharacters() =>
		Assert.AreEqual("ab|cd", Run("ab|\r\ncd", LineEditKind.DeleteToLineEnd));

	[TestMethod]
	public void DeleteToLineEnd_AtTheEndOfTheText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("ab|", LineEditKind.DeleteToLineEnd));

	[TestMethod]
	public void DeleteToLineEnd_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.DeleteToLineEnd));

	[TestMethod]
	public void DeleteToLineEnd_OnAnEmptyLineBeforeAnother_RemovesTheLineBreak() => Assert.AreEqual("|b", Run("|\nb", LineEditKind.DeleteToLineEnd));

	[TestMethod]
	public void ToggleCase_OfLowerCaseText_MakesItUpperCaseAndKeepsTheSelection() =>
		Assert.AreEqual("[ABC] d", Run("[abc] d", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_OfUpperCaseText_MakesItLowerCase() => Assert.AreEqual("[abc] d", Run("[ABC] d", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_OfMixedCaseText_MakesItUpperCase() => Assert.AreEqual("[ABC]", Run("[aBc]", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_WithTheCaretInAWord_ChangesTheWholeWordAndKeepsTheCaret() =>
		Assert.AreEqual("FO|O bar", Run("fo|o bar", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_WithTheCaretRightAfterAWord_ChangesThatWord() => Assert.AreEqual("FOO| bar", Run("foo| bar", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_WithTheCaretRightBeforeAWord_ChangesThatWord() => Assert.AreEqual("foo |BAR", Run("foo |bar", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_AWordTakesDigitsAndUnderscores() => Assert.AreEqual("A_B1| c", Run("a_b1| c", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_WithTheCaretBetweenNonWordCharacters_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("a  |  b", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_OfTextWithNoLetter_ChangesNothing() => Assert.AreEqual(Unchanged, Run("[123 _]", LineEditKind.ToggleCase));

	[TestMethod]
	public void ToggleCase_OfASelectionAcrossLines_ChangesEveryLetter() => Assert.AreEqual("[A\r\nB]", Run("[a\r\nb]", LineEditKind.ToggleCase));

	private sealed class StubPolicy(EnterAction action) : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => action;
	}
}
