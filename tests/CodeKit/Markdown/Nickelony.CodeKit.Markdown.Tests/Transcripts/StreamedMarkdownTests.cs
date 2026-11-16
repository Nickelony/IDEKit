using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Markdown.Transcripts;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Covers how a Markdown text that arrives in chunks splits into blocks: where a block closes,
/// that the split does not depend on the chunking, and that the cost of the splitter follows the characters appended
/// and not the length of the text.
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
	[DataRow("A fact[^1].\n\n[^1]: The source.\n", true, DisplayName = "FootnoteDefinition")]
	[DataRow("See [the docs][d].\n\n[d]: https://example.com", true, DisplayName = "LinkReferenceDefinitionWithoutALineEnd")]
	[DataRow("Text\n\n   [d]: https://example.com", true, DisplayName = "ThreeSpacesOfIndent")]
	[DataRow("Text\n\n    [d]: https://example.com", false, DisplayName = "FourSpacesOfIndentIsCode")]
	[DataRow("A [link](https://example.com) and [x]: no", false, DisplayName = "BracketInTheMiddleOfALine")]
	[DataRow("[]: empty label", false, DisplayName = "EmptyLabel")]
	[DataRow("[^]: empty footnote label", false, DisplayName = "EmptyFootnoteLabel")]
	[DataRow("[a] b", false, DisplayName = "NoColon")]
	[DataRow("```md\n[d]: https://example.com\n```", false, DisplayName = "InsideACodeFence")]
	public void HasDefinitions_ByTheLinesOutsideCode_SaysWhetherTheTextDefinesAReference(string text, bool expected)
	{
		var markdown = new StreamedMarkdown();

		markdown.Append(text);
		markdown.Complete();

		Assert.AreEqual(expected, markdown.HasDefinitions);
	}

	[TestMethod]
	public void HasDefinitions_InAnyChunking_IsTheSame()
	{
		const string text = "A fact[^1].\n\n[^1]: The source.\n";

		foreach (int chunkSize in new[] { 1, 2, 5, text.Length })
		{
			StreamedMarkdown markdown = Stream(text, chunkSize);
			Assert.IsTrue(markdown.HasDefinitions, $"chunk size {chunkSize}");
		}
	}

	[TestMethod]
	public void HasDefinitions_BeforeTheLineEnds_IsFalseAndTurnsTrueWhenItDoes()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("One.\n\n[^1]: The source.");

		Assert.IsFalse(markdown.HasDefinitions);

		markdown.Append("\n");

		Assert.IsTrue(markdown.HasDefinitions);
	}

	[TestMethod]
	public void ClosedBlocks_OfAFootnoteAnswer_CannotResolveTheReferenceAlone_ButTheWholeTextCan()
	{
		StreamedMarkdown markdown = Stream("A fact[^1].\n\n[^1]: The source.\n", 4);

		markdown.Complete();

		IReadOnlySet<string> schemes = new HashSet<string> { "https" };

		MarkdownDocumentModel firstBlock = Model.MarkdownDocumentModelBuilder.Build(markdown.ClosedBlocks[0].Text, schemes);

		MarkdownDocumentModel whole = Model.MarkdownDocumentModelBuilder.Build(
			string.Join("\n\n", markdown.ClosedBlocks.Select(block => block.Text)),
			schemes
		);

		Assert.IsFalse(((Model.MarkdownParagraph)firstBlock.Blocks.Single()).Inlines.OfType<Model.MarkdownFootnoteReference>().Any());
		Assert.IsTrue(((Model.MarkdownParagraph)whole.Blocks[0]).Inlines.OfType<Model.MarkdownFootnoteReference>().Any());
		Assert.IsInstanceOfType<Model.MarkdownList>(whole.Blocks[^1]);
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
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(5)]
	[DataRow(1000)]
	public void Append_AFenceUnderAListItem_LeavesTheListAndLosesItsIndentationInTheCode(int chunkSize)
	{
		StreamedMarkdown markdown = Stream("1. install\n   ```bash\n   npm i\n     --save\n   ```\n2. run", chunkSize);

		markdown.Complete();

		Assert.AreSequenceEqual(
			[
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "1. install"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "npm i\n  --save", "bash"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "2. run"),
			],

			[.. markdown.ClosedBlocks]
		);
	}

	[TestMethod]
	public void Append_ACodeLineWithLessIndentationThanItsFence_LosesOnlyTheSpacesItHas()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("  ```\nflush\n    deep\n  ```\n");

		Assert.AreEqual(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "flush\n  deep"), Assert.ContainsSingle(markdown.ClosedBlocks));
	}

	[TestMethod]
	public void OpenBlock_ACodeLineThatIsStillArriving_ShowsItWithoutTheIndentationOfItsFence()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("  ```\n  first\n    sec");

		Assert.AreEqual(new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Code, "first\n  sec"), markdown.OpenBlock);
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(7)]
	public void ReadOpenBlock_AtEveryChunk_AgreesWithTheCopyOfTheBlock_AndAnOpenCodeBlockOnlyGrows(int chunkSize)
	{
		const string Text = "intro\n\n  ```csharp\n  var x = 1;\n\n\n    var y = 2;\n   \n  ```\n\n```\r\nline\r\n\r\n   \r\nend";

		var markdown = new StreamedMarkdown();

		StreamedMarkdownBlockKind? heldKind = null;
		string held = string.Empty;
		int closed = 0;

		for (int index = 0; index < Text.Length; index += chunkSize)
		{
			markdown.Append(Text.Substring(index, Math.Min(chunkSize, Text.Length - index)));

			StreamedMarkdownBlock? open = markdown.OpenBlock;
			string text = open?.Text ?? string.Empty;

			Assert.AreEqual(open?.Kind, markdown.OpenBlockKind);
			Assert.AreEqual(text.Length, markdown.OpenBlockLength);

			foreach (int start in new[] { 0, 1, text.Length / 2, text.Length, text.Length + 1 })
				Assert.AreEqual(start < text.Length ? text[start..] : string.Empty, markdown.ReadOpenBlock(start), $"from {start} of '{text}'");

			if (heldKind == StreamedMarkdownBlockKind.Code && open?.Kind == StreamedMarkdownBlockKind.Code && markdown.ClosedBlocks.Count == closed)
				Assert.StartsWith(held, text, StringComparison.Ordinal);

			heldKind = open?.Kind;
			held = text;
			closed = markdown.ClosedBlocks.Count;
		}

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => markdown.ReadOpenBlock(-1));
	}

	[TestMethod]
	public void ReadOpenBlock_FromTheLengthOfAnEarlierRead_ReturnsWhatAnOpenCodeBlockGainedSince()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("```\n");

		for (int line = 0; line < 20_000; line++)
			markdown.Append($"line {line}\n");

		int length = markdown.OpenBlockLength;

		Assert.AreEqual(markdown.OpenBlock!.Text.Length, length);
		Assert.AreEqual(string.Empty, markdown.ReadOpenBlock(length));

		markdown.Append("tail");

		Assert.AreEqual("\ntail", markdown.ReadOpenBlock(length), "The line terminator that the earlier read left out comes with the next text.");
		Assert.AreEqual(markdown.OpenBlock.Text[length..], markdown.ReadOpenBlock(length));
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
	public void Append_TwoThousandChunks_ClosesEachParagraphOnce_AndExaminesACharacterAFewTimesAtMost()
	{
		var markdown = new StreamedMarkdown();
		int appended = 0;

		for (int chunk = 0; chunk < 2_000; chunk++)
		{
			string text = chunk % 20 == 19 ? "end of paragraph.\n\n" : $"word{chunk} ";

			markdown.Append(text);
			appended += text.Length;
		}

		Assert.HasCount(99, markdown.ClosedBlocks);
		Assert.IsNotNull(markdown.OpenBlock);
		Assert.IsLessThanOrEqualTo(3L * appended, markdown.InspectedCharacterCount);
	}

	[TestMethod]
	[DataRow("para\n\n  ", 20_000)]
	[DataRow("para\n\n\t", 20_000)]
	[DataRow("- item\n\n- ", 20_000)]
	[DataRow("- item\n\n  - ", 20_000)]
	public void Append_ALongLineThatContinuesTheBlockAfterABlankLine_IsNotClassifiedAgainForEachCharacter(string start, int length)
	{
		var markdown = new StreamedMarkdown();

		markdown.Append(start);

		long before = markdown.InspectedCharacterCount;

		for (int index = 0; index < length; index++)
			markdown.Append("x");

		Assert.IsEmpty(markdown.ClosedBlocks, "The line continues the block, so nothing closed.");
		Assert.IsLessThanOrEqualTo(2L * length, markdown.InspectedCharacterCount - before);
	}

	[TestMethod]
	[DataRow(1)]
	[DataRow(2)]
	[DataRow(3)]
	[DataRow(100)]
	public void Append_AListThatAParagraphStartingWithDigitsEnds_ClosesTheListAtAnyChunking(int chunkSize)
	{
		const string Text = "- one\n- two\n\n12 apples are left\n\n1. next\n\n10) tenth\n\n1234567890 is no list item\n";

		StreamedMarkdown whole = Stream(Text, chunkSize: Text.Length);
		StreamedMarkdown chunked = Stream(Text, chunkSize);

		whole.Complete();
		chunked.Complete();

		Assert.AreSequenceEqual([.. whole.ClosedBlocks], [.. chunked.ClosedBlocks]);

		Assert.AreSequenceEqual(
			[
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "- one\n- two"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "12 apples are left"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "1. next\n\n10) tenth"),
				new StreamedMarkdownBlock(StreamedMarkdownBlockKind.Text, "1234567890 is no list item"),
			],

			[.. chunked.ClosedBlocks]
		);
	}

	[TestMethod]
	public void OpenBlock_ReadTwiceWithoutAChunkBetween_IsTheSameBlock_AndAChunkChangesIt()
	{
		var markdown = new StreamedMarkdown();

		markdown.Append("```cs\nvar x = 1;\n");

		StreamedMarkdownBlock? first = markdown.OpenBlock;

		Assert.AreSame(first, markdown.OpenBlock);

		markdown.Append("var y = 2;");

		Assert.AreNotSame(first, markdown.OpenBlock);
		Assert.AreEqual("var x = 1;\nvar y = 2;", markdown.OpenBlock!.Text);

		markdown.Complete();

		Assert.IsNull(markdown.OpenBlock);
	}
}
