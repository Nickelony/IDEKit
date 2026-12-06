namespace Nickelony.Toolkit.TextFiles.Tests;

[TestClass]
public sealed class LineTerminatorsTests
{
	[TestMethod]
	[DataRow('\r', DisplayName = "CarriageReturn")]
	[DataRow('\n', DisplayName = "LineFeed")]
	public void IsTerminator_CarriageReturnAndLineFeed_ReturnsTrue(char character) => Assert.IsTrue(LineTerminatorOperations.IsTerminator(character));

	[TestMethod]
	[DataRow('a', DisplayName = "Letter")]
	[DataRow(' ', DisplayName = "Space")]
	[DataRow('\t', DisplayName = "Tab")]
	[DataRow('\v', DisplayName = "VerticalTab")]
	[DataRow('\f', DisplayName = "FormFeed")]
	[DataRow('\u0085', DisplayName = "NextLine")]
	[DataRow('\u2028', DisplayName = "LineSeparator")]
	[DataRow('\u2029', DisplayName = "ParagraphSeparator")]
	public void IsTerminator_AnyOtherCharacter_ReturnsFalse(char character) => Assert.IsFalse(LineTerminatorOperations.IsTerminator(character));

	[TestMethod]
	[DataRow(0x000D, DisplayName = "CarriageReturn")]
	[DataRow(0x000A, DisplayName = "LineFeed")]
	[DataRow(0x0085, DisplayName = "NextLine")]
	[DataRow(0x2028, DisplayName = "LineSeparator")]
	[DataRow(0x2029, DisplayName = "ParagraphSeparator")]
	public void IsTerminator_UnicodeMode_AcceptsTheStandardTerminatorsAndTheUnicodeSeparators(int code) =>
		Assert.IsTrue(LineTerminatorOperations.IsTerminator((char)code, LineTerminatorMode.Unicode));

	[TestMethod]
	[DataRow(0x0085, DisplayName = "NextLine")]
	[DataRow(0x2028, DisplayName = "LineSeparator")]
	[DataRow(0x2029, DisplayName = "ParagraphSeparator")]
	public void IsTerminator_StandardMode_RejectsTheUnicodeSeparators(int code) =>
		Assert.IsFalse(LineTerminatorOperations.IsTerminator((char)code, LineTerminatorMode.Standard));

	[TestMethod]
	public void IsCrLfPair_CarriageReturnThenLineFeed_ReturnsTrue() => Assert.IsTrue(LineTerminatorOperations.IsCrLfPair('\r', '\n'));

	[TestMethod]
	[DataRow('\n', '\r', DisplayName = "LineFeedThenCarriageReturn")]
	[DataRow('\r', '\r', DisplayName = "TwoCarriageReturns")]
	[DataRow('\n', '\n', DisplayName = "TwoLineFeeds")]
	[DataRow('a', '\n', DisplayName = "LetterThenLineFeed")]
	[DataRow('\r', 'a', DisplayName = "CarriageReturnThenLetter")]
	public void IsCrLfPair_AnyOtherPair_ReturnsFalse(char before, char after) => Assert.IsFalse(LineTerminatorOperations.IsCrLfPair(before, after));

	[TestMethod]
	public void GetTerminatorLength_OfASpan_ReportsTheTerminatorThatStartsAtEachIndex()
	{
		const string Text = "a\r\nb\nc\rd";

		Assert.AreEqual(0, LineTerminatorOperations.GetTerminatorLength(Text, 0), "letter");
		Assert.AreEqual(2, LineTerminatorOperations.GetTerminatorLength(Text, 1), "CRLF counts as one terminator of two units");
		Assert.AreEqual(1, LineTerminatorOperations.GetTerminatorLength(Text, 2), "the LF of a CRLF, when the scan starts inside the pair");
		Assert.AreEqual(1, LineTerminatorOperations.GetTerminatorLength(Text, 4), "lone LF");
		Assert.AreEqual(1, LineTerminatorOperations.GetTerminatorLength(Text, 6), "lone CR before a letter");
		Assert.AreEqual(0, LineTerminatorOperations.GetTerminatorLength("a\u2028", 1), "a Unicode separator in the standard mode");
		Assert.AreEqual(1, LineTerminatorOperations.GetTerminatorLength("a\u2028", 1, LineTerminatorMode.Unicode));
	}

	[TestMethod]
	[DataRow(-1, DisplayName = "Negative")]
	[DataRow(3, DisplayName = "TextLength")]
	[DataRow(int.MaxValue, DisplayName = "IntMaxValue")]
	public void GetTerminatorLength_OfASpan_IndexOutsideTheText_ReturnsZero(int index) =>
		Assert.AreEqual(0, LineTerminatorOperations.GetTerminatorLength("a\r\n", index));

	[TestMethod]
	[DataRow("", -1, LineTerminatorMode.Standard, DisplayName = "EmptyStandard")]
	[DataRow("one two", -1, LineTerminatorMode.Standard, DisplayName = "NoTerminatorStandard")]
	[DataRow("one\ntwo", 3, LineTerminatorMode.Standard, DisplayName = "LineFeed")]
	[DataRow("one\rtwo", 3, LineTerminatorMode.Standard, DisplayName = "CarriageReturn")]
	[DataRow("one\u2028two", -1, LineTerminatorMode.Standard, DisplayName = "SeparatorStandard")]
	[DataRow("one\u2028two", 3, LineTerminatorMode.Unicode, DisplayName = "SeparatorUnicode")]
	[DataRow("one\u0085two", 3, LineTerminatorMode.Unicode, DisplayName = "NextLineUnicode")]
	public void IndexOfTerminator_ReturnsTheFirstTerminatorOfTheModeOrMinusOne(string text, int expected, LineTerminatorMode mode) =>
		Assert.AreEqual(expected, LineTerminatorOperations.IndexOfTerminator(text, mode));

	[TestMethod]
	public void IndexOfTerminator_WithoutAMode_UsesTheStandardTerminators()
	{
		Assert.AreEqual(-1, LineTerminatorOperations.IndexOfTerminator("a\u2029b"));
		Assert.AreEqual(1, LineTerminatorOperations.IndexOfTerminator("a\nb"));
	}

	[TestMethod]
	[DataRow("", false, DisplayName = "Empty")]
	[DataRow("one two", false, DisplayName = "NoTerminator")]
	[DataRow("one\ntwo", true, DisplayName = "LineFeed")]
	[DataRow("one\rtwo", true, DisplayName = "CarriageReturn")]
	[DataRow("one\u2028two", false, DisplayName = "UnicodeSeparator")]
	public void ContainsTerminator_IsTrueOnlyForCarriageReturnAndLineFeed(string text, bool expected) =>
		Assert.AreEqual(expected, LineTerminatorOperations.ContainsTerminator(text));

	[TestMethod]
	[DataRow(LineTerminator.Lf, "\n", DisplayName = "Lf")]
	[DataRow(LineTerminator.CrLf, "\r\n", DisplayName = "CrLf")]
	[DataRow(LineTerminator.Cr, "\r", DisplayName = "Cr")]
	public void GetText_OfATerminator_IsItsText(LineTerminator terminator, string expected) =>
		Assert.AreEqual(expected, LineTerminatorOperations.GetText(terminator));

	[TestMethod]
	public void GetText_OfAnUndefinedTerminator_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => LineTerminatorOperations.GetText((LineTerminator)42));

	[TestMethod]
	public void PlatformStyle_IsTheStyleOfTheEnvironmentNewLine() =>
		Assert.AreEqual(Environment.NewLine == "\r\n" ? LineTerminatorStyle.CrLf : LineTerminatorStyle.Lf, LineTerminatorOperations.PlatformStyle);
}
