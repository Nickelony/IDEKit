namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the re-indentation of a pasted block: the target indentation, the relative indentation of the lines
/// and the cases that stay as they are.
/// </summary>
[TestClass]
public sealed class PasteReindentPlannerTests
{
	private const string Unchanged = "<unchanged>";

	/// <summary>
	/// Plans the re-indentation and applies it; the pasted range
	/// is marked <c>&lt;&lt;</c>...<c>&gt;&gt;</c> in the text.
	/// </summary>
	private static string Run(string marked, string unit = "    ", int tabSize = 4, IIndentationPolicy? policy = null)
	{
		int open = marked.IndexOf("<<", StringComparison.Ordinal);
		int close = marked.IndexOf(">>", StringComparison.Ordinal);

		string text = marked.Remove(close, 2).Remove(open, 2);

		var snapshot = new StringTextSnapshot(text);

		var request = new PasteReindentRequest(snapshot, Pasted: TextRange.FromBounds(open, close - 2), IndentationUnit: unit, tabSize)
		{
			IndentationPolicy = policy,
		};

		IReadOnlyList<TextIncrementalEdit> edits = PasteReindentPlanner.Plan(request);

		return edits.Count == 0 ? Unchanged : TextEditKernel.Prepare(snapshot, edits).Edits.ApplyTo(text);
	}

	[TestMethod]
	public void Plan_ABlockPastedAfterIndentation_TakesThatIndentationAndKeepsTheRelativeOnes() =>
		Assert.AreEqual("    if x then\n      y\n    end", Run("    <<if x then\n  y\nend>>"));

	[TestMethod]
	public void Plan_ABlockCopiedWithItsOwnIndentation_LosesTheCommonIndentation() =>
		Assert.AreEqual("a\n  b\nc", Run("<<        a\n          b\n        c>>"));

	[TestMethod]
	public void Plan_AtTheStartOfALine_TakesTheIndentationOfTheLineAbove() => Assert.AreEqual("    x\n    a\n    b", Run("    x\n<<a\nb>>"));

	[TestMethod]
	public void Plan_AtTheStartOfALine_AsksThePolicyForTheIndentation() =>
		Assert.AreEqual("if x then\n    a\n    b", Run("if x then\n<<a\nb>>", policy: new StubPolicy(EnterAction.Indent)));

	[TestMethod]
	public void Plan_WhenThePolicyKeepsTheLine_LeavesThePasteAlone() =>
		Assert.AreEqual(Unchanged, Run("[[\n    <<a\nb>>", policy: new StubPolicy(EnterAction.LeaveUnchanged)));

	[TestMethod]
	public void Plan_WhenThePolicyKeepsTheLine_LeavesAPasteAfterCodeAlone() =>
		Assert.AreEqual(Unchanged, Run("[[\n  x(<<a,\n    b>>)", policy: new StubPolicy(EnterAction.LeaveUnchanged)));

	[TestMethod]
	public void Plan_ThePolicyIsAskedAboutTheLineBeforeThePaste()
	{
		var policy = new RecordingPolicy();

		_ = Run("if x then\n  y<<a\nb>>z", policy: policy);

		Assert.AreEqual("if x then", policy.Request.PreviousLineText);
		Assert.AreEqual("  yz", policy.Request.CurrentLineText);
		Assert.AreEqual("    ", policy.Request.IndentationUnit);
		Assert.IsTrue(policy.Request.UseSmartIndent);
	}

	[TestMethod]
	public void Plan_AfterCode_AlignsTheContinuationLinesWithTheIndentationOfTheLine() =>
		Assert.AreEqual("  foo(a,\n  b)", Run("  foo(<<a,\n    b>>)"));

	[TestMethod]
	public void Plan_AfterCode_KeepsTheRelativeIndentationOfTheContinuationLines() =>
		Assert.AreEqual("  foo(a,\n  b,\n    c)", Run("  foo(<<a,\n    b,\n      c>>)"));

	[TestMethod]
	public void Plan_APasteOfOneLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("    <<abc>>"));

	[TestMethod]
	public void Plan_APasteWhoseLaterLinesAreBlank_ChangesNothing() => Assert.AreEqual(Unchanged, Run("    <<abc\n\n  >>"));

	[TestMethod]
	public void Plan_AnEmptyRange_ChangesNothing() => Assert.AreEqual(Unchanged, Run("    a<<>>"));

	[TestMethod]
	public void Plan_ABlockThatEndsWithALineTerminator_AddsNothingAfterIt() => Assert.AreEqual("    a\n    b\n", Run("    <<a\nb\n>>"));

	[TestMethod]
	public void Plan_ABlockThatEndsWithALineTerminatorBeforeCode_IndentsTheCode() =>
		Assert.AreEqual("    a\n    b\n    tail", Run("    <<a\nb\n>>tail"));

	[TestMethod]
	public void Plan_WholeLinesPastedAboveAnIndentedLine_TakeTheIndentationOfThatLine() =>
		Assert.AreEqual("    a\n    b\n    foo", Run("<<a\nb\n>>    foo"));

	[TestMethod]
	public void Plan_BlankLinesInsideTheBlock_StayAsTheyAre() => Assert.AreEqual("    a\n\n    b", Run("    <<a\n\n  b>>"));

	[TestMethod]
	public void Plan_AFirstLineWithItsOwnIndentation_IsMovedToTheIndentationBeforeTheCaret() =>
		Assert.AreEqual("  a\n    b", Run("  <<    a\n      b>>"));

	[TestMethod]
	public void Plan_WithATabUnit_WritesTheNewIndentationWithTabs() =>
		Assert.AreEqual("\tx\n\ty\n\t\tz", Run("\t<<x\n    y\n        z>>", unit: "\t"));

	[TestMethod]
	public void Plan_PastedTabs_AreMeasuredByTheTabSize() => Assert.AreEqual("    x\n    y\n      z", Run("    <<x\n\ty\n\t  z>>", tabSize: 2));

	[TestMethod]
	public void Plan_ARangePastTheText_IsClampedToIt() => Assert.AreEqual("    a\n    b", PasteIndented("    a\nb", new TextRange(4, 100)));

	[TestMethod]
	public void Plan_WithoutASnapshotOrAUnit_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => PasteReindentPlanner.Plan(default));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			PasteReindentPlanner.Plan(
				new PasteReindentRequest(Snapshot: new StringTextSnapshot("a"), Pasted: default, IndentationUnit: null!, TabSize: 4)
			)
		);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(100_000)]
	public void Plan_ATabSizeOutsideTheBounds_Throws(int tabSize)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			PasteReindentPlanner.Plan(
				new PasteReindentRequest(Snapshot: new StringTextSnapshot("a"), Pasted: default, IndentationUnit: "    ", tabSize)
			)
		);
	}

	private static string PasteIndented(string text, TextRange pasted)
	{
		var snapshot = new StringTextSnapshot(text);
		var request = new PasteReindentRequest(snapshot, pasted, IndentationUnit: "    ", TabSize: 4);

		return TextEditKernel.Prepare(snapshot, PasteReindentPlanner.Plan(request)).Edits.ApplyTo(text);
	}

	private sealed class StubPolicy(EnterAction action) : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => action;
	}

	private sealed class RecordingPolicy : IIndentationPolicy
	{
		public IndentationRequest Request { get; private set; }

		public EnterAction GetEnterAction(in IndentationRequest request)
		{
			Request = request;
			return EnterAction.None;
		}
	}
}
