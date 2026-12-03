using static Nickelony.CodeKit.Editor.Tests.LineEditPlannerTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies the commands that swap the two characters or the two words around the caret.</summary>
[TestClass]
public sealed class LineEditPlannerTranspositionTests
{
	[TestMethod]
	public void SwapCharacters_SwapsTheCharactersAroundTheCaretAndPutsTheCaretAfterThem() =>
		Assert.AreEqual("acb|d", Run("ab|cd", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheEndOfALine_SwapsTheLastTwoCharacters() => Assert.AreEqual("acb|\nd", Run("abc|\nd", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheEndOfALineWithCrlf_LeavesTheTerminatorAlone() =>
		Assert.AreEqual("ba|\r\ncd", Run("ab|\r\ncd", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheStartOfALine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a\n|bc", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheEndOfALineOfOneCharacter_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("a|\nbc", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_OfTwoEqualCharacters_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a|a", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_WithASurrogatePair_MovesThePairWhole() => Assert.AreEqual("😀a|b", Run("a|😀b", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_WithASurrogatePairBeforeTheCaret_MovesThePairWhole() =>
		Assert.AreEqual("a😀|b", Run("😀|ab", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_BetweenTheHalvesOfASurrogatePair_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("\uD83D|\uDE00", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapCharacters_OfASelection_ActsFromTheCaretAndCollapsesTheSelection() =>
		Assert.AreEqual("acb|", Run("[ab]c", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void SwapWords_WithTheCaretAfterAWord_SwapsItWithTheNextWord() =>
		Assert.AreEqual("bar foo| baz", Run("foo| bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_WithTheCaretInAWord_SwapsThatWordWithTheNextWord() =>
		Assert.AreEqual("bar foo| baz", Run("fo|o bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_WithTheCaretBeforeAWord_SwapsTheWordBeforeItWithThatWord() =>
		Assert.AreEqual("bar foo| baz", Run("foo |bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_WithTheCaretBeforeTheFirstWord_SwapsTheFirstTwoWords() =>
		Assert.AreEqual("bar foo| baz", Run("|foo bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_WithTheCaretInTheLastWord_SwapsTheLastTwoWords() =>
		Assert.AreEqual("foo baz bar|", Run("foo bar ba|z", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_KeepsTheTextBetweenTheWords() => Assert.AreEqual("b, a|", Run("a|, b", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_TakesDigitsAndUnderscoresAsPartOfAWord() => Assert.AreEqual("b2 foo_1|", Run("foo_1| b2", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_OfWordsOfDifferentLengths_PutsTheCaretAfterThePair() => Assert.AreEqual("bcd a|", Run("a| bcd", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_WithOneWordOnTheLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("foo|\nbar", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_WithNoWord_ChangesNothing() => Assert.AreEqual(Unchanged, Run("+ |-", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_OfTwoEqualWords_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a| a", LineEditKind.TransposeWords));

	[TestMethod]
	public void SwapWords_StaysOnTheCaretLine() => Assert.AreEqual("a\r\nd c|\r\ne", Run("a\r\nc| d\r\ne", LineEditKind.TransposeWords));
}
