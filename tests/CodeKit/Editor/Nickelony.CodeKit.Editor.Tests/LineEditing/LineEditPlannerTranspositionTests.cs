using static Nickelony.CodeKit.Editor.Tests.LineEditPlannerTestHelpers;

namespace Nickelony.CodeKit.Editor.Tests;

/// <summary>Verifies the commands that swap the two characters or the two words around the caret.</summary>
[TestClass]
public sealed class LineEditPlannerTranspositionTests
{
	[TestMethod]
	public void TransposeCharacters_SwapsTheCharactersAroundTheCaretAndPutsTheCaretAfterThem() =>
		Assert.AreEqual("acb|d", Run("ab|cd", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_AtTheEndOfALine_SwapsTheLastTwoCharacters() => Assert.AreEqual("acb|\nd", Run("abc|\nd", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_AtTheEndOfALineWithCrlf_LeavesTheTerminatorAlone() =>
		Assert.AreEqual("ba|\r\ncd", Run("ab|\r\ncd", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_AtTheStartOfALine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a\n|bc", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_AtTheEndOfALineOfOneCharacter_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("a|\nbc", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_InAnEmptyText_ChangesNothing() => Assert.AreEqual(Unchanged, Run("|", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_OfTwoEqualCharacters_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a|a", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_WithASurrogatePair_MovesThePairWhole() => Assert.AreEqual("😀a|b", Run("a|😀b", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_WithASurrogatePairBeforeTheCaret_MovesThePairWhole() =>
		Assert.AreEqual("a😀|b", Run("😀|ab", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_BetweenTheHalvesOfASurrogatePair_ChangesNothing() =>
		Assert.AreEqual(Unchanged, Run("\uD83D|\uDE00", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeCharacters_OfASelection_ActsFromTheCaretAndCollapsesTheSelection() =>
		Assert.AreEqual("acb|", Run("[ab]c", LineEditKind.TransposeCharacters));

	[TestMethod]
	public void TransposeWords_WithTheCaretAfterAWord_SwapsItWithTheNextWord() =>
		Assert.AreEqual("bar foo| baz", Run("foo| bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_WithTheCaretInAWord_SwapsThatWordWithTheNextWord() =>
		Assert.AreEqual("bar foo| baz", Run("fo|o bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_WithTheCaretBeforeAWord_SwapsTheWordBeforeItWithThatWord() =>
		Assert.AreEqual("bar foo| baz", Run("foo |bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_WithTheCaretBeforeTheFirstWord_SwapsTheFirstTwoWords() =>
		Assert.AreEqual("bar foo| baz", Run("|foo bar baz", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_WithTheCaretInTheLastWord_SwapsTheLastTwoWords() =>
		Assert.AreEqual("foo baz bar|", Run("foo bar ba|z", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_KeepsTheTextBetweenTheWords() => Assert.AreEqual("b, a|", Run("a|, b", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_TakesDigitsAndUnderscoresAsPartOfAWord() => Assert.AreEqual("b2 foo_1|", Run("foo_1| b2", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_OfWordsOfDifferentLengths_PutsTheCaretAfterThePair() => Assert.AreEqual("bcd a|", Run("a| bcd", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_WithOneWordOnTheLine_ChangesNothing() => Assert.AreEqual(Unchanged, Run("foo|\nbar", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_WithNoWord_ChangesNothing() => Assert.AreEqual(Unchanged, Run("+ |-", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_OfTwoEqualWords_ChangesNothing() => Assert.AreEqual(Unchanged, Run("a| a", LineEditKind.TransposeWords));

	[TestMethod]
	public void TransposeWords_StaysOnTheCaretLine() => Assert.AreEqual("a\r\nd c|\r\ne", Run("a\r\nc| d\r\ne", LineEditKind.TransposeWords));
}
