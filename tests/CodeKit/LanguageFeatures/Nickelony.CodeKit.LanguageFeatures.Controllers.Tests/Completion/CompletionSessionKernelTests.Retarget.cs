using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// Verifies how the kernel carries a decision over to the caret of a later snapshot: onto the grown word,
/// or not at all once the caret left it. It also verifies the check for a word at the caret that the scheduled word
/// request makes.
/// </summary>
public sealed partial class CompletionSessionKernelTests
{
	private static readonly IReadOnlyList<CompletionItem> s_retargetItems = [new CompletionItem("byte"), new CompletionItem("rep")];

	[TestMethod]
	[DataRow("pri", 3, true)]
	[DataRow("pri1", 4, true)]
	[DataRow("pri ", 4, false)]
	[DataRow("", 0, false)]
	[DataRow("pri", 0, false)]
	public void IsCaretInWord_DefaultLocator_RequiresAWordEndingAtTheCaret(string text, int caretOffset, bool expected) =>
		Assert.AreEqual(expected, new CompletionSessionKernel().IsCaretInWord(new StringTextSnapshot(text), caretOffset));

	[TestMethod]
	public void IsCaretInWord_LocatorWordReachingPastTheCaret_AcceptsTheCaretInsideIt()
	{
		var kernel = new CompletionSessionKernel(wordLocator: (_, _) => new CompletionWordSpan("print", new TextRange(0, 5)));

		Assert.IsTrue(kernel.IsCaretInWord(new StringTextSnapshot("print"), 2));
		Assert.IsFalse(kernel.IsCaretInWord(new StringTextSnapshot("print"), 0));
	}

	[TestMethod]
	public void IsCaretInWord_LocatorRangeOutsideTheSnapshot_Throws()
	{
		Assert.ThrowsExactly<InvalidOperationException>(() =>
			new CompletionSessionKernel(wordLocator: (_, _) => new CompletionWordSpan("x", new TextRange(0, 9))).IsCaretInWord(
				new StringTextSnapshot("x"),
				1
			)
		);
	}

	[TestMethod]
	public void TryRetarget_WordGrewByTyping_MovesTheDecisionToTheGrownWordAndFiltersItsItems()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 9,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(7, 2), result.ReplacementRange);
		Assert.AreSequenceEqual(["rep"], [.. result.Items!.Select(item => item.Label)]);
	}

	[TestMethod]
	public void TryRetarget_WordGrewByTyping_FiltersTheItemsWithTheConfiguredFilter()
	{
		var kernel = new CompletionSessionKernel(filter: CompletionFilter.FilterByFuzzyWord);

		CompletionItem[] items = [new("print"), new("print_screen_buffer"), new("unrelated")];

		bool retargeted = kernel.TryRetarget(
			directive: CompletionSessionDirective.Open(items, new TextRange(7, 0)),
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.psb"),
			caretOffset: 10,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(7, 3), result.ReplacementRange);
		Assert.AreSequenceEqual(["print_screen_buffer"], [.. result.Items!.Select(item => item.Label)]);
	}

	[TestMethod]
	public void TryRetarget_NoItemMatchesTheGrownWord_ReportsNoMatches()
	{
		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0)),
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.zz"),
			caretOffset: 9,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(CompletionSessionDirective.NoMatches, result);
	}

	[TestMethod]
	public void TryRetarget_TheFilterReturnsNull_Throws()
	{
		var kernel = new CompletionSessionKernel(filter: (_, _) => null!);

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			kernel.TryRetarget(
				directive: CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0)),
				requestSnapshot: new StringTextSnapshot("string."),
				snapshot: new StringTextSnapshot("string.re"),
				caretOffset: 9,
				retargeted: out _
			)
		);
	}

	[TestMethod]
	public void TryRetarget_CaretMovedBackInsideTheTypedText_MovesTheDecisionToTheShorterWord()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 8,
			retargeted: out CompletionSessionDirective result
		);

		// The caret still sits in the part typed since the request, so the answer holds for the word up to it.
		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(7, 1), result.ReplacementRange);
	}

	[TestMethod]
	public void TryRetarget_WordWithTextGrewByTyping_KeepsTheStartAndExtendsTheEnd()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 1));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string.r"),
			snapshot: new StringTextSnapshot("string.rep"),
			caretOffset: 10,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(7, 3), result.ReplacementRange);
	}

	[TestMethod]
	public void TryRetarget_NothingChanged_ReturnsTheDecisionUnchanged()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string."),
			caretOffset: 7,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(decision, result);
	}

	[TestMethod]
	public void TryRetarget_SpaceTypedAfterTheWord_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string. "),
			caretOffset: 8,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsFalse(retargeted);
		Assert.AreEqual(default, result);
	}

	[TestMethod]
	public void TryRetarget_SpaceTypedAfterAGrownWord_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re "),
			caretOffset: 10,
			retargeted: out _
		);

		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_CaretMovedBeforeTheWord_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string."),
			caretOffset: 0,
			retargeted: out _
		);

		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_CaretMovedBackInsideTheRequestWord_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 2));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string.re"),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 8,
			retargeted: out _
		);

		// The items were filtered by the longer word, so a shorter one would show an incomplete list.
		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_RequestWordEditedSinceTheRequest_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 2));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string.re"),
			snapshot: new StringTextSnapshot("string.rxp"),
			caretOffset: 10,
			retargeted: out _
		);

		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_SameLengthEditBeforeTheWordOnItsLine_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		// The text before the word changed while its length and the word's offset did not, so the items describe another receiver.
		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("number.re"),
			caretOffset: 9,
			retargeted: out _
		);

		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_SameLengthEditOnAnEarlierLine_StillMovesTheDecisionToTheGrownWord()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(9, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("a\nstring."),
			snapshot: new StringTextSnapshot("b\nstring.re"),
			caretOffset: 11,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(9, 2), result.ReplacementRange);
	}

	[TestMethod]
	public void TryRetarget_LineBreakBeforeTheWordBecameACharacter_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(2, 2));

		// The word began its own line and now follows a member access: its offset and its text are unchanged, but the receiver is another.
		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("x\nre"),
			snapshot: new StringTextSnapshot("x.re"),
			caretOffset: 4,
			retargeted: out _
		);

		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_TextInsertedBeforeTheWord_Declines()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("--string.re"),
			caretOffset: 11,
			retargeted: out _
		);

		// The word at the caret starts two characters later than the decision's range, so the range names another word.
		Assert.IsFalse(retargeted);
	}

	[TestMethod]
	public void TryRetarget_ConfiguredLocator_DecidesWhatTheWordIs()
	{
		// A locator whose word runs from the last space to the caret, so a hyphen belongs to the word.
		var kernel = new CompletionSessionKernel(
			wordLocator: (snapshot, caretOffset) =>
			{
				string text = snapshot.GetText(0, caretOffset);
				int start = text.LastIndexOf(' ') + 1;

				return new CompletionWordSpan(text[start..], new TextRange(start, caretOffset - start));
			}
		);

		var decision = CompletionSessionDirective.Open([new CompletionItem("hel-lo")], new TextRange(4, 3));

		bool retargeted = kernel.TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("say hel"),
			snapshot: new StringTextSnapshot("say hel-lo"),
			caretOffset: 10,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(4, 6), result.ReplacementRange);
	}

	[TestMethod]
	public void TryRetarget_LocatorWordThatDiffersFromTheDefault_DecidesTheRangeOfTheDecision()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		// The default locator finds "re" at 7..9 here, so only the configured locator, whose word stops one character short, gives the range 7..8.
		var kernel = new CompletionSessionKernel(wordLocator: static (_, _) => new CompletionWordSpan("r", new TextRange(7, 1)));

		bool retargeted = kernel.TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 9,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(new TextRange(7, 1), result.ReplacementRange);
		Assert.AreSequenceEqual(["rep"], [.. result.Items!.Select(item => item.Label)]);
	}

	[TestMethod]
	public void TryRetarget_LocatorWordThatStartsElsewhere_DiscardsTheDecision()
	{
		var decision = CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0));

		// The default locator finds "re" at 7..9 here and would retarget the decision, so the configured locator decides that it is another word.
		var kernel = new CompletionSessionKernel(wordLocator: static (_, _) => new CompletionWordSpan("ring.re", new TextRange(2, 7)));

		bool retargeted = kernel.TryRetarget(
			directive: decision,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string.re"),
			caretOffset: 9,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsFalse(retargeted);
		Assert.AreEqual(default, result);
	}

	[TestMethod]
	public void TryRetarget_DecisionWithoutAReplacementRange_ReturnsItUnchanged()
	{
		bool retargeted = new CompletionSessionKernel().TryRetarget(
			directive: CompletionSessionDirective.NoMatches,
			requestSnapshot: new StringTextSnapshot("string."),
			snapshot: new StringTextSnapshot("string. "),
			caretOffset: 8,
			retargeted: out CompletionSessionDirective result
		);

		Assert.IsTrue(retargeted);
		Assert.AreEqual(CompletionSessionDirective.NoMatches, result);
	}

	[TestMethod]
	public void TryRetarget_CaretBeyondTheSnapshot_Throws()
	{
		var kernel = new CompletionSessionKernel();
		var snapshot = new StringTextSnapshot("string.");

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			kernel.TryRetarget(directive: CompletionSessionDirective.None, requestSnapshot: snapshot, snapshot, caretOffset: 8, retargeted: out _)
		);
	}

	[TestMethod]
	public void TryRetarget_LocatorRangeOutsideTheSnapshot_Throws()
	{
		var kernel = new CompletionSessionKernel(wordLocator: (_, _) => new CompletionWordSpan("x", new TextRange(5, 4)));
		var snapshot = new StringTextSnapshot("string.");

		Assert.ThrowsExactly<InvalidOperationException>(() =>
			kernel.TryRetarget(
				directive: CompletionSessionDirective.Open(s_retargetItems, new TextRange(7, 0)),
				requestSnapshot: snapshot,
				snapshot,
				caretOffset: 7,
				retargeted: out _
			)
		);
	}
}
