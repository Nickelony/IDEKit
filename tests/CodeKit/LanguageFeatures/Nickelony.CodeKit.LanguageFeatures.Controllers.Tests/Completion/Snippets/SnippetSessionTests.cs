using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion.Snippets;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies how the tabstops of an inserted snippet follow edits, mirror each other and are visited, over a string
/// that stands for the document.
/// </summary>
[TestClass]
public sealed class SnippetSessionTests
{
	[TestMethod]
	public void Create_OnlyAFinalTabstop_ReturnsNull() =>
		Assert.IsNull(SnippetSession.Create(SnippetExpander.Default.Expand("f($0)"), startOffset: 0));

	[TestMethod]
	public void Create_NoPlaceholders_ReturnsNull() => Assert.IsNull(SnippetSession.Create(SnippetExpander.Default.Expand("print"), startOffset: 0));

	[TestMethod]
	public void Create_PlaceholdersThatOverlapWithoutNesting_ReturnsNull()
	{
		var expansion = new SnippetExpansion(
			"abcdef",
			[new SnippetPlaceholder(1, new TextRange(0, 4), null), new SnippetPlaceholder(2, new TextRange(2, 4), null)]
		);

		Assert.IsNull(SnippetSession.Create(expansion, startOffset: 0));
	}

	[TestMethod]
	public void Create_PlaceholderOutsideTheText_ReturnsNull()
	{
		var expansion = new SnippetExpansion("ab", [new SnippetPlaceholder(1, new TextRange(1, 4), null)]);
		Assert.IsNull(SnippetSession.Create(expansion, startOffset: 0));
	}

	[TestMethod]
	public void Create_NegativeStart_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => SnippetSession.Create(SnippetExpander.Default.Expand("${1:a}"), startOffset: -1));

	[TestMethod]
	public void Create_StartOffset_PutsTheRangesWhereTheTextWillStand()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b})$0", "xx", out string text);

		Assert.AreEqual("xxf(a, b)", text);
		Assert.AreEqual(new TextRange(2, 7), session.Range);

		Assert.AreSequenceEqual(
			[new TextRange(4, 1), new TextRange(7, 1)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);

		Assert.AreEqual(new TextRange(9, 0), session.FinalRange);
	}

	[TestMethod]
	public void Create_WithoutAFinalTabstop_EndsTheSessionAtTheEndOfTheText()
	{
		SnippetSession session = Open("f(${1:a})", "", out _);
		Assert.AreEqual(new TextRange(4, 0), session.FinalRange);
	}

	[TestMethod]
	public void Create_SeveralFinalTabstops_EndsAtTheFirstAndLeavesTheOthersAsText()
	{
		SnippetSession session = Open("${1:a}${0:b}${0:c}", "", out string text);

		Assert.AreEqual("abc", text);
		Assert.AreEqual(new TextRange(1, 1), session.FinalRange);
	}

	[TestMethod]
	public void Create_RepeatedTabstop_GivesTheRepeatTheTextOfTheFirstOccurrence()
	{
		SnippetSession session = Open("${1:x} = $1", "", out string text);

		Assert.AreEqual("x = x", text);

		Assert.AreSequenceEqual(
			[new TextRange(0, 1), new TextRange(4, 1)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void Create_TabstopRepeatedBeforeItsDefault_GivesBothTheTextThatHasText()
	{
		Open("$1 = ${1:value}", "", out string text);
		Assert.AreEqual("value = value", text);
	}

	[TestMethod]
	public void Create_NestedTabstops_KeepsTheRangeOfEach()
	{
		SnippetSession session = Open("f(${1:foo ${2:bar}})", "", out string text);

		Assert.AreEqual("f(foo bar)", text);

		Assert.AreSequenceEqual(
			[new SnippetPlaceholder(1, new TextRange(2, 7), null), new SnippetPlaceholder(2, new TextRange(6, 3), null)],
			[.. session.Placeholders]
		);
	}

	[TestMethod]
	public void MoveNext_TabstopsOutOfTextOrder_VisitsThemByIndex()
	{
		SnippetSession session = Open("${2:b} ${1:a}", "", out _);

		Assert.AreEqual(new TextRange(2, 1), session.MoveNext());
		Assert.AreEqual(1, session.ActiveIndex);
		Assert.AreEqual(new TextRange(0, 1), session.MoveNext());
		Assert.AreEqual(2, session.ActiveIndex);
	}

	[TestMethod]
	public void MoveNext_AfterTheLastTabstop_EndsAtTheFinalTabstop()
	{
		SnippetSession session = Open("f(${1:a})$0!", "", out _);

		_ = session.MoveNext();

		TextRange caret = session.MoveNext();

		Assert.AreEqual(new TextRange(4, 0), caret);
		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void MoveNext_NestedTabstops_VisitsTheOuterOneBeforeTheInnerOne()
	{
		SnippetSession session = Open("f(${1:foo ${2:bar}})", "", out _);

		Assert.AreEqual(new TextRange(2, 7), session.MoveNext());
		Assert.AreEqual(new TextRange(6, 3), session.MoveNext());
	}

	[TestMethod]
	public void MoveNext_TouchingTabstops_VisitsBoth()
	{
		SnippetSession session = Open("${1:name}${2:args}", "", out _);

		Assert.AreEqual(new TextRange(0, 4), session.MoveNext());
		Assert.AreEqual(new TextRange(4, 4), session.MoveNext());
	}

	[TestMethod]
	public void MoveNext_RepeatedTabstop_SelectsTheFirstOccurrence()
	{
		SnippetSession session = Open("${1:x} = $1", "", out _);
		Assert.AreEqual(new TextRange(0, 1), session.MoveNext());
	}

	[TestMethod]
	public void MovePrevious_WithNoTabstopCurrent_ShowsTheFirstTabstop()
	{
		SnippetSession session = Open("${1:a} ${2:b}", "", out _);

		Assert.AreEqual(new TextRange(0, 1), session.MovePrevious());
		Assert.AreEqual(1, session.ActiveIndex);
	}

	[TestMethod]
	public void MovePrevious_OnTheFirstTabstop_StaysThere()
	{
		SnippetSession session = Open("${1:a} ${2:b}", "", out _);

		_ = session.MoveNext();

		Assert.AreEqual(new TextRange(0, 1), session.MovePrevious());
		Assert.IsFalse(session.IsEnded);
	}

	[TestMethod]
	public void MovePrevious_OnALaterTabstop_ReturnsToTheOneBefore()
	{
		SnippetSession session = Open("${1:a} ${2:b}", "", out _);

		_ = session.MoveNext();
		_ = session.MoveNext();

		Assert.AreEqual(new TextRange(0, 1), session.MovePrevious());
		Assert.AreEqual(1, session.ActiveIndex);
	}

	[TestMethod]
	public void Finish_EndsTheSessionAtTheEndOfTheFinalTabstop()
	{
		SnippetSession session = Open("f(${1:a})${0:tail}", "", out _);

		Assert.AreEqual(8, session.Finish());
		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void HandleTextChanged_TypingOverTheSelectedTabstop_ReplacesItAndCopiesItIntoTheRepeats()
	{
		SnippetSession session = Open("local ${1:x} = $1", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 6, removed: 1, inserted: "ab");

		Assert.AreEqual("local ab = ab", text);

		Assert.AreSequenceEqual(
			[new TextRange(6, 2), new TextRange(11, 2)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void HandleTextChanged_TypingOneCharacterAtATime_KeepsTheRepeatsEqual()
	{
		SnippetSession session = Open("local ${1:x} = $1", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 6, removed: 1, inserted: "a");
		Replace(session, ref text, offset: 7, removed: 0, inserted: "b");
		Replace(session, ref text, offset: 8, removed: 0, inserted: "c");

		Assert.AreEqual("local abc = abc", text);
		Assert.AreEqual(text.Length, session.Finish());
	}

	[TestMethod]
	public void HandleTextChanged_TypingInARepeat_CopiesItIntoTheFirstOccurrence()
	{
		SnippetSession session = Open("local ${1:x} = $1", "", out string text);

		// A caret inside a tabstop makes it the current one, so the text typed at its end joins it and not the final tabstop that ends there too.
		session.HandleCaretMoved(11);

		Replace(session, ref text, offset: 11, removed: 0, inserted: "y");

		Assert.AreEqual("local xy = xy", text);
	}

	[TestMethod]
	public void HandleTextChanged_DeletingTheTextOfATabstop_LeavesAnEmptyTabstopThatTakesLaterTyping()
	{
		SnippetSession session = Open("f(${1:abc}, $1)", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 2, removed: 3, inserted: string.Empty);

		Assert.AreEqual("f(, )", text);

		Replace(session, ref text, offset: 2, removed: 0, inserted: "z");

		Assert.AreEqual("f(z, z)", text);
	}

	[TestMethod]
	public void HandleTextChanged_TextTypedAtTheEndOfTheCurrentTabstop_JoinsIt()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b})", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 3, removed: 0, inserted: "x");

		Assert.AreSequenceEqual(
			[new TextRange(2, 2), new TextRange(6, 1)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void HandleTextChanged_TouchingTabstops_NeverTakeTheTextTypedInTheirNeighbor()
	{
		SnippetSession session = Open("${1:name}${2:args}", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 0, removed: 4, inserted: "x");

		Assert.AreEqual("xargs", text);

		Assert.AreSequenceEqual(
			[new TextRange(0, 1), new TextRange(1, 4)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 1, removed: 4, inserted: "yz");

		Assert.AreEqual("xyz", text);

		Assert.AreSequenceEqual(
			[new TextRange(0, 1), new TextRange(1, 2)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void HandleTextChanged_EmptyTouchingTabstops_TextTypedInTheCurrentOneStaysInIt()
	{
		SnippetSession session = Open("f($1$2)", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 2, removed: 0, inserted: "a");

		Assert.AreSequenceEqual(
			[new TextRange(2, 1), new TextRange(3, 0)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 3, removed: 0, inserted: "b");

		Assert.AreSequenceEqual(
			[new TextRange(2, 1), new TextRange(3, 1)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void HandleTextChanged_TypingInTheInnerTabstop_GrowsTheOuterOne()
	{
		SnippetSession session = Open("f(${1:foo ${2:bar}})", "", out string text);

		_ = session.MoveNext();
		_ = session.MoveNext();

		Replace(session, ref text, offset: 6, removed: 3, inserted: "quux");

		Assert.AreEqual("f(foo quux)", text);

		Assert.AreSequenceEqual(
			[new SnippetPlaceholder(1, new TextRange(2, 8), null), new SnippetPlaceholder(2, new TextRange(6, 4), null)],
			[.. session.Placeholders]
		);
	}

	[TestMethod]
	public void HandleTextChanged_TypingOverTheOuterTabstop_DropsTheInnerOne()
	{
		SnippetSession session = Open("f(${1:foo ${2:bar}}, ${3:c})", "", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 2, removed: 7, inserted: "x");

		Assert.AreEqual("f(x, c)", text);
		Assert.AreSequenceEqual([1, 3], [.. session.Placeholders.Select(static placeholder => placeholder.Index)]);

		Assert.AreEqual(new TextRange(5, 1), session.MoveNext());
	}

	[TestMethod]
	public void HandleTextChanged_TypingInTheInnerTabstop_UpdatesTheRepeatOfTheOuterOne()
	{
		SnippetSession session = Open("${1:foo ${2:bar}} = $1", "", out string text);

		Assert.AreEqual("foo bar = foo bar", text);

		_ = session.MoveNext();
		_ = session.MoveNext();

		Replace(session, ref text, offset: 4, removed: 3, inserted: "baz!");

		Assert.AreEqual("foo baz! = foo baz!", text);
	}

	[TestMethod]
	public void HandleTextChanged_TextTypedBeforeTheSnippet_MovesEveryRange()
	{
		SnippetSession session = Open("f(${1:a})", "xx", out string text);

		_ = session.MoveNext();

		Replace(session, ref text, offset: 0, removed: 0, inserted: "yy");

		Assert.AreEqual(new TextRange(4, 4), session.Range);
		Assert.AreSequenceEqual([new TextRange(6, 1)], [.. session.Placeholders.Select(static placeholder => placeholder.Range)]);
		Assert.IsFalse(session.IsEnded);
	}

	[TestMethod]
	public void HandleTextChanged_TextTypedAfterTheSnippet_LeavesEveryRange()
	{
		SnippetSession session = Open(snippet: "f(${1:a})", before: "xx", out string text, after: "; ");

		Replace(session, ref text, offset: text.Length - 1, removed: 0, inserted: "yy");

		Assert.AreEqual(new TextRange(2, 4), session.Range);
		Assert.AreSequenceEqual([new TextRange(4, 1)], [.. session.Placeholders.Select(static placeholder => placeholder.Range)]);
	}

	[TestMethod]
	public void HandleTextChanged_TextTypedBetweenTabstops_GrowsTheSnippetAndMovesTheLaterTabstops()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b})", "", out string text);

		Replace(session, ref text, offset: 4, removed: 0, inserted: "__");

		Assert.AreEqual("f(a,__ b)", text);
		Assert.AreEqual(new TextRange(0, 9), session.Range);

		Assert.AreSequenceEqual(
			[new TextRange(2, 1), new TextRange(7, 1)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void HandleTextChanged_TextTypedAtTheStartOfTheSnippet_StaysOutsideIt()
	{
		SnippetSession session = Open("a${1:b}", "xx", out string text);

		Replace(session, ref text, offset: 2, removed: 0, inserted: "yy");

		Assert.AreEqual(new TextRange(4, 2), session.Range);
	}

	[TestMethod]
	public void HandleTextChanged_AnEditThatCutsAcrossTheEdgeOfATabstop_EndsTheSession()
	{
		SnippetSession session = Open("f(${1:abc})", "", out string text);

		Replace(session, ref text, offset: 1, removed: 3, inserted: "Z");

		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void HandleTextChanged_AnEditThatReplacesTheWholeSnippet_EndsTheSession()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b})", "xx", out string text);

		Replace(session, ref text, offset: 2, removed: text.Length - 2, inserted: "re");

		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void HandleTextChanged_DeletionThatCoversATabstopAndItsSurroundings_DropsOnlyThatTabstop()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b}, ${3:c})", "", out string text);

		Replace(session, ref text, offset: 2, removed: 3, inserted: string.Empty);

		Assert.AreEqual("f(b, c)", text);
		Assert.AreSequenceEqual([2, 3], [.. session.Placeholders.Select(static placeholder => placeholder.Index)]);
		Assert.AreEqual(new TextRange(2, 1), session.MoveNext());
	}

	[TestMethod]
	public void HandleTextChanged_AnEditThatDropsTheLastTabstop_EndsTheSession()
	{
		SnippetSession session = Open("f(${1:a})", "", out string text);

		Replace(session, ref text, offset: 1, removed: 3, inserted: "(");

		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void HandleTextChanged_TextTypedAtTheFinalTabstop_GrowsIt()
	{
		SnippetSession session = Open("f(${1:a})", "", out string text);

		Replace(session, ref text, offset: 4, removed: 0, inserted: "x");

		Assert.AreEqual(new TextRange(4, 1), session.FinalRange);
		Assert.AreEqual(new TextRange(0, 5), session.Range);
		Assert.AreEqual(new TextRange(2, 1), session.MoveNext());
	}

	[TestMethod]
	public void HandleTextChanged_AfterTheSessionEnded_ReturnsNoEdits()
	{
		SnippetSession session = Open("${1:x} = $1", "", out string text);

		session.End();

		Assert.IsEmpty(session.HandleTextChanged([TextChange.FromInsertedText(0, 1, "ab")], new StringTextSnapshot(text[1..].Insert(0, "ab"))));
	}

	[TestMethod]
	public void HandleTextChanged_AChangeThatLeavesTheTextShorterThanTheSnippet_EndsTheSession()
	{
		SnippetSession session = Open("f(${1:a})", "", out _);

		IReadOnlyList<TextIncrementalEdit> edits = session.HandleTextChanged([TextChange.FromInsertedText(1, 0, "x")], new StringTextSnapshot("f("));

		Assert.IsEmpty(edits);
		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void HandleTextChanged_SeveralChangesOfOneBatch_AreFollowedInOrder()
	{
		SnippetSession session = Open("f(x ${1:a}, ${2:b})", "", out string text);

		// The batch inserts behind the first tabstop first and in front of its text after it, as an edit of two ranges reports them.
		string edited = text.Insert(6, "__").Insert(2, "--");

		_ = session.HandleTextChanged([TextChange.FromInsertedText(6, 0, "__"), TextChange.FromInsertedText(2, 0, "--")], new StringTextSnapshot(edited));

		Assert.AreEqual("f(--x a,__ b)", edited);

		Assert.AreSequenceEqual(
			[new TextRange(6, 1), new TextRange(11, 1)],
			[.. session.Placeholders.Select(static placeholder => placeholder.Range)]
		);
	}

	[TestMethod]
	public void HandleCaretMoved_OutsideTheSnippet_EndsTheSession()
	{
		SnippetSession session = Open("f(${1:a})", "xx", out _);

		session.HandleCaretMoved(1);

		Assert.IsTrue(session.IsEnded);
	}

	[TestMethod]
	public void HandleCaretMoved_AtTheEdgesOfTheSnippet_KeepsTheSession()
	{
		SnippetSession session = Open("f(${1:a})", "xx", out _);

		session.HandleCaretMoved(2);
		session.HandleCaretMoved(6);

		Assert.IsFalse(session.IsEnded);
	}

	[TestMethod]
	public void HandleCaretMoved_InsideAnotherTabstop_MakesItCurrent()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b})", "", out _);

		_ = session.MoveNext();

		session.HandleCaretMoved(6);

		Assert.AreEqual(2, session.ActiveIndex);
	}

	[TestMethod]
	public void HandleCaretMoved_InTheTextBetweenTabstops_KeepsTheCurrentOne()
	{
		SnippetSession session = Open("f(${1:a}, ${2:b})", "", out _);

		_ = session.MoveNext();

		session.HandleCaretMoved(4);

		Assert.AreEqual(1, session.ActiveIndex);
	}

	[TestMethod]
	public void MoveNext_AfterTheCaretEnteredAnotherTabstop_ContinuesFromThatTabstop()
	{
		SnippetSession session = Open("${1:a} ${2:b} ${3:c}", "", out _);

		_ = session.MoveNext();

		session.HandleCaretMoved(3);

		Assert.AreEqual(new TextRange(4, 1), session.MoveNext());
		Assert.AreEqual(3, session.ActiveIndex);
	}

	[TestMethod]
	public void HandleTextChanged_ReturnedEdits_AreInDescendingOrderOfTheirRanges()
	{
		SnippetSession session = Open("${1:x} $1 $1", "", out string text);

		string edited = text[1..].Insert(0, "abc");

		IReadOnlyList<TextIncrementalEdit> edits = session.HandleTextChanged([TextChange.FromInsertedText(0, 1, "abc")], new StringTextSnapshot(edited));

		Assert.AreEqual(2, edits.Count);
		Assert.IsGreaterThan(edits[1].Range.Offset, edits[0].Range.Offset);
		Assert.AreEqual("abc", edits[0].NewText);
	}

	// Opens the snippet after a prefix and before a suffix, and returns the document text that results.
	private static SnippetSession Open(string snippet, string before, out string text, string after = "")
	{
		SnippetSession session =
			SnippetSession.Create(SnippetExpander.Default.Expand(snippet), before.Length)
			?? throw new AssertFailedException("The snippet has no tabstop to visit.");

		text = before + session.Text + after;

		return session;
	}

	// Applies one replacement to the text, lets the session follow it, and applies the mirror edits that the session returns.
	private static void Replace(SnippetSession session, ref string text, int offset, int removed, string inserted)
	{
		string edited = text.Remove(offset, removed).Insert(offset, inserted);

		foreach (TextIncrementalEdit edit in session.HandleTextChanged([TextChange.FromInsertedText(offset, removed, inserted)], new StringTextSnapshot(edited)))
			edited = edited.Remove(edit.Range.Offset, edit.Range.Length).Insert(edit.Range.Offset, edit.NewText);

		string result = edited;

		text = result;

		if (session.IsEnded)
			return;

		// The ranges of a tabstop that is not dropped always address text that its repeats share.
		foreach (IGrouping<int, SnippetPlaceholder> group in session.Placeholders.GroupBy(static placeholder => placeholder.Index))
		{
			string[] texts = [.. group.Select(placeholder => result.Substring(placeholder.Range.Offset, placeholder.Range.Length)).Distinct()];
			Assert.HasCount(1, texts, $"The repeats of the tabstop {group.Key} hold different text.");
		}
	}
}
