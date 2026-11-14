namespace Nickelony.CodeKit.Text.Tests;

[TestClass]
public sealed class TextLineEnumeratorTests
{
	[TestMethod]
	public void MoveNext_EveryTerminatorStyle_YieldsEachLineWithItsContentTerminatorAndOffset()
	{
		List<(int Start, string Content, string Terminator)> lines = Enumerate("one\r\ntwo\nthree\rfour");

		Assert.AreEqual(4, lines.Count);
		Assert.AreEqual((0, "one", "\r\n"), lines[0]);
		Assert.AreEqual((5, "two", "\n"), lines[1]);
		Assert.AreEqual((9, "three", "\r"), lines[2]);
		Assert.AreEqual((15, "four", string.Empty), lines[3]);
	}

	[TestMethod]
	public void MoveNext_EmptyText_YieldsOneEmptyLineAtOffsetZero()
	{
		(int start, string content, string terminator) = Enumerate(string.Empty).Single();

		Assert.AreEqual(0, start);
		Assert.AreEqual(string.Empty, content);
		Assert.AreEqual(string.Empty, terminator);
	}

	[TestMethod]
	public void MoveNext_TextEndingWithATerminator_YieldsAFinalEmptyLineAfterIt()
	{
		List<(int Start, string Content, string Terminator)> lines = Enumerate("one\n");

		Assert.AreEqual(2, lines.Count);
		Assert.AreEqual((0, "one", "\n"), lines[0]);
		Assert.AreEqual((4, string.Empty, string.Empty), lines[1]);
	}

	[TestMethod]
	public void MoveNext_CarriageReturnBeforeCrLf_IsTwoTerminators()
	{
		List<(int Start, string Content, string Terminator)> lines = Enumerate("\r\r\n");

		Assert.AreEqual(3, lines.Count);
		Assert.AreEqual((0, string.Empty, "\r"), lines[0]);
		Assert.AreEqual((1, string.Empty, "\r\n"), lines[1]);
		Assert.AreEqual((3, string.Empty, string.Empty), lines[2]);
	}

	[TestMethod]
	public void MoveNext_AfterTheFinalLine_KeepsReturningFalse()
	{
		var enumerator = new TextLineEnumerator("one\ntwo");

		Assert.IsTrue(enumerator.MoveNext());
		Assert.IsTrue(enumerator.MoveNext());
		Assert.IsFalse(enumerator.MoveNext());
		Assert.IsFalse(enumerator.MoveNext());
	}

	[TestMethod]
	public void MoveNext_AfterTheFinalLine_KeepsTheFinalLineReadable()
	{
		var enumerator = new TextLineEnumerator("one\ntwo");

		int lineCount = 0;

		while (enumerator.MoveNext())
			lineCount++;

		Assert.AreEqual(2, lineCount);
		Assert.AreEqual(4, enumerator.StartOffset);
		Assert.AreEqual("two", enumerator.Content.ToString());
		Assert.IsTrue(enumerator.Terminator.IsEmpty);
	}

	[TestMethod]
	public void Members_BeforeTheFirstMoveNext_AreEmptyAtOffsetZero()
	{
		var enumerator = new TextLineEnumerator("one\ntwo");

		Assert.AreEqual(0, enumerator.StartOffset);
		Assert.IsTrue(enumerator.Content.IsEmpty);
		Assert.IsTrue(enumerator.Terminator.IsEmpty);
	}

	[TestMethod]
	[DataRow("", DisplayName = "Empty")]
	[DataRow("one", DisplayName = "OneLine")]
	[DataRow("one\r\ntwo\nthree\rfour", DisplayName = "EveryStyle")]
	[DataRow("\n\n", DisplayName = "EmptyLines")]
	[DataRow("tail\r\n", DisplayName = "TrailingCrLf")]
	public void MoveNext_EveryText_LinesRebuildTheTextAndMatchTheSplitter(string text)
	{
		List<(int Start, string Content, string Terminator)> lines = Enumerate(text);

		Assert.AreEqual(text, string.Concat(lines.Select(line => line.Content + line.Terminator)));

		Assert.IsTrue(
			lines
				.Zip(lines.Skip(1), (previous, next) => previous.Start + previous.Content.Length + previous.Terminator.Length == next.Start)
				.All(adjacent => adjacent)
		);

		Assert.AreSequenceEqual(TextLineSplitter.Split(text), [.. lines.Select(line => line.Content)]);
	}

	private static List<(int Start, string Content, string Terminator)> Enumerate(string text)
	{
		List<(int Start, string Content, string Terminator)> lines = [];
		var enumerator = new TextLineEnumerator(text);

		while (enumerator.MoveNext())
			lines.Add((enumerator.StartOffset, enumerator.Content.ToString(), enumerator.Terminator.ToString()));

		return lines;
	}
}
