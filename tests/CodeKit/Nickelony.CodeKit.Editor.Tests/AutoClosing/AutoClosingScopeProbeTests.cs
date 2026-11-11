namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies how <see cref="AutoClosingScopeProbe"/> classifies the insertion points of a text.</summary>
[TestClass]
public sealed class AutoClosingScopeProbeTests
{
	private static readonly CommentSyntax s_syntax = new(
		"//",
		new BlockCommentSyntax("/*", "*/"),
		StringLiteralStyles.DoubleQuoted | StringLiteralStyles.VerbatimDoubleQuoted
	);

	/// <summary>Classifies every insertion point of the text as <c>.</c> for code, <c>s</c> for a string or <c>c</c> for a comment.</summary>
	private static string Classify(string text, CommentSyntax? syntax = null)
	{
		var probe = new AutoClosingScopeProbe(new StringTextSnapshot(text), syntax ?? s_syntax);

		return string.Concat(
			Enumerable
				.Range(0, text.Length + 1)
				.Select(offset =>
					probe.GetScopeAt(offset) switch
					{
						AutoClosingScopeKinds.StringLiteral => 's',
						AutoClosingScopeKinds.Comment => 'c',
						_ => '.',
					}
				)
		);
	}

	[TestMethod]
	public void CodeOnly_IsEveryPointCode() => Assert.AreEqual("....", Classify("a+b"));

	[TestMethod]
	public void AString_IsInsideFromItsOpeningQuoteToTheClosingQuote() => Assert.AreEqual("...sss.", Classify("a=\"xy\""));

	[TestMethod]
	public void ALineComment_IsInsideFromAfterItsDelimiterToTheEndOfTheLine() => Assert.AreEqual("..cccc.", Classify("a// b\n"));

	[TestMethod]
	public void ALineComment_ReachesItsOwnEndOfLine() => Assert.AreEqual("..ccccc", Classify("a// bc"));

	[TestMethod]
	public void ABlockComment_IsInsideBetweenItsDelimiters() => Assert.AreEqual("..cccccc..", Classify("a/* b */c"));

	[TestMethod]
	public void AnUnclosedBlockComment_RunsToTheEndOfTheText() => Assert.AreEqual("..cccc", Classify("a/* b"));

	[TestMethod]
	public void ADelimiterInAString_StartsNoComment() => Assert.AreEqual(".sss...", Classify("\"//\" a"));

	[TestMethod]
	public void AQuoteInAComment_StartsNoString() => Assert.AreEqual(".ccccc", Classify("//\"ab"));

	[TestMethod]
	public void AnOffsetOutsideTheText_IsClamped()
	{
		var probe = new AutoClosingScopeProbe(new StringTextSnapshot("a// b"), s_syntax);

		Assert.AreEqual(AutoClosingScopeKinds.None, probe.GetScopeAt(-5));
		Assert.AreEqual(AutoClosingScopeKinds.Comment, probe.GetScopeAt(99));
	}

	[TestMethod]
	public void AnEmptyText_IsCode() => Assert.AreEqual(".", Classify(string.Empty));

	[TestMethod]
	public void ADefaultSyntax_FindsNeitherStringsNorComments() =>
		Assert.AreEqual(".........", Classify("\"a\" // b", new CommentSyntax(null, null, StringLiteralStyles.None)));

	[TestMethod]
	public void ANullSnapshot_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new AutoClosingScopeProbe(null!, s_syntax));
}
