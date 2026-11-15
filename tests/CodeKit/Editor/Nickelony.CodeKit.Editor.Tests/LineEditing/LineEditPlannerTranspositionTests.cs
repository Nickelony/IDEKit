using static Nickelony.CodeKit.Editor.Tests.LineEditPlannerTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies the commands that swap the two characters or the two words around the caret.</summary>
[TestClass]
public sealed class LineEditPlannerTranspositionTests
{
	[TestMethod]
	public void SwapCharacters_SwapsTheCharactersAroundTheCaretAndPutsTheCaretAfterThem() =>
		Assert.AreEqual("acb|d", Run("ab|cd", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheEndOfALine_SwapsTheLastTwoCharacters() => Assert.AreEqual("acb|\nd", Run("abc|\nd", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheEndOfALineWithCrlf_LeavesTheTerminatorAlone() =>
		Assert.AreEqual("ba|\r\ncd", Run("ab|\r\ncd", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheStartOfALine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a\n|bc", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_AtTheEndOfALineOfOneCharacter_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("a|\nbc", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_OfTwoEqualCharacters_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a|a", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_WithASurrogatePair_MovesThePairWhole() =>
		Assert.AreEqual("😀a|b", Run("a|😀b", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_WithASurrogatePairBeforeTheCaret_MovesThePairWhole() =>
		Assert.AreEqual("a😀|b", Run("😀|ab", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_BetweenTheHalvesOfASurrogatePair_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("\uD83D|\uDE00", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapCharacters_OfASelection_ActsFromTheCaretAndCollapsesTheSelection() =>
		Assert.AreEqual("acb|", Run("[ab]c", LineEditKind.SwapCharacters));

	[TestMethod]
	public void SwapWords_WithTheCaretAfterAWord_SwapsItWithTheNextWord() =>
		Assert.AreEqual("bar foo| baz", Run("foo| bar baz", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_WithTheCaretInAWord_SwapsThatWordWithTheNextWord() =>
		Assert.AreEqual("bar foo| baz", Run("fo|o bar baz", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_WithTheCaretBeforeAWord_SwapsTheWordBeforeItWithThatWord() =>
		Assert.AreEqual("bar foo| baz", Run("foo |bar baz", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_WithTheCaretBeforeTheFirstWord_SwapsTheFirstTwoWords() =>
		Assert.AreEqual("bar foo| baz", Run("|foo bar baz", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_WithTheCaretInTheLastWord_SwapsTheLastTwoWords() =>
		Assert.AreEqual("foo baz bar|", Run("foo bar ba|z", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_KeepsTheTextBetweenTheWords() => Assert.AreEqual("b, a|", Run("a|, b", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_TakesDigitsAndUnderscoresAsPartOfAWord() => Assert.AreEqual("b2 foo_1|", Run("foo_1| b2", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_OfWordsOfDifferentLengths_PutsTheCaretAfterThePair() => Assert.AreEqual("bcd a|", Run("a| bcd", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_WithOneWordOnTheLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("foo|\nbar", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_WithNoWord_ChangesNothing() => Assert.AreEqual(Unchanged, Run("+ |-", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_OfTwoEqualWords_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a| a", LineEditKind.SwapWords));

	[TestMethod]
	public void SwapWords_StaysOnTheCaretLine() => Assert.AreEqual("a\r\nd c|\r\ne", Run("a\r\nc| d\r\ne", LineEditKind.SwapWords));
}
