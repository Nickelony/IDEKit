using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the pass before a save: the final newline, the trim that spares the caret's line, and the line terminators.
/// </summary>
[TestClass]
public sealed class SavePassPlannerTests
{
	private static readonly SavePassOptions s_everything = new()
	{
		InsertFinalNewline = true,
		TrimTrailingWhitespace = true,
		LineTerminator = LineTerminator.CrLf,
	};

	private static string Run(string text, SavePassOptions options, int[]? carets = null, LineTerminator? fallback = null)
	{
		var snapshot = new StringTextSnapshot(text);
		var request = new SavePassRequest(snapshot, options) { CaretOffsets = carets, FallbackLineTerminator = fallback };

		return TextEditKernel.Prepare(snapshot, SavePassPlanner.Plan(request)).Edits.ApplyTo(text);
	}

	[TestMethod]
	public void Plan_AFileWithTrailingSpacesNoFinalNewlineAndMixedEndings_GetsTheConfiguredResult() =>
		Assert.AreEqual("a\r\nb\r\nc\r\nd\r\n", Run("a  \nb\t\r\nc \rd ", s_everything));

	[TestMethod]
	public void Plan_ALineThatHoldsTheCaret_KeepsItsTrailingWhitespace() =>
		Assert.AreEqual("a\r\nb  \r\nc\r\n", Run("a  \nb  \nc  ", s_everything, carets: [5]));

	[TestMethod]
	public void Plan_ALineThatBeginsInsideALiteral_SparesTheLineBeforeIt() =>
		Assert.AreEqual("a\nb  \nc\n", Run("a  \nb  \nc  ", s_everything with { LineTerminator = null, LiteralLineNumbers = new HashSet<int> { 3 } }));

	[TestMethod]
	public void Plan_ALiteralThatSpansLines_KeepsTheOpeningAndInnerLinesAndTrimsTheClosingLine()
	{
		// Line 1 opens a string, lines 2 and 3 begin inside it, and line 3 closes it, so lines 1 and 2 end inside the string.
		const string text = "s = [[  \nbody  \nend]]  \nafter  ";

		Assert.AreEqual("s = [[  \nbody  \nend]]\nafter\n", Run(text, s_everything with { LineTerminator = null, LiteralLineNumbers = new HashSet<int> { 2, 3 } }));
	}

	[TestMethod]
	public void Plan_TheEntryItselfIsNotSpared() =>
		Assert.AreEqual("a\nb\nc\n", Run("a  \nb  \nc  ", s_everything with { LineTerminator = null, LiteralLineNumbers = new HashSet<int> { 1 } }));

	[TestMethod]
	public void Plan_ALiteralLine_StillTakesTheTerminatorOfTheOptionsAndTheFinalNewline() =>
		Assert.AreEqual("a\r\nb  \r\nc  \r\n", Run("a  \nb  \nc  ", s_everything with { LiteralLineNumbers = new HashSet<int> { 3, 4 } }));

	[TestMethod]
	public void Plan_ExtraCaretOffsets_KeepTheirWhitespaceBesideTheCaretsOfTheRequest()
	{
		SavePassOptions options = s_everything with { LineTerminator = null, ExtraCaretOffsets = [5] };

		// The caret of the request sits at the end of line 3, and another view has its caret on line 2.
		Assert.AreEqual("a\nb  \nc  \nd\n", Run("a  \nb  \nc  \nd  ", options, carets: [9]));
	}

	[TestMethod]
	public void Plan_ExtraCaretOffsetsOutsideTheText_AreClampedToIt() =>
		Assert.AreEqual("a\nb \n", Run("a \nb ", s_everything with { LineTerminator = null, ExtraCaretOffsets = [100] }));

	[TestMethod]
	public void Plan_LinesOutsideTheText_MatchNothing()
	{
		SavePassOptions options = s_everything with { LineTerminator = null, LiteralLineNumbers = new HashSet<int> { 0, -1, 99 } };

		Assert.AreEqual("a\nb\n", Run("a  \nb  ", options));
	}

	[TestMethod]
	public void LiteralLineNumbers_AreEmptyByDefaultAndRefuseNull()
	{
		Assert.IsEmpty(SavePassOptions.Default.LiteralLineNumbers);
		Assert.ThrowsExactly<ArgumentNullException>(() => new SavePassOptions { LiteralLineNumbers = null! });
	}

	[TestMethod]
	public void Plan_ACaretAtTheEndOfALine_KeepsThatLine() =>
		Assert.AreEqual("a\nb \n", Run("a \nb ", s_everything with { LineTerminator = null }, carets: [5]));

	[TestMethod]
	public void Plan_ACaretOutsideTheText_IsClampedToTheLastLine() =>
		Assert.AreEqual("a\nb \n", Run("a \nb ", s_everything with { LineTerminator = null }, carets: [100]));

	[TestMethod]
	public void Plan_TheFinalNewline_TakesTheLastTerminatorOfTheText() =>
		Assert.AreEqual("a\r\nb\r\n", Run("a\r\nb", new SavePassOptions { InsertFinalNewline = true }));

	[TestMethod]
	public void Plan_TheFinalNewlineOfATextWithNoTerminator_TakesTheFallbackThenThePlatform()
	{
		Assert.AreEqual("a\r", Run("a", new SavePassOptions { InsertFinalNewline = true }, fallback: LineTerminator.Cr));
		Assert.AreEqual("a" + Environment.NewLine, Run("a", new SavePassOptions { InsertFinalNewline = true }));
		Assert.AreEqual("a" + Environment.NewLine, Run("a", new SavePassOptions { InsertFinalNewline = true }, fallback: LineTerminatorStyle.Mixed.ToTerminator()));
	}

	[TestMethod]
	public void Plan_TheFinalNewlineAfterATrimmedLastLine_ReplacesTheWhitespaceWithTheTerminator() =>
		Assert.AreEqual("a\nb\n", Run("a\nb  ", s_everything with { LineTerminator = null }));

	[TestMethod]
	public void Plan_AnEmptyText_StaysEmpty() => Assert.AreEqual(string.Empty, Run(string.Empty, s_everything));

	[TestMethod]
	public void Plan_ATextOfWhitespaceOnly_IsTrimmedToNothingAndGetsNoFinalNewline() => Assert.AreEqual(string.Empty, Run("  \t", s_everything));

	[TestMethod]
	public void Plan_ABlankLastLine_IsNotGivenAnExtraTerminator() => Assert.AreEqual("a\r\n", Run("a\r\n  ", s_everything));

	[TestMethod]
	public void Plan_ATextThatEndsWithATerminatorAlready_GetsNoSecondOne() =>
		Assert.AreEqual("a\n\n", Run("a\n\n", new SavePassOptions { InsertFinalNewline = true }));

	[TestMethod]
	public void Plan_TheLineTerminator_ConvertsEveryOtherStyleAndLeavesTheRest()
	{
		Assert.AreEqual("a\nb\nc\n", Run("a\r\nb\rc\n", new SavePassOptions { LineTerminator = LineTerminator.Lf }));
		Assert.AreEqual("a\rb\r", Run("a\r\nb\n", new SavePassOptions { LineTerminator = LineTerminator.Cr }));
	}

	[TestMethod]
	public void Plan_OnlyTheTrim_LeavesTheTerminatorsAndTheEndAlone() =>
		Assert.AreEqual("a\r\nb\nc", Run("a \r\nb\t\nc  ", new SavePassOptions { TrimTrailingWhitespace = true }));

	[TestMethod]
	public void Plan_OnlySpacesAndTabsAreTrailingWhitespace() =>
		Assert.AreEqual("a \n", Run("a  \n", new SavePassOptions { TrimTrailingWhitespace = true }));

	[TestMethod]
	public void Plan_TheDefaultOptions_PlanNothing() =>
		Assert.IsEmpty(SavePassPlanner.Plan(new SavePassRequest(new StringTextSnapshot("a \r\nb"), SavePassOptions.Default)));

	[TestMethod]
	public void Plan_ATextThatHasTheFormAlready_PlansNothing() =>
		Assert.IsEmpty(SavePassPlanner.Plan(new SavePassRequest(new StringTextSnapshot("a\r\nb\r\n"), s_everything)));

	[TestMethod]
	public void Plan_EveryEditIsOnePerLine_SoThePlanIsOneBatchThatKernelAccepts()
	{
		var snapshot = new StringTextSnapshot("a \r\nb \nc");
		IReadOnlyList<TextIncrementalEdit> edits = SavePassPlanner.Plan(new SavePassRequest(snapshot, s_everything));

		Assert.HasCount(3, edits);
		Assert.HasCount(3, TextEditKernel.Prepare(snapshot, edits).Edits.Operations);
	}

	[TestMethod]
	public void Plan_AnUndefinedTerminator_IsRejected()
	{
		var snapshot = new StringTextSnapshot("a");

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			SavePassPlanner.Plan(new SavePassRequest(snapshot, new SavePassOptions { LineTerminator = (LineTerminator)42 }))
		);

		Assert.AreEqual("request", exception.ParamName);
	}

	[TestMethod]
	[DataRow("a", DisplayName = "TextWithoutATerminator")]
	[DataRow("a\nb\n", DisplayName = "TextWithATerminator")]
	public void Plan_AnUndefinedFallbackTerminator_IsRejectedWhateverTheText(string text)
	{
		var snapshot = new StringTextSnapshot(text);
		var request = new SavePassRequest(snapshot, s_everything) { FallbackLineTerminator = (LineTerminator)42 };

		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SavePassPlanner.Plan(request));

		Assert.AreEqual("request", exception.ParamName);
	}

	[TestMethod]
	public void Plan_ADefaultRequest_IsRejected() => Assert.ThrowsExactly<ArgumentNullException>(() => SavePassPlanner.Plan(default));
}
