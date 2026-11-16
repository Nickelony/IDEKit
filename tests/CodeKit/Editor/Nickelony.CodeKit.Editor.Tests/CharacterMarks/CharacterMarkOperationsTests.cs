namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>
/// Verifies which characters the scan marks per kind, the byte order mark rule, the scopes it leaves
/// out and the lookups by offset.
/// </summary>
[TestClass]
public sealed class CharacterMarkOperationsTests
{
	private static readonly CommentSyntax s_cStyle = CommentSyntaxTestHelpers.CStyleDoubleQuoted;

	private static readonly CharacterMarkOptions s_noKinds = new()
	{
		MarkBidirectionalControls = false,
		MarkInvisibleCharacters = false,
		MarkNoBreakSpaces = false,
	};

	private static string Describe(IReadOnlyList<CharacterMark> marks) => string.Join(" ", marks.Select(mark => $"{mark.Offset}:{mark.Kind}"));

	[TestMethod]
	[DataRow('\u202A')]
	[DataRow('\u202B')]
	[DataRow('\u202C')]
	[DataRow('\u202D')]
	[DataRow('\u202E')]
	[DataRow('\u2066')]
	[DataRow('\u2067')]
	[DataRow('\u2068')]
	[DataRow('\u2069')]
	public void Scan_BidirectionalControl_IsMarkedWithItsKind(char control)
	{
		IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan($"a{control}b", CharacterMarkOptions.Default);

		Assert.HasCount(1, marks);
		Assert.AreEqual(new CharacterMark(Offset: 1, Character: control, Kind: CharacterMarkKind.BidirectionalControl), marks[0]);
	}

	[TestMethod]
	[DataRow('\u200B')]
	[DataRow('\u200C')]
	[DataRow('\u200D')]
	[DataRow('\u2060')]
	[DataRow('\uFEFF')]
	public void Scan_ZeroWidthCharacter_IsMarkedAsInvisible(char character)
	{
		IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan($"a{character}b", CharacterMarkOptions.Default);

		Assert.HasCount(1, marks);
		Assert.AreEqual(new CharacterMark(Offset: 1, character, Kind: CharacterMarkKind.Invisible), marks[0]);
	}

	[TestMethod]
	[DataRow('\u00A0')]
	[DataRow('\u202F')]
	public void Scan_NoBreakSpace_IsMarkedWithItsKind(char space)
	{
		IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan($"a{space}b", CharacterMarkOptions.Default);

		Assert.HasCount(1, marks);
		Assert.AreEqual(new CharacterMark(Offset: 1, Character: space, Kind: CharacterMarkKind.NoBreakSpace), marks[0]);
	}

	[TestMethod]
	public void Scan_OrdinaryText_ReturnsNothing()
	{
		// A tab, an ideographic space, the line terminators, a soft hyphen and an emoji read as they are.
		const string text = "if (a) {\r\n\treturn \"x\";\u3000\u00AD\r\n}\n\uD83D\uDE00";
		Assert.IsEmpty(CharacterMarkOperations.Scan(text, CharacterMarkOptions.Default, s_cStyle));
	}

	[TestMethod]
	public void Scan_EmptyText_ReturnsNothing() => Assert.IsEmpty(CharacterMarkOperations.Scan(string.Empty, CharacterMarkOptions.Default));

	[TestMethod]
	public void Scan_ReturnsEveryMarkInTextOrder()
	{
		Assert.AreEqual(
			"1:Invisible 3:BidirectionalControl 5:NoBreakSpace 6:Invisible",
			Describe(CharacterMarkOperations.Scan("a\u200Bb\u202Ec\u00A0\u2060d", CharacterMarkOptions.Default))
		);
	}

	[TestMethod]
	public void Scan_KindsOfOneOptionsInstance_AreMarkedWhileTheOthersAreNot()
	{
		const string text = "\u202E\u200B\u00A0";

		Assert.AreEqual(
			"1:Invisible 2:NoBreakSpace",
			Describe(CharacterMarkOperations.Scan(text, CharacterMarkOptions.Default with { MarkBidirectionalControls = false }))
		);

		Assert.AreEqual(
			"0:BidirectionalControl 2:NoBreakSpace",
			Describe(CharacterMarkOperations.Scan(text, CharacterMarkOptions.Default with { MarkInvisibleCharacters = false }))
		);

		Assert.AreEqual(
			"0:BidirectionalControl 1:Invisible",
			Describe(CharacterMarkOperations.Scan(text, CharacterMarkOptions.Default with { MarkNoBreakSpaces = false }))
		);
	}

	[TestMethod]
	public void Scan_OnlyOneKindEnabled_ReturnsOnlyThatKind()
	{
		const string text = "\u202E\u200B\u00A0";

		Assert.AreEqual("0:BidirectionalControl", Describe(CharacterMarkOperations.Scan(text, s_noKinds with { MarkBidirectionalControls = true })));
		Assert.AreEqual("1:Invisible", Describe(CharacterMarkOperations.Scan(text, s_noKinds with { MarkInvisibleCharacters = true })));
		Assert.AreEqual("2:NoBreakSpace", Describe(CharacterMarkOperations.Scan(text, s_noKinds with { MarkNoBreakSpaces = true })));
	}

	[TestMethod]
	public void Scan_NoKindEnabled_ReturnsNothing() => Assert.IsEmpty(CharacterMarkOperations.Scan("\u202E\u200B\u00A0", s_noKinds));

	[TestMethod]
	public void Scan_NullOptions_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => CharacterMarkOperations.Scan("a", null!));

	[TestMethod]
	public void Scan_ByteOrderMarkAtTheStartOfTheText_IsTheSignatureAndNotMarked() =>
		Assert.AreEqual("3:Invisible", Describe(CharacterMarkOperations.Scan("\uFEFFab\uFEFF", CharacterMarkOptions.Default)));

	[TestMethod]
	public void Scan_ByteOrderMarkAtTheStartOfALaterLine_IsMarked() =>
		Assert.AreEqual("2:Invisible", Describe(CharacterMarkOperations.Scan("a\n\uFEFFb", CharacterMarkOptions.Default)));

	[TestMethod]
	public void Scan_AnotherInvisibleCharacterAtTheStartOfTheText_IsMarked() =>
		Assert.AreEqual("0:Invisible", Describe(CharacterMarkOperations.Scan("\u200Bab", CharacterMarkOptions.Default)));

	[TestMethod]
	public void Scan_CommentsLeftOut_SkipsALineComment()
	{
		CharacterMarkOptions options = CharacterMarkOptions.Default with { MarkInComments = false };

		Assert.AreEqual("1:Invisible", Describe(CharacterMarkOperations.Scan("a\u200B // note\u200B\r\nb", options, s_cStyle)));

		Assert.AreEqual(
			"1:Invisible 2:Invisible 15:Invisible",
			Describe(CharacterMarkOperations.Scan("a\u200B\u200B // note\u200B\r\nb\u200B", options, s_cStyle))
		);
	}

	[TestMethod]
	public void Scan_CommentsLeftOut_SkipsABlockCommentAcrossLines()
	{
		Assert.AreEqual(
			"0:NoBreakSpace 12:NoBreakSpace",

			Describe(
				CharacterMarkOperations.Scan(
					"\u00A0/* a\n\u00A0b \u00A0*/\u00A0",

					CharacterMarkOptions.Default with
					{
						MarkInComments = false,
					},

					s_cStyle
				)
			)
		);
	}

	[TestMethod]
	public void Scan_StringsLeftOut_SkipsAStringButNotTheCodeAroundIt()
	{
		CharacterMarkOptions options = CharacterMarkOptions.Default with { MarkInStrings = false };
		Assert.AreEqual("0:Invisible 10:Invisible", Describe(CharacterMarkOperations.Scan("\u200Bx = \"a\u200Bb\"\u200B", options, s_cStyle)));
	}

	[TestMethod]
	public void Scan_StringsLeftOut_AMarkInACommentStaysMarked()
	{
		Assert.AreEqual(
			"10:Invisible",
			Describe(CharacterMarkOperations.Scan("\"a\u200Bb\" // c\u200B", CharacterMarkOptions.Default with { MarkInStrings = false }, s_cStyle))
		);
	}

	[TestMethod]
	public void Scan_CommentsLeftOut_AMarkInAStringStaysMarked()
	{
		Assert.AreEqual(
			"2:Invisible",
			Describe(CharacterMarkOperations.Scan("\"a\u200B// b\"", CharacterMarkOptions.Default with { MarkInComments = false }, s_cStyle))
		);
	}

	[TestMethod]
	public void Scan_CommentDelimiterInsideAString_StartsNoComment()
	{
		Assert.AreEqual(
			"6:Invisible",
			Describe(CharacterMarkOperations.Scan("\"a // \u200B\"", CharacterMarkOptions.Default with { MarkInComments = false }, s_cStyle))
		);
	}

	[TestMethod]
	public void Scan_BothScopesLeftOut_MarksOnlyCode()
	{
		CharacterMarkOptions options = CharacterMarkOptions.Default with { MarkInComments = false, MarkInStrings = false };

		Assert.AreEqual(
			"0:BidirectionalControl",
			Describe(CharacterMarkOperations.Scan("\u202E\"\u202E\" // \u202E /* \u202E */", options, s_cStyle))
		);
	}

	[TestMethod]
	public void Scan_NextLineAfterALineComment_IsCodeAgain()
	{
		Assert.AreEqual(
			"9:Invisible",
			Describe(CharacterMarkOperations.Scan("// a\u200B\r\n\r\n\u200B", CharacterMarkOptions.Default with { MarkInComments = false }, s_cStyle))
		);
	}

	[TestMethod]
	public void Scan_ScopesLeftOutWithoutASyntax_LeavesNothingOut()
	{
		Assert.AreEqual(
			"3:Invisible 6:Invisible",

			Describe(
				CharacterMarkOperations.Scan(
					"// \u200B \"\u200B\"",

					CharacterMarkOptions.Default with
					{
						MarkInComments = false,
						MarkInStrings = false,
					}
				)
			)
		);
	}

	[TestMethod]
	public void Scan_ScopesKept_NeedNoSyntaxAndMarkEverything()
	{
		Assert.AreEqual(
			"3:Invisible 6:Invisible",
			Describe(CharacterMarkOperations.Scan("// \u200B \"\u200B\"", CharacterMarkOptions.Default, s_cStyle))
		);
	}

	[TestMethod]
	public void FindFirstAtOrAfter_ReturnsTheIndexOfTheFirstMarkFromTheOffset()
	{
		IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan("a\u200Bb\u202Ec\u00A0", CharacterMarkOptions.Default);

		Assert.AreEqual(0, CharacterMarkOperations.FindFirstAtOrAfter(marks, 0));
		Assert.AreEqual(0, CharacterMarkOperations.FindFirstAtOrAfter(marks, 1));
		Assert.AreEqual(1, CharacterMarkOperations.FindFirstAtOrAfter(marks, 2));
		Assert.AreEqual(2, CharacterMarkOperations.FindFirstAtOrAfter(marks, 4));
		Assert.AreEqual(3, CharacterMarkOperations.FindFirstAtOrAfter(marks, 6));
	}

	[TestMethod]
	public void FindFirstAtOrAfter_NoMarks_ReturnsZero() => Assert.AreEqual(0, CharacterMarkOperations.FindFirstAtOrAfter([], 5));

	[TestMethod]
	public void FindAt_ReturnsTheMarkOfTheCharacterAtTheOffsetOnly()
	{
		IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan("a\u200Bb\u202E", CharacterMarkOptions.Default);

		Assert.AreEqual(CharacterMarkKind.Invisible, CharacterMarkOperations.FindAt(marks, 1)?.Kind);
		Assert.AreEqual(CharacterMarkKind.BidirectionalControl, CharacterMarkOperations.FindAt(marks, 3)?.Kind);
		Assert.IsNull(CharacterMarkOperations.FindAt(marks, 0));
		Assert.IsNull(CharacterMarkOperations.FindAt(marks, 2));
		Assert.IsNull(CharacterMarkOperations.FindAt(marks, 4));
	}

	[TestMethod]
	public void FindAt_NullMarks_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => CharacterMarkOperations.FindAt(null!, 0));

	[TestMethod]
	public void FindFirstAtOrAfter_NullMarks_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => CharacterMarkOperations.FindFirstAtOrAfter(null!, 0));

	[TestMethod]
	public void Default_MarksEveryKindInCodeCommentsAndStrings()
	{
		CharacterMarkOptions options = CharacterMarkOptions.Default;

		Assert.IsTrue(options.MarkBidirectionalControls);
		Assert.IsTrue(options.MarkInvisibleCharacters);
		Assert.IsTrue(options.MarkNoBreakSpaces);
		Assert.IsTrue(options.MarkInComments);
		Assert.IsTrue(options.MarkInStrings);
	}

	[TestMethod]
	public void Scan_EveryKind_HasACharacterThatItsOptionEnablesAndNoOtherOptionDoes()
	{
		foreach (CharacterMarkKind kind in Enum.GetValues<CharacterMarkKind>())
		{
			CharacterMarkOptions only = kind switch
			{
				CharacterMarkKind.BidirectionalControl => s_noKinds with { MarkBidirectionalControls = true },
				CharacterMarkKind.Invisible => s_noKinds with { MarkInvisibleCharacters = true },
				CharacterMarkKind.NoBreakSpace => s_noKinds with { MarkNoBreakSpaces = true },
				_ => throw new AssertFailedException($"The kind {kind} has no option in this test."),
			};

			// One character of every kind sits in the text, so the only option on must return exactly the characters of its kind.
			IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan("\u202E\u200B\u00A0 \uFEFF", only);

			Assert.IsNotEmpty(marks);
			Assert.IsTrue(marks.All(mark => mark.Kind == kind), $"The option of {kind} returned a mark of another kind.");
		}
	}

	[TestMethod]
	public void CharacterMark_NamesTheCodePointAndTheCharacter()
	{
		var mark = new CharacterMark(Offset: 4, Character: '\u202E', Kind: CharacterMarkKind.BidirectionalControl);

		Assert.AreEqual("U+202E", mark.CodePoint);
		Assert.AreEqual("RIGHT-TO-LEFT OVERRIDE", mark.Name);
		Assert.AreEqual("RLO", mark.Label);
		Assert.AreEqual("U+202E RIGHT-TO-LEFT OVERRIDE", mark.Description);
	}

	[TestMethod]
	public void CharacterMark_ACharacterOutsideTheTable_FallsBackToItsCodePoint()
	{
		var mark = new CharacterMark(Offset: 0, Character: 'x', Kind: CharacterMarkKind.Invisible);

		Assert.AreEqual("U+0078", mark.CodePoint);
		Assert.IsNull(mark.Name);
		Assert.AreEqual("U+0078", mark.Label);
		Assert.AreEqual("U+0078", mark.Description);
	}

	[TestMethod]
	public void CharacterMark_EveryMarkedCharacter_HasADistinctLabelAndAName()
	{
		string[] characters =
		[
			"\u202A",
			"\u202B",
			"\u202C",
			"\u202D",
			"\u202E",
			"\u2066",
			"\u2067",
			"\u2068",
			"\u2069",
			"\u200B",
			"\u200C",
			"\u200D",
			"\u2060",
			"\uFEFF",
			"\u00A0",
			"\u202F",
		];

		CharacterMarkOptions options = CharacterMarkOptions.Default;

		IReadOnlyList<CharacterMark> marks = CharacterMarkOperations.Scan("x" + string.Concat(characters), options);

		Assert.HasCount(characters.Length, marks);
		Assert.HasCount(characters.Length, marks.Select(mark => mark.Label).Distinct());
		Assert.IsTrue(marks.All(mark => !string.IsNullOrEmpty(mark.Name)));
	}
}
