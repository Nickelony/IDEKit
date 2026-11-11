using Nickelony.CodeKit.Markdown.Transcripts;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Covers how a Markdown text that arrives in chunks splits into blocks: where a block closes, that the split does not depend on the chunking, and that
/// the cost of the splitter follows the characters appended and not the length of the text.
/// </summary>
[TestClass]
public sealed class StreamedMarkdownTests
{
	private const string Answer =
		"# Plan\n\nFirst we read the file.\nThen we change it.\n\n- one\n- two\n\n- three\n\n```csharp\nvar x = 1;\n\nvar y = 2;\n```\n\nLast paragraph.";

	private static StreamedMarkdown Stream(string text, int chunkSize)
	{
		var markdown = new StreamedMarkdown();

		for (int index = 0; index < text.Length; index += chunkSize)
			markdown.Append(text.Substring(index, Math.Min(chunkSize, text.Length - index)));

		return markdown;
	}

	[TestMethod]
	public void Append_NullChunk_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new StreamedMarkdown().Append(null!));

	[TestMethod]
	public void Append_AfterComplete_Throws()
	{
		var markdown = new StreamedMarkdown();

		markdown.Complete();

		Assert.ThrowsExactly<InvalidOperationException>(() => markdown.Append("late"));
	}

	[TestMethod]
	public void Complete_SplitsTheAnswerIntoTextAndCodeBlocks()
	{
		StreamedMarkdown markdown = Stream(Answer, chunkSize: Answer.Length);

		markdown.Complete();

		Assert.IsNull(markdown.OpenBlock);
		Assert.IsTrue(markdown.IsComplete);

		Assert.AreSequenceEqual(
			[
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "# Plan"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "First we read the file.\nThen we change it."),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "- one\n- two\n\n- three"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "var x = 1;\n\nvar y = 2;", "csharp"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "Last paragraph."),
			],

			[.. markdown.ClosedBlocks]
		);
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(7)]
	[DataRow(11)]
	[DataRow(40)]
	public void Append_AnyChunking_GivesTheSameBlocksAsTheWholeText(int chunkSize)
	{
		StreamedMarkdown whole = Stream(Answer, chunkSize: Answer.Length);
		StreamedMarkdown chunked = Stream(Answer, chunkSize);

		Assert.AreSequenceEqual([.. whole.ClosedBlocks], [.. chunked.ClosedBlocks]);
		Assert.AreEqual(whole.OpenBlock, chunked.OpenBlock);

		whole.Complete();
		chunked.Complete();

		Assert.AreSequenceEqual([.. whole.ClosedBlocks], [.. chunked.ClosedBlocks]);
	}

	[TestMethod]
	public void Append_AClosedBlock_NeverChangesAsMoreTextArrives()
	{
		var markdown = new StreamedMarkdown();
		List<StreamedMarkdownBlock> seen = [];

		foreach (char character in Answer)
		{
			markdown.Append(character.ToString());

			// Every block that closed so far is the same value it was when it closed.
			for (int index = 0; index < seen.Count; index++)
				Assert.AreEqual(seen[index], markdown.ClosedBlocks[index]);

			seen.AddRange(markdown.ClosedBlocks.Skip(seen.Count));
		}

		Assert.HasCount(4, seen);
	}

	[TestMethod]
	public void OpenBlock_ALineWithoutATerminator_ShowsTheTextSoFar()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("Hello wor");

		Assert.AreEqual(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "Hello wor"), markdown.OpenBlock);
		Assert.IsEmpty(markdown.ClosedBlocks);
	}

	[TestMethod]
	public void OpenBlock_AParagraphAfterABlankLine_StaysOpenUntilTheNextBlockStarts()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("First\n\n");

		Assert.IsEmpty(markdown.ClosedBlocks);

		markdown.Append("Second");

		Assert.HasCount(1, markdown.ClosedBlocks);
		Assert.AreEqual("First", markdown.ClosedBlocks[0].Text);
		Assert.AreEqual("Second", markdown.OpenBlock!.Text);
	}

	[TestMethod]
	public void OpenBlock_AFencedCodeBlock_GrowsAsCodeAndClosesAtItsFence()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("Intro\n```lua\nprint(1)\nprint(");

		Assert.HasCount(1, markdown.ClosedBlocks);
		Assert.AreEqual(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "print(1)\nprint(", "lua"), markdown.OpenBlock);

		markdown.Append("2)\n```\n");

		Assert.HasCount(2, markdown.ClosedBlocks);
		Assert.AreEqual(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "print(1)\nprint(2)", "lua"), markdown.ClosedBlocks[1]);
		Assert.IsNull(markdown.OpenBlock);
	}

	[TestMethod]
	public void Append_ALongerClosingFenceAndTildes_CloseTheBlock()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("~~~\nplain\n```\nstill code\n~~~~\nafter");

		Assert.HasCount(1, markdown.ClosedBlocks);
		Assert.AreEqual(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "plain\n```\nstill code"), markdown.ClosedBlocks[0]);
		Assert.AreEqual("after", markdown.OpenBlock!.Text);
	}

	[TestMethod]
	public void Append_ABlankLineInsideAnIndentedListItem_StaysInOneBlock()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("1. step\n\n   more of the step\n\n2. next\n\nafter");
		markdown.Complete();

		Assert.HasCount(2, markdown.ClosedBlocks);
		Assert.AreEqual("1. step\n\n   more of the step\n\n2. next", markdown.ClosedBlocks[0].Text);
		Assert.AreEqual("after", markdown.ClosedBlocks[1].Text);
	}

	[TestMethod]
	public void Complete_AnUnterminatedFence_ClosesTheCodeBlockAsItIs()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("```\nunfinished");
		markdown.Complete();

		Assert.AreSequenceEqual([new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "unfinished")], [.. markdown.ClosedBlocks]);
		Assert.IsNull(markdown.OpenBlock);
	}

	[TestMethod]
	public void Append_WindowsLineTerminators_SplitLikeLineFeeds()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("One\r\n\r\nTwo\r");
		markdown.Append("\n\r\n```\r\ncode\r\n```\r\n");

		Assert.AreSequenceEqual(
			[
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "One"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "Two"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "code"),
			],

			[.. markdown.ClosedBlocks]
		);
	}

	[TestMethod]
	public void Append_ABacktickFenceWithBackticksInItsInfoString_IsInlineCodeAndNoFence()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("```code``` in a sentence\n");

		Assert.IsEmpty(markdown.ClosedBlocks);
		Assert.AreEqual(StreamedMarkdownBlockKind.Text, markdown.OpenBlock!.Kind);
	}

	[TestMethod]
	public void Append_TwoThousandChunks_ScansEachCharacterOnceAndClosesEachParagraphOnce()
	{
		var markdown = new StreamedMarkdown();
		int appended = 0;

		for (int chunk = 0; chunk < 2_000; chunk++)
		{
			string text = chunk % 20 == 19 ? "end of paragraph.\n\n" : $"word{chunk} ";

			markdown.Append(text);
			appended += text.Length;
		}

		Assert.AreEqual(appended, markdown.ScannedCharacterCount);
		Assert.HasCount(99, markdown.ClosedBlocks);
		Assert.IsNotNull(markdown.OpenBlock);
	}
}
