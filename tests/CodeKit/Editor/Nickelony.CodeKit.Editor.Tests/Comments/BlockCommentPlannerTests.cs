namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies the block-comment toggle: wrapping, unwrapping, a caret with no selection, and the line comment fallback.
/// </summary>
[TestClass]
public sealed class BlockCommentPlannerTests
{
	private static readonly CommentSyntax s_cLike = new(
		"//",
		new BlockCommentSyntax("/*", "*/"),
		StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted
	);

	private static readonly CommentSyntax s_lua = new(
		"--",
		new BlockCommentSyntax("--[[", "]]", allowNesting: true),
		StringLiteralStyles.DoubleQuoted
	);

	private static readonly CommentSyntax s_lineOnly = new("--", null, StringLiteralStyles.None);

	/// <summary>
	/// Plans the toggle and applies it, returning the text with the new selection marked <c>[</c>...<c>]</c>,
	/// or <c>|</c> for a caret.
	/// </summary>
	private static string Toggle(string text, int start, int length, CommentSyntax syntax)
	{
		var snapshot = new StringTextSnapshot(text);

		if (!BlockCommentPlanner.TryPlan(new BlockCommentRequest(snapshot, new TextRange(start, length), syntax), out BlockCommentPlan plan))
			return "<unchanged>";

		string edited = TextEditKernel.Prepare(snapshot, plan.Edits).Edits.ApplyTo(text);

		return plan.Selection.IsEmpty
			? edited.Insert(plan.Selection.Offset, "|")
			: edited.Insert(plan.Selection.EndOffset, "]").Insert(plan.Selection.Offset, "[");
	}

	[TestMethod]
	public void ASelection_IsWrappedWithPaddedDelimiters() =>
		Assert.AreEqual("a [/* b */] c", Toggle(text: "a b c", start: 2, length: 1, syntax: s_cLike));

	[TestMethod]
	public void ASelectionAcrossLines_IsWrappedAsOneComment() =>
		Assert.AreEqual("[/* a\nb */]", Toggle(text: "a\nb", start: 0, length: 3, syntax: s_cLike));

	[TestMethod]
	public void ASelectionThatSpellsOutAComment_IsUnwrapped() =>
		Assert.AreEqual("a [b] c", Toggle(text: "a /* b */ c", start: 2, length: 7, syntax: s_cLike));

	[TestMethod]
	public void ASelectionWithPaddingAroundAComment_IsUnwrapped() =>
		Assert.AreEqual(" [b] ", Toggle(text: " /* b */ ", start: 0, length: 9, syntax: s_cLike));

	[TestMethod]
	public void ASelectionInsideAComment_UnwrapsThatComment() =>
		Assert.AreEqual("[b]", Toggle(text: "/* b */", start: 3, length: 1, syntax: s_cLike));

	[TestMethod]
	public void ACommentWithoutPadding_IsUnwrapped() => Assert.AreEqual("[b]", Toggle(text: "/*b*/", start: 0, length: 5, syntax: s_cLike));

	[TestMethod]
	public void ACaretInsideAComment_UnwrapsIt() => Assert.AreEqual("[x]", Toggle(text: "/* x */", start: 4, length: 0, syntax: s_cLike));

	[TestMethod]
	public void ACaretTouchingTheOpener_UnwrapsTheComment() => Assert.AreEqual("[x]", Toggle(text: "/* x */", start: 2, length: 0, syntax: s_cLike));

	[TestMethod]
	public void ACaretOutsideEveryComment_InsertsAnEmptyCommentAroundTheCaret() =>
		Assert.AreEqual("a/* | */b", Toggle(text: "ab", start: 1, length: 0, syntax: s_cLike));

	[TestMethod]
	public void AnUnclosedComment_LosesItsOpener() => Assert.AreEqual("[b]", Toggle(text: "/* b", start: 3, length: 0, syntax: s_cLike));

	[TestMethod]
	public void ADelimiterInAStringIsNoComment() =>
		Assert.AreEqual("\"/*\" [/* x */]", Toggle(text: "\"/*\" x", start: 5, length: 1, syntax: s_cLike));

	[TestMethod]
	public void ALuaBlockComment_UsesItsOwnDelimiters()
	{
		Assert.AreEqual("[--[[ x ]]]", Toggle(text: "x", start: 0, length: 1, syntax: s_lua));
		Assert.AreEqual("[x]", Toggle(text: "--[[ x ]]", start: 0, length: 9, syntax: s_lua));
	}

	[TestMethod]
	public void ASyntaxWithoutBlockComments_TogglesTheLineCommentsOfTheSelectedLines()
	{
		Assert.AreEqual("[-- a\n-- b]", Toggle(text: "a\nb", start: 0, length: 3, syntax: s_lineOnly));
		Assert.AreEqual("[a\nb]", Toggle(text: "-- a\n-- b", start: 0, length: 9, syntax: s_lineOnly));
	}

	[TestMethod]
	public void TheLineCommentFallback_AlignsTheDelimiters() =>
		Assert.AreEqual("[  --   a\n  -- b]", Toggle(text: "    a\n  b", start: 0, length: 9, syntax: s_lineOnly));

	[TestMethod]
	public void ASyntaxWithoutAnyComment_ChangesNothing() =>
		Assert.AreEqual("<unchanged>", Toggle(text: "a", start: 0, length: 1, syntax: new CommentSyntax(null, null, StringLiteralStyles.None)));

	[TestMethod]
	public void AnEmptyText_GetsAnEmptyComment() => Assert.AreEqual("/* | */", Toggle(text: string.Empty, start: 0, length: 0, syntax: s_cLike));

	[TestMethod]
	public void AnOutOfRangeSelection_IsClamped() => Assert.AreEqual("[/* a */]", Toggle(text: "a", start: 0, length: 99, syntax: s_cLike));

	[TestMethod]
	public void ARequestWithoutASnapshot_Throws()
	{
		BlockCommentRequest request = default;
		Assert.ThrowsExactly<ArgumentNullException>(() => BlockCommentPlanner.TryPlan(request, out _));
	}
}
