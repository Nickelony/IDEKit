namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies the comment continuation that Enter adds, and the policy that applies it.</summary>
[TestClass]
public sealed class CommentContinuationPlannerTests
{
	private static readonly CommentSyntax s_cLike = new("//", new BlockCommentSyntax("/*", "*/"), StringLiteralStyles.DoubleQuoted);

	private static readonly CommentSyntax s_lua = new(
		"--",
		new BlockCommentSyntax("--[[", "]]", allowNesting: true),
		StringLiteralStyles.DoubleQuoted
	);

	private static string? Plan(string previousLine, CommentSyntax syntax)
	{
		return CommentContinuationPlanner.TryPlan(
			previousLineText: previousLine,
			syntax,
			snapshot: null,
			previousLineOffset: 0,
			out string? continuation
		)
			? continuation
			: null;
	}

	// The last line of the text is the line above the new one, and the lines before it are the document above it.
	private static string? PlanLastLine(string text, CommentSyntax syntax)
	{
		int lineStart = text.LastIndexOf('\n') + 1;

		return CommentContinuationPlanner.TryPlan(
			previousLineText: text[lineStart..],
			syntax,
			snapshot: new StringTextSnapshot(text),
			previousLineOffset: lineStart,
			out string? continuation
		)
			? continuation
			: null;
	}

	[TestMethod]
	[DataRow("// foo", "// ", DisplayName = "ALineCommentContinuesWithItsMarkerAndSpace")]
	[DataRow("    //foo", "//", DisplayName = "AMarkerWithoutSpaceContinuesWithoutOne")]
	[DataRow("\t//   foo", "//   ", DisplayName = "TheWhitespaceAfterTheMarkerIsKept")]
	[DataRow("/// summary", "/// ", DisplayName = "ADocumentationMarkerKeepsItsThirdSlash")]
	public void ALineComment_ContinuesWithItsOwnMarker(string previousLine, string expected) =>
		Assert.AreEqual(expected, Plan(previousLine, s_cLike));

	[TestMethod]
	[DataRow("// ", DisplayName = "ACommentWithNoTextEndsTheComment")]
	[DataRow("//", DisplayName = "AMarkerAloneEndsTheComment")]
	[DataRow("x = 1 // note", DisplayName = "ACommentAfterCodeDoesNotContinue")]
	[DataRow("plain text", DisplayName = "ACodeLineContinuesNothing")]
	[DataRow("", DisplayName = "AnEmptyLineContinuesNothing")]
	public void ALineThatContinuesNoComment_PlansNothing(string previousLine) => Assert.IsNull(Plan(previousLine, s_cLike));

	[TestMethod]
	[DataRow("/* start", " * ", DisplayName = "TheLineThatOpensABlockAddsAStar")]
	[DataRow("    /** doc", " * ", DisplayName = "AnIndentedDocumentationOpenerAddsAStar")]
	[DataRow("x = 1; /* start\n * text", "* ", DisplayName = "AStarLineAddsAStarUnderIt")]
	[DataRow("/**\n *", "* ", DisplayName = "AnEmptyStarLineAddsAStar")]
	[DataRow("/**\n * a\n * b\n * c", "* ", DisplayName = "TheLaterLinesOfALongCommentKeepTheirStar")]
	[DataRow("/*\n\n * after a blank line", "* ", DisplayName = "ABlankLineDoesNotEndTheComment")]
	public void AStarStyleBlockComment_ContinuesWithStars(string text, string expected) => Assert.AreEqual(expected, PlanLastLine(text, s_cLike));

	[TestMethod]
	[DataRow("var x = a\n    * factor;", DisplayName = "AStarThatContinuesAnExpressionIsCode")]
	[DataRow("var x = a\n    *", DisplayName = "AStarAloneAtTheStartOfACodeLineIsCode")]
	[DataRow("/* done */\n * b", DisplayName = "AStarLineAfterAClosedCommentIsCode")]
	[DataRow("/**\n * a\n */\n * b", DisplayName = "AStarLineAfterTheLineThatClosesTheCommentIsCode")]
	[DataRow("// /* not a block\n * b", DisplayName = "ABlockOpenerInALineCommentOpensNothing")]
	[DataRow("var s = \"/*\";\n * b", DisplayName = "ABlockOpenerInAStringOpensNothing")]
	public void AStarLineOutsideABlockComment_ContinuesNothing(string text) => Assert.IsNull(PlanLastLine(text, s_cLike));

	[TestMethod]
	public void AStarLine_WithoutTheDocument_ContinuesNothing() => Assert.IsNull(Plan(" * text", s_cLike));

	[TestMethod]
	[DataRow("/* one line */", DisplayName = "ABlockThatClosesOnItsLine")]
	[DataRow(" */", DisplayName = "TheLineThatClosesABlock")]
	[DataRow("*/", DisplayName = "ACloserAtTheLineStart")]
	[DataRow(" * text */", DisplayName = "AStarLineThatCloses")]
	[DataRow("*ptr = 1;", DisplayName = "AStarThatStartsCode")]
	public void ABlockCommentThatEnds_PlansNothing(string previousLine) => Assert.IsNull(Plan(previousLine, s_cLike));

	[TestMethod]
	public void ALuaBlockOpener_IsNotALineComment()
	{
		Assert.IsNull(Plan("--[[ start", s_lua));
		Assert.AreEqual("-- ", Plan("-- note", s_lua));
		Assert.AreEqual("--- ", Plan("--- @param x", s_lua));
	}

	[TestMethod]
	public void ASyntaxWithNoComments_PlansNothing() => Assert.IsNull(Plan("// x", new CommentSyntax(null, null, StringLiteralStyles.None)));

	[TestMethod]
	public void ThePolicy_WithANullPreviousLine_Throws()
	{
		var policy = new CommentContinuationPolicy(new StubPolicy(EnterAction.None), s_cLike);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			policy.GetEnterAction(
				new IndentationRequest(PreviousLineText: null!, CurrentLineText: string.Empty, IndentationUnit: "    ", UseSmartIndent: true)
			)
		);
	}

	private sealed class StubPolicy(EnterAction action) : IIndentationPolicy
	{
		public EnterAction GetEnterAction(in IndentationRequest request) => action;
	}

	[TestMethod]
	public void ThePolicy_ContinuesACommentAndKeepsTheIndentation()
	{
		var policy = new CommentContinuationPolicy(new StubPolicy(EnterAction.Indent), s_cLike);

		EnterAction action = policy.GetEnterAction(
			new IndentationRequest(PreviousLineText: "// then", CurrentLineText: string.Empty, IndentationUnit: "    ", UseSmartIndent: true)
		);

		Assert.AreEqual(EnterAction.None with { AppendText = "// " }, action);
	}

	[TestMethod]
	public void ThePolicy_AStarLineThatContinuesAnExpression_LeavesTheLineToTheWrappedPolicy()
	{
		var policy = new CommentContinuationPolicy(new StubPolicy(EnterAction.Indent), s_cLike);
		const string Document = "var x = a\n        * factor;";

		EnterAction action = policy.GetEnterAction(
			new IndentationRequest(
				PreviousLineText: "        * factor;",
				CurrentLineText: string.Empty,
				IndentationUnit: "    ",
				UseSmartIndent: true
			)
			{
				Snapshot = new StringTextSnapshot(Document),
				PreviousLineOffset = Document.IndexOf('\n') + 1,
			}
		);

		Assert.AreEqual(EnterAction.Indent, action);
	}

	[TestMethod]
	public void ThePolicy_AStarLineInsideABlockComment_ContinuesItWithAStar()
	{
		var policy = new CommentContinuationPolicy(new StubPolicy(EnterAction.Indent), s_cLike);
		const string Document = "/**\n * text";

		EnterAction action = policy.GetEnterAction(
			new IndentationRequest(PreviousLineText: " * text", CurrentLineText: string.Empty, IndentationUnit: "    ", UseSmartIndent: true)
			{
				Snapshot = new StringTextSnapshot(Document),
				PreviousLineOffset = Document.IndexOf('\n') + 1,
			}
		);

		Assert.AreEqual(EnterAction.None with { AppendText = "* " }, action);
	}

	[TestMethod]
	public void ThePolicy_LeavesAnyOtherLineToTheWrappedPolicy()
	{
		var policy = new CommentContinuationPolicy(new StubPolicy(EnterAction.Indent), s_cLike);

		EnterAction action = policy.GetEnterAction(
			new IndentationRequest(PreviousLineText: "if x then", CurrentLineText: string.Empty, IndentationUnit: "    ", UseSmartIndent: true)
		);

		Assert.AreEqual(EnterAction.Indent, action);
	}

	[TestMethod]
	public void ThePolicy_WithSmartIndentOff_LeavesEveryLineToTheWrappedPolicy()
	{
		var policy = new CommentContinuationPolicy(new StubPolicy(EnterAction.None), s_cLike);

		EnterAction action = policy.GetEnterAction(
			new IndentationRequest(PreviousLineText: "// then", CurrentLineText: string.Empty, IndentationUnit: "    ", UseSmartIndent: false)
		);

		Assert.AreEqual(EnterAction.None, action);
	}

	[TestMethod]
	public void ThePolicy_WithoutAWrappedPolicy_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommentContinuationPolicy(null!, s_cLike));
}
