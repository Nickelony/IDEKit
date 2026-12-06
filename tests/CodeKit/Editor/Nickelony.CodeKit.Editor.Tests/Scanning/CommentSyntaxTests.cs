namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class CommentSyntaxTests
{
	[TestMethod]
	public void Constructor_ExposesTheSuppliedDelimitersAndStyles()
	{
		var blockComment = new BlockCommentSyntax("/*", "*/", allowNesting: true);

		var syntax = new CommentSyntax("//", blockComment, StringLiteralStyles.DoubleQuoted | StringLiteralStyles.BacktickQuoted);

		Assert.AreEqual("//", syntax.LineCommentDelimiter);
		Assert.AreEqual(blockComment, syntax.BlockComment);
		Assert.AreEqual(StringLiteralStyles.DoubleQuoted | StringLiteralStyles.BacktickQuoted, syntax.StringLiteralStyles);
	}

	[TestMethod]
	public void Constructor_WithoutBlockComments_IsTheSameAsANullBlockPair()
	{
		var forwarded = new CommentSyntax("--", StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted);

		Assert.AreEqual(new CommentSyntax("--", null, StringLiteralStyles.DoubleQuoted | StringLiteralStyles.SingleQuoted), forwarded);
		Assert.AreEqual("--", forwarded.LineCommentDelimiter);
		Assert.IsNull(forwarded.BlockComment);
	}

	[TestMethod]
	public void Constructor_WithoutBlockCommentsAndABlankDelimiter_DisablesLineComments()
	{
		Assert.IsNull(new CommentSyntax(null, StringLiteralStyles.None).LineCommentDelimiter);
		Assert.IsNull(new CommentSyntax(" ", StringLiteralStyles.None).LineCommentDelimiter);
	}

	[TestMethod]
	public void Constructor_NullOrEmptyLineDelimiter_DisablesLineComments()
	{
		var nullDelimiter = new CommentSyntax(null, null, StringLiteralStyles.None);
		var emptyDelimiter = new CommentSyntax(string.Empty, null, StringLiteralStyles.None);

		Assert.IsNull(nullDelimiter.LineCommentDelimiter);
		Assert.IsNull(nullDelimiter.BlockComment);
		Assert.IsNull(emptyDelimiter.LineCommentDelimiter);
		Assert.IsNull(emptyDelimiter.BlockComment);
	}

	[TestMethod]
	public void Constructor_DefaultBlockPair_Throws()
	{
		// An uninitialized pair carries null delimiters; passing it would silently disable block
		// comments, so it is rejected instead of normalized away.
		Assert.ThrowsExactly<ArgumentException>(() => new CommentSyntax("//", default(BlockCommentSyntax), StringLiteralStyles.None));
	}

	[TestMethod]
	public void Constructor_WhitespaceOnlyLineDelimiter_DisablesLineComments()
	{
		var spaceDelimiter = new CommentSyntax(" ", null, StringLiteralStyles.None);
		var tabDelimiter = new CommentSyntax("\t", null, StringLiteralStyles.None);

		Assert.IsNull(spaceDelimiter.LineCommentDelimiter);
		Assert.IsNull(tabDelimiter.LineCommentDelimiter);

		// With line-comment awareness disabled, a space cannot start a comment.
		Assert.IsNull(CommentOperations.FindComment("a b c", spaceDelimiter));
		Assert.AreEqual("a b c", CommentOperations.RemoveComments("a b c", spaceDelimiter));
	}
}
