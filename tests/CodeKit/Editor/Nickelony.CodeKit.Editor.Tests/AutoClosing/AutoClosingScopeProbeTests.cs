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

	/// <summary>
	/// Classifies every insertion point of the text as <c>.</c> for code, <c>s</c> for a string or <c>c</c>
	/// for a comment.
	/// </summary>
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
	public void SeveralLines_AreClassifiedFromTheTextAboveThem()
	{
		// The block comment spans lines, so the points of the later lines depend on the opener above them.
		Assert.AreEqual("..cccccccc..", Classify("a/* b\nc */d"));
		Assert.AreEqual("..ccccccccc...", Classify("a/* b\n c\n*/ d"));
	}

	[TestMethod]
	public void QuestionsOnSeveralLines_GiveTheAnswersOfAnyOrder()
	{
		const string Text = "x = 1\n/* a\n b */ \"s\"\n// c\nz";

		string ascending = Classify(Text);

		var probe = new AutoClosingScopeProbe(new StringTextSnapshot(Text), s_syntax);
		char[] descending = new char[Text.Length + 1];

		for (int offset = Text.Length; offset >= 0; offset--)
		{
			descending[offset] = probe.GetScopeAt(offset) switch
			{
				AutoClosingScopeKinds.StringLiteral => 's',
				AutoClosingScopeKinds.Comment => 'c',
				_ => '.',
			};
		}

		Assert.AreEqual(ascending, new string(descending));
		Assert.AreEqual(".......ccccccccc..ss..cccc..", ascending);
	}

	[TestMethod]
	public void AQuestion_ReadsNoFurtherThanTheEndOfItsLine()
	{
		string text = "a = 1\nb = \"s\" // c\n" + string.Concat(Enumerable.Repeat("later line\n", 1_000));

		var snapshot = new ReadLimitSnapshot(new StringTextSnapshot(text));
		var probe = new AutoClosingScopeProbe(snapshot, s_syntax);

		int caret = text.IndexOf("s\"", StringComparison.Ordinal);

		Assert.AreEqual(AutoClosingScopeKinds.StringLiteral, probe.GetScopeAt(caret));
		Assert.AreEqual(AutoClosingScopeKinds.StringLiteral, probe.GetScopeAt(caret + 1));

		int endOfLine = text.IndexOf('\n', caret);

		Assert.IsLessThanOrEqualTo(endOfLine + 1, snapshot.FurthestOffsetRead);
	}

	private sealed class ReadLimitSnapshot(StringTextSnapshot inner) : ITextSnapshot
	{
		public int FurthestOffsetRead { get; private set; }

		public int TextLength => inner.TextLength;

		public int LineCount => inner.LineCount;

		public IReadOnlyList<ITextLine> Lines => inner.Lines;

		public char GetCharAt(int offset)
		{
			FurthestOffsetRead = Math.Max(FurthestOffsetRead, offset);
			return inner.GetCharAt(offset);
		}

		public string GetText(int offset, int length)
		{
			FurthestOffsetRead = Math.Max(FurthestOffsetRead, offset + length - 1);
			return inner.GetText(offset, length);
		}

		public ITextLine GetLineByOffset(int offset) => inner.GetLineByOffset(offset);

		public ITextLine GetLineByNumber(int lineNumber) => inner.GetLineByNumber(lineNumber);
	}

	[TestMethod]
	public void ANullSnapshot_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new AutoClosingScopeProbe(null!, s_syntax));
}
