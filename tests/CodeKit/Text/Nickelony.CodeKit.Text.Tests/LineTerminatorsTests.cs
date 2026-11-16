namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class LineTerminatorsTests
{
	[TestMethod]
	[DataRow('\r', DisplayName = "CarriageReturn")]
	[DataRow('\n', DisplayName = "LineFeed")]
	public void IsTerminator_CarriageReturnAndLineFeed_ReturnsTrue(char character) => Assert.IsTrue(LineTerminators.IsTerminator(character));

	[TestMethod]
	[DataRow('a', DisplayName = "Letter")]
	[DataRow(' ', DisplayName = "Space")]
	[DataRow('\t', DisplayName = "Tab")]
	[DataRow('\v', DisplayName = "VerticalTab")]
	[DataRow('\f', DisplayName = "FormFeed")]
	[DataRow('\u0085', DisplayName = "NextLine")]
	[DataRow('\u2028', DisplayName = "LineSeparator")]
	[DataRow('\u2029', DisplayName = "ParagraphSeparator")]
	public void IsTerminator_AnyOtherCharacter_ReturnsFalse(char character) => Assert.IsFalse(LineTerminators.IsTerminator(character));

	[TestMethod]
	[DataRow(0x000D, DisplayName = "CarriageReturn")]
	[DataRow(0x000A, DisplayName = "LineFeed")]
	[DataRow(0x0085, DisplayName = "NextLine")]
	[DataRow(0x2028, DisplayName = "LineSeparator")]
	[DataRow(0x2029, DisplayName = "ParagraphSeparator")]
	public void IsTerminator_UnicodeMode_AcceptsTheStandardTerminatorsAndTheUnicodeSeparators(int code) =>
		Assert.IsTrue(LineTerminators.IsTerminator((char)code, LineTerminatorMode.Unicode));

	[TestMethod]
	[DataRow(0x0085, DisplayName = "NextLine")]
	[DataRow(0x2028, DisplayName = "LineSeparator")]
	[DataRow(0x2029, DisplayName = "ParagraphSeparator")]
	public void IsTerminator_StandardMode_RejectsTheUnicodeSeparators(int code) =>
		Assert.IsFalse(LineTerminators.IsTerminator((char)code, LineTerminatorMode.Standard));

	[TestMethod]
	public void GetTerminatorLength_UnicodeMode_CountsASeparatorAsOneTerminatorAndStandardModeCountsNone()
	{
		var snapshot = new StringTextSnapshot("a" + (char)0x2028 + "b\r\n");

		Assert.AreEqual(1, LineTerminators.GetTerminatorLength(snapshot, 1, LineTerminatorMode.Unicode));
		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(snapshot, 1));

		Assert.AreEqual(
			2,
			LineTerminators.GetTerminatorLength(snapshot, 3, LineTerminatorMode.Unicode),
			"CRLF is one terminator of two units in either mode"
		);
	}

	[TestMethod]
	public void IsCrLfPair_CarriageReturnThenLineFeed_ReturnsTrue() => Assert.IsTrue(LineTerminators.IsCrLfPair('\r', '\n'));

	[TestMethod]
	[DataRow('\n', '\r', DisplayName = "LineFeedThenCarriageReturn")]
	[DataRow('\r', '\r', DisplayName = "TwoCarriageReturns")]
	[DataRow('\n', '\n', DisplayName = "TwoLineFeeds")]
	[DataRow('a', '\n', DisplayName = "LetterThenLineFeed")]
	[DataRow('\r', 'a', DisplayName = "CarriageReturnThenLetter")]
	public void IsCrLfPair_AnyOtherPair_ReturnsFalse(char before, char after) => Assert.IsFalse(LineTerminators.IsCrLfPair(before, after));

	[TestMethod]
	public void GetTerminatorLength_AtEachOffset_ReportsTheTerminatorThatStartsThere()
	{
		var snapshot = new StringTextSnapshot("a\r\nb\nc\rd");

		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(snapshot, 0), "letter");
		Assert.AreEqual(2, LineTerminators.GetTerminatorLength(snapshot, 1), "CRLF counts as one terminator of two units");
		Assert.AreEqual(1, LineTerminators.GetTerminatorLength(snapshot, 2), "the LF of a CRLF, when the scan starts inside the pair");
		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(snapshot, 3), "letter");
		Assert.AreEqual(1, LineTerminators.GetTerminatorLength(snapshot, 4), "lone LF");
		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(snapshot, 5), "letter");
		Assert.AreEqual(1, LineTerminators.GetTerminatorLength(snapshot, 6), "lone CR before a letter");
		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(snapshot, 7), "letter");
	}

	[TestMethod]
	public void GetTerminatorLength_CarriageReturnAsTheLastCharacter_IsOneUnit() =>
		Assert.AreEqual(1, LineTerminators.GetTerminatorLength(new StringTextSnapshot("a\r"), 1));

	[TestMethod]
	[DataRow(-1, DisplayName = "Negative")]
	[DataRow(3, DisplayName = "TextLength")]
	[DataRow(4, DisplayName = "PastTheEnd")]
	[DataRow(int.MaxValue, DisplayName = "IntMaxValue")]
	[DataRow(int.MinValue, DisplayName = "IntMinValue")]
	public void GetTerminatorLength_OffsetOutsideTheText_ReturnsZero(int offset) =>
		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(new StringTextSnapshot("a\r\n"), offset));

	[TestMethod]
	public void GetTerminatorLength_EmptySnapshot_ReturnsZero() =>
		Assert.AreEqual(0, LineTerminators.GetTerminatorLength(new StringTextSnapshot(string.Empty), 0));

	[TestMethod]
	public void GetTerminatorLength_NullSnapshot_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LineTerminators.GetTerminatorLength((ITextSnapshot)null!, 0));

	[TestMethod]
	[DataRow("", DisplayName = "Empty")]
	[DataRow("one", DisplayName = "NoTerminator")]
	[DataRow("one\r\ntwo\nthree\rfour", DisplayName = "EveryStyle")]
	[DataRow("\r\r\n\n\r", DisplayName = "TerminatorsOnly")]
	public void GetTerminatorLength_SnapshotAndSpanOverloads_AgreeAtEveryOffset(string text)
	{
		var snapshot = new StringTextSnapshot(text);

		for (int offset = -1; offset <= text.Length + 1; offset++)
		{
			Assert.AreEqual(
				LineTerminators.GetTerminatorLength(text.AsSpan(), offset),
				LineTerminators.GetTerminatorLength(snapshot, offset),
				$"offset {offset}"
			);
		}
	}
}
