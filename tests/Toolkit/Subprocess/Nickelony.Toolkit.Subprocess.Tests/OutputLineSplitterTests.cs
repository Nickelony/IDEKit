namespace Nickelony.Toolkit.Subprocess.Tests;

/// <summary>
/// Verifies how <see cref="OutputLineSplitter"/> cuts redirected text into the lines that a host callback receives.
/// </summary>
[TestClass]
public sealed class OutputLineSplitterTests
{
	[TestMethod]
	public void Append_CompleteLines_DeliversEachWithoutItsTerminator()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append("first\nsecond\n");
		splitter.Complete();

		Assert.AreSequenceEqual(["first", "second"], lines);
	}

	[TestMethod]
	public void Append_CarriageReturnLineFeed_DropsTheCarriageReturn()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append("first\r\nsecond\r\n");

		Assert.AreSequenceEqual(["first", "second"], lines);
	}

	[TestMethod]
	public void Append_EmptyLines_AreDelivered()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append("\n\nlast\n");

		Assert.AreSequenceEqual(["", "", "last"], lines);
	}

	[TestMethod]
	public void Append_ALineSplitAcrossReads_IsDeliveredOnceItEnds()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append("par");
		splitter.Append("tial");

		Assert.IsEmpty(lines);

		splitter.Append(" line\r");
		splitter.Append("\nnext");

		Assert.AreSequenceEqual(["partial line"], lines);
	}

	[TestMethod]
	public void Complete_TextAfterTheLastTerminator_IsDeliveredOnce()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append("done\ntail");

		splitter.Complete();
		splitter.Complete();

		Assert.AreSequenceEqual(["done", "tail"], lines);
	}

	[TestMethod]
	public void Complete_NothingAfterTheLastTerminator_DeliversNothingMore()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append("done\n");
		splitter.Complete();

		Assert.ContainsSingle(lines);
	}

	[TestMethod]
	public void Append_ALineBeyondTheMaximum_IsDeliveredInPieces()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append(new string('x', OutputLineSplitter.MaxLineCharacters + 10));
		splitter.Append("\n");

		Assert.HasCount(2, lines);
		Assert.AreEqual(OutputLineSplitter.MaxLineCharacters, lines[0].Length);
		Assert.AreEqual(10, lines[1].Length);
	}

	[TestMethod]
	public void Append_ALineOfExactlyTheMaximum_IsDeliveredWhole()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append(new string('x', OutputLineSplitter.MaxLineCharacters));
		splitter.Append("\n");

		Assert.AreEqual(OutputLineSplitter.MaxLineCharacters, Assert.ContainsSingle(lines).Length);
	}

	[TestMethod]
	public void Append_ALineOfExactlyTheMaximumThenCarriageReturnLineFeed_IsDeliveredOnceWithoutAnEmptyLine()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append(new string('x', OutputLineSplitter.MaxLineCharacters) + "\r\nnext\r\n");

		Assert.AreSequenceEqual([new string('x', OutputLineSplitter.MaxLineCharacters), "next"], lines);
	}

	[TestMethod]
	public void Append_ACarriageReturnThatBeginsAReadAfterAFullLine_IsDroppedWithItsLineFeed()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append(new string('x', OutputLineSplitter.MaxLineCharacters));
		splitter.Append("\r");
		splitter.Append("\nnext\n");

		Assert.AreSequenceEqual([new string('x', OutputLineSplitter.MaxLineCharacters), "next"], lines);
	}

	[TestMethod]
	public void Append_ACarriageReturnAfterAFullLineThatNoLineFeedFollows_BelongsToTheNextLine()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append(new string('x', OutputLineSplitter.MaxLineCharacters) + "\rtail\n");

		Assert.AreSequenceEqual([new string('x', OutputLineSplitter.MaxLineCharacters), "\rtail"], lines);
	}

	[TestMethod]
	public void Complete_ACarriageReturnAfterAFullLine_DeliversNoEmptyLine()
	{
		var lines = new List<string>();
		var splitter = new OutputLineSplitter(lines.Add);

		splitter.Append(new string('x', OutputLineSplitter.MaxLineCharacters) + "\r");
		splitter.Complete();

		Assert.AreEqual(OutputLineSplitter.MaxLineCharacters, Assert.ContainsSingle(lines).Length);
	}

	[TestMethod]
	public void Append_AfterTheCallbackThrew_DeliversNothingMoreAndDoesNotThrow()
	{
		int calls = 0;

		var splitter = new OutputLineSplitter(_ =>
		{
			calls++;
			throw new InvalidOperationException("The host failed.");
		});

		splitter.Append("first\nsecond\n");
		splitter.Append("third\n");

		splitter.Complete();

		Assert.AreEqual(1, calls);
	}
}
