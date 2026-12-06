namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the scope-aware gates of the auto-closing planner: pairs that stay out of strings and comments,
/// and the lookahead by scope.
/// </summary>
[TestClass]
public sealed class AutoClosingPlannerScopeTests
{
	private static readonly CommentSyntax s_syntax = new("//", new BlockCommentSyntax("/*", "*/"), StringLiteralStyles.DoubleQuoted);

	private static readonly AutoClosingPair s_apostrophe = AutoClosingPair.SingleQuotes with
	{
		NotIn = AutoClosingScopeKinds.StringLiteral | AutoClosingScopeKinds.Comment,
	};

	private static bool Resolve(string text, int caret, string input, AutoClosingOptions options, bool classify = true)
	{
		var snapshot = new StringTextSnapshot(text);
		var probe = new AutoClosingScopeProbe(snapshot, s_syntax);

		return AutoClosingPlanner.TryPlanAction(
			new AutoClosingRequest(snapshot, CaretOffset: caret, InputText: input, options with { GetScopeAt = classify ? (_, offset) => probe.GetScopeAt(offset) : null }),
			out _
		);
	}

	private static AutoClosingOptions OptionsOf(params AutoClosingPair[] pairs) => new() { Pairs = pairs };

	[TestMethod]
	public void TheScopeOfTheOptions_IsReadOverTheSnapshotOfTheRequestAtAnOffsetInsideIt()
	{
		var snapshot = new StringTextSnapshot("ab");
		var seen = new List<(ITextSnapshot Snapshot, int Offset)>();

		AutoClosingOptions options = OptionsOf(s_apostrophe) with
		{
			GetScopeAt = (scopeSnapshot, offset) =>
			{
				seen.Add((scopeSnapshot, offset));
				return AutoClosingScopeKinds.None;
			},
		};

		AutoClosingPlanner.TryPlanAction(new AutoClosingRequest(snapshot, CaretOffset: 99, InputText: "'", options), out _);

		Assert.IsNotEmpty(seen);
		Assert.IsTrue(seen.TrueForAll(entry => ReferenceEquals(entry.Snapshot, snapshot) && entry.Offset >= 0 && entry.Offset <= snapshot.TextLength));
	}

	[TestMethod]
	public void APairThatStaysOutOfComments_DoesNotInsertInsideOne() =>
		Assert.IsFalse(Resolve(text: "// a ", caret: 5, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void APairThatStaysOutOfComments_InsertsInCode() =>
		Assert.IsTrue(Resolve(text: "x = ", caret: 4, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void APairThatStaysOutOfStrings_DoesNotInsertInsideOne() =>
		Assert.IsFalse(Resolve(text: "x = \"a \"", caret: 7, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void APairThatStaysOutOfBlockComments_DoesNotInsertInsideOne() =>
		Assert.IsFalse(Resolve(text: "/* a  */", caret: 5, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void ThePointAfterAClosedBlockComment_IsCode() =>
		Assert.IsTrue(Resolve(text: "/* a */ ", caret: 8, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void ThePointAfterAClosingQuote_IsCode() =>
		Assert.IsTrue(Resolve(text: "x = \"a\" ", caret: 8, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void ThePointAtTheEndOfALineComment_IsInsideIt() =>
		Assert.IsFalse(Resolve(text: "a // b ", caret: 7, input: "'", options: OptionsOf(s_apostrophe)));

	[TestMethod]
	public void APairWithNoExclusion_InsertsEverywhere()
	{
		Assert.IsTrue(Resolve(text: "// a ", caret: 5, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));
		Assert.IsTrue(Resolve(text: "x = \"a \"", caret: 7, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));
	}

	[TestMethod]
	public void WithoutAClassification_TheExclusionHasNoEffect() =>
		Assert.IsTrue(Resolve(text: "// a ", caret: 5, input: "'", options: OptionsOf(s_apostrophe), classify: false));

	[TestMethod]
	public void ATypedClosingText_StillSkipsInsideAString()
	{
		var options = new AutoClosingOptions
		{
			Pairs = [AutoClosingPair.Parentheses with { NotIn = AutoClosingScopeKinds.StringLiteral }],
			ClosingTextSkipTracking = AutoClosingTrackingMode.Always,
		};

		Assert.IsTrue(Resolve(text: "\"(a)\"", caret: 3, input: ")", options));
	}

	[TestMethod]
	public void TheUnmatchedCloserScan_IgnoresACloserInAStringWhenTheCaretIsInCode() =>
		Assert.IsTrue(Resolve(text: "f( \"x)\"", caret: 2, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));

	[TestMethod]
	public void TheUnmatchedCloserScan_IgnoresACloserInACommentWhenTheCaretIsInCode() =>
		Assert.IsTrue(Resolve(text: "f( // )", caret: 2, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));

	[TestMethod]
	public void TheUnmatchedCloserScan_WithoutAClassification_CountsACloserInAString() =>
		Assert.IsFalse(Resolve(text: "f( \"x)\"", caret: 2, input: "(", options: OptionsOf(AutoClosingPair.Parentheses), classify: false));

	[TestMethod]
	public void TheUnmatchedCloserScan_StillCountsACloserOfTheCaretScope()
	{
		Assert.IsFalse(Resolve(text: "f( x)", caret: 2, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));
		Assert.IsFalse(Resolve(text: "// a  b)", caret: 5, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));
	}

	[TestMethod]
	public void TheAutoCloseBeforeGate_TreatsTheStartOfACommentAsABoundary()
	{
		// The slash is no character that the preset allows in front of a pair, yet here it starts a comment.
		Assert.IsTrue(Resolve(text: "x // c", caret: 2, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));
		Assert.IsFalse(Resolve(text: "x/y", caret: 1, input: "(", options: OptionsOf(AutoClosingPair.Parentheses)));
	}
}
