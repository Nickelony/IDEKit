using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class LineTerminatorProbeTests
{
	[TestMethod]
	public void GetTerminatorLength_UnicodeMode_CountsASeparatorAsOneTerminatorAndStandardModeCountsNone()
	{
		var snapshot = new StringTextSnapshot("a" + (char)0x2028 + "b\r\n");

		Assert.AreEqual(1, LineTerminatorProbe.GetTerminatorLength(snapshot, 1, LineTerminatorMode.Unicode));
		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(snapshot, 1));

		Assert.AreEqual(
			2,
			LineTerminatorProbe.GetTerminatorLength(snapshot, 3, LineTerminatorMode.Unicode),
			"CRLF is one terminator of two units in either mode"
		);
	}

	[TestMethod]
	public void GetTerminatorLength_AtEachOffset_ReportsTheTerminatorThatStartsThere()
	{
		var snapshot = new StringTextSnapshot("a\r\nb\nc\rd");

		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(snapshot, 0), "letter");
		Assert.AreEqual(2, LineTerminatorProbe.GetTerminatorLength(snapshot, 1), "CRLF counts as one terminator of two units");
		Assert.AreEqual(1, LineTerminatorProbe.GetTerminatorLength(snapshot, 2), "the LF of a CRLF, when the scan starts inside the pair");
		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(snapshot, 3), "letter");
		Assert.AreEqual(1, LineTerminatorProbe.GetTerminatorLength(snapshot, 4), "lone LF");
		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(snapshot, 5), "letter");
		Assert.AreEqual(1, LineTerminatorProbe.GetTerminatorLength(snapshot, 6), "lone CR before a letter");
		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(snapshot, 7), "letter");
	}

	[TestMethod]
	public void GetTerminatorLength_CarriageReturnAsTheLastCharacter_IsOneUnit() =>
		Assert.AreEqual(1, LineTerminatorProbe.GetTerminatorLength(new StringTextSnapshot("a\r"), 1));

	[TestMethod]
	[DataRow(-1, DisplayName = "Negative")]
	[DataRow(3, DisplayName = "TextLength")]
	[DataRow(4, DisplayName = "PastTheEnd")]
	[DataRow(int.MaxValue, DisplayName = "IntMaxValue")]
	[DataRow(int.MinValue, DisplayName = "IntMinValue")]
	public void GetTerminatorLength_OffsetOutsideTheText_ReturnsZero(int offset) =>
		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(new StringTextSnapshot("a\r\n"), offset));

	[TestMethod]
	public void GetTerminatorLength_EmptySnapshot_ReturnsZero() =>
		Assert.AreEqual(0, LineTerminatorProbe.GetTerminatorLength(new StringTextSnapshot(string.Empty), 0));

	[TestMethod]
	public void GetTerminatorLength_NullSnapshot_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LineTerminatorProbe.GetTerminatorLength((ITextSnapshot)null!, 0));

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
				LineTerminatorOperations.GetTerminatorLength(text.AsSpan(), offset),
				LineTerminatorProbe.GetTerminatorLength(snapshot, offset),
				$"offset {offset}"
			);
		}
	}
}
