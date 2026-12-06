using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Text;

namespace Nickelony.CodeKit.Markdown.Tests;

/// <summary>
/// Pins the Markdig-to-model mapping performed by the neutral <see cref="MarkdownDocumentModelBuilder"/>.
/// </summary>
/// <remarks>
/// The model is UI-framework-neutral, so these tests cover the walk once, in the neutral project,
/// instead of once per binding.
/// </remarks>
[TestClass]
public sealed class MarkdownDocumentModelBuilderTests
{
	private static MarkdownDocumentModel Build(string markdown) => MarkdownDocumentModelBuilder.Build(markdown);

	private static MarkdownBlock SingleBlock(MarkdownDocumentModel model) => model.Blocks.Single();

	private static MarkdownParagraph SingleParagraph(MarkdownDocumentModel model) => (MarkdownParagraph)SingleBlock(model);

	private static string GetText(MarkdownDocumentModel model) => GetText(SingleParagraph(model).Inlines);

	private static string GetText(IReadOnlyList<MarkdownInline> inlines)
	{
		var builder = new System.Text.StringBuilder();

		AppendText(builder, inlines);

		return builder.ToString();
	}

	private static void AppendText(System.Text.StringBuilder builder, IReadOnlyList<MarkdownInline> inlines)
	{
		foreach (MarkdownInline inline in inlines)
			AppendText(builder, inline);
	}

	private static void AppendText(System.Text.StringBuilder builder, MarkdownInline inline)
	{
		switch (inline)
		{
			case MarkdownText text:
				builder.Append(text.Text);
				break;

			case MarkdownCodeSpan codeSpan:
				builder.Append(codeSpan.Text);
				break;

			case MarkdownImage image:
				AppendText(builder, image.AltInlines);
				break;

			case MarkdownLineBreak:
				builder.Append('\n');
				break;

			case MarkdownLink link:
				AppendText(builder, link.Inlines);
				break;

			case MarkdownEmphasis emphasis:
				AppendText(builder, emphasis.Inlines);
				break;

			case MarkdownSpan span:
				AppendText(builder, span.Inlines);
				break;
		}
	}

	[TestMethod]
	public void Build_LiteralText_ProducesParagraphWithText()
	{
		MarkdownDocumentModel model = Build("plain text");

		Assert.HasCount(1, model.Blocks);
		Assert.AreEqual("plain text", GetText(model));
	}

	[TestMethod]
	public void Build_Heading_ProducesHeadingWithLevel()
	{
		var heading = (MarkdownHeading)SingleBlock(Build("### Heading"));

		Assert.AreEqual(3, heading.Level);
		Assert.AreEqual("Heading", GetText(heading.Inlines));
	}

	[TestMethod]
	public void Build_BoldItalicAndStrikethrough_ProduceEmphasisKinds()
	{
		MarkdownParagraph paragraph = SingleParagraph(Build("**bold** *italic* ~~gone~~"));

		var kinds = paragraph.Inlines.OfType<MarkdownEmphasis>().Select(emphasis => emphasis.Kind).ToList();

		Assert.AreSequenceEqual([MarkdownEmphasisKind.Bold, MarkdownEmphasisKind.Italic, MarkdownEmphasisKind.Strikethrough], kinds);
	}

	[DataRow("~sub~")]
	[DataRow("^sup^")]
	[DataRow("==mark==")]
	[DataRow("++ins++")]
	[TestMethod]
	public void Build_UnsupportedEmphasisVariant_StaysLiteralText(string variant)
	{
		MarkdownParagraph paragraph = SingleParagraph(Build(variant));

		Assert.AreEqual(variant, GetText(paragraph.Inlines));
		Assert.IsEmpty(paragraph.Inlines.OfType<MarkdownEmphasis>());
	}

	[TestMethod]
	public void Build_SoftLineBreak_ProducesSpace() => Assert.AreEqual("alpha beta", GetText(Build("alpha\nbeta")));

	[TestMethod]
	public void Build_HardLineBreak_ProducesLineBreak()
	{
		MarkdownParagraph paragraph = SingleParagraph(Build("alpha  \nbeta"));

		Assert.HasCount(1, paragraph.Inlines.OfType<MarkdownLineBreak>());
		Assert.AreEqual("alpha\nbeta", GetText(paragraph.Inlines));
	}

	[TestMethod]
	public void Build_InlineCode_ProducesCodeSpan()
	{
		var codeSpan = (MarkdownCodeSpan)SingleParagraph(Build("Use `TextEditor` here.")).Inlines[1];
		Assert.AreEqual("TextEditor", codeSpan.Text);
	}

	[TestMethod]
	public void Build_HttpsLink_KeepsTheTargetAsWritten()
	{
		var link = (MarkdownLink)SingleParagraph(Build("[docs](https://example.com)")).Inlines.Single();

		Assert.AreEqual("https://example.com", link.Url);
		Assert.AreEqual("docs", GetText(link.Inlines));
	}

	[TestMethod]
	public void Build_AnyTarget_IsKeptWhateverItsSchemeBecauseThePlannerDecidesWhichOpen()
	{
		var scripted = (MarkdownLink)SingleParagraph(Build("[x](javascript:alert(1))")).Inlines.Single();
		var relative = (MarkdownLink)SingleParagraph(Build("[x](docs/a.md)")).Inlines.Single();
		var empty = (MarkdownLink)SingleParagraph(Build("[x]()")).Inlines.Single();

		Assert.AreEqual("javascript:alert(1)", scripted.Url);
		Assert.AreEqual("docs/a.md", relative.Url);
		Assert.AreEqual(string.Empty, empty.Url);
		Assert.AreEqual("x", GetText(scripted.Inlines));
	}

	[TestMethod]
	public void Build_ReferenceLink_ResolvesTargetFromDefinition()
	{
		var link = (MarkdownLink)SingleParagraph(Build("[docs][ref]\n\n[ref]: https://example.com")).Inlines.Single();
		Assert.AreEqual("https://example.com", link.Url);
	}

	[TestMethod]
	public void Build_Autolink_KeepsTheTarget()
	{
		MarkdownParagraph paragraph = SingleParagraph(Build("See <https://example.com> for details."));

		MarkdownLink link = paragraph.Inlines.OfType<MarkdownLink>().Single();

		Assert.AreEqual("https://example.com", link.Url);
	}

	[TestMethod]
	public void Build_EmailAutolink_HasTheMailtoTargetAndTheBareAddressAsText()
	{
		MarkdownParagraph paragraph = SingleParagraph(Build("Write to <user@example.com> today."));
		MarkdownLink link = paragraph.Inlines.OfType<MarkdownLink>().Single();

		Assert.AreEqual("mailto:user@example.com", link.Url);
		Assert.AreEqual("user@example.com", GetText(link.Inlines));
	}

	[TestMethod]
	public void Build_ImageWithAltText_ProducesImageWithTargetAndAltContent()
	{
		var image = (MarkdownImage)SingleParagraph(Build("![alt text](https://example.com/image.png)")).Inlines.Single();

		Assert.AreEqual("https://example.com/image.png", image.Url);
		Assert.AreEqual("alt text", GetText(image.AltInlines));
	}

	[TestMethod]
	public void Build_ImageWithoutAltText_ProducesImageWithTargetAndNoAltContent()
	{
		var image = (MarkdownImage)SingleParagraph(Build("![](https://example.com/image.png)")).Inlines.Single();

		Assert.AreEqual("https://example.com/image.png", image.Url);
		Assert.IsEmpty(image.AltInlines);
	}

	[TestMethod]
	public void Build_ImageWithoutAltTextOrTarget_ProducesImageWithoutTarget()
	{
		var image = (MarkdownImage)SingleParagraph(Build("![]()")).Inlines.Single();

		Assert.IsNull(image.Url);
		Assert.IsEmpty(image.AltInlines);
	}

	[TestMethod]
	public void Build_ImageWithABlankTarget_ProducesImageWithoutTarget()
	{
		var image = (MarkdownImage)SingleParagraph(Build("![alt](< >)")).Inlines.Single();

		Assert.IsNull(image.Url);
		Assert.AreEqual("alt", GetText(image.AltInlines));
	}

	[TestMethod]
	public void Build_Null_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownDocumentModelBuilder.Build(null!));

	[TestMethod]
	public void Build_LinkedImage_ProducesLinkHoldingTheImage()
	{
		MarkdownParagraph paragraph = SingleParagraph(Build("[![alt text](https://example.com/image.png)](https://example.com)"));
		MarkdownLink link = paragraph.Inlines.OfType<MarkdownLink>().Single();

		Assert.AreEqual("https://example.com", link.Url);
		Assert.AreEqual("alt text", GetText(link.Inlines));
		Assert.IsInstanceOfType<MarkdownImage>(link.Inlines.Single());
	}

	[TestMethod]
	public void Build_HtmlEntity_DecodesToCharacter() => Assert.AreEqual("AT&T <ok> A", GetText(Build("AT&amp;T &lt;ok&gt; &#65;")));

	[TestMethod]
	public void Build_RawHtmlBlock_StaysLiteralText() => Assert.AreEqual("<div>raw</div>", GetText(Build("<div>raw</div>")));

	[TestMethod]
	public void Build_InlineHtml_StaysLiteralText() => Assert.AreEqual("before <b>bold</b> after", GetText(Build("before <b>bold</b> after")));

	[TestMethod]
	public void Build_FencedCodeBlock_ProducesLanguageAndCode()
	{
		var codeBlock = (MarkdownCodeBlock)SingleBlock(Build("```lua\nlocal value = 1\nprint(value)\n```"));

		Assert.AreEqual("lua", codeBlock.Language);
		Assert.AreEqual("local value = 1\nprint(value)", codeBlock.Code.TrimEnd('\n'));
	}

	[TestMethod]
	public void Build_FencedCodeBlockWithAttributes_KeepsOnlyTheLanguageToken()
	{
		// The fence attributes after the language token are dropped, so the token resolves as the language.
		var codeBlock = (MarkdownCodeBlock)SingleBlock(Build("```cs title=\"sample\"\nvar x = 1;\n```"));
		Assert.AreEqual("cs", codeBlock.Language);
	}

	[TestMethod]
	public void Build_BareFence_ProducesEmptyLanguageToken()
	{
		var codeBlock = (MarkdownCodeBlock)SingleBlock(Build("```\ncode\n```"));
		Assert.AreEqual(string.Empty, codeBlock.Language);
	}

	[TestMethod]
	public void Build_IndentedCodeBlock_HasNullLanguage()
	{
		var codeBlock = (MarkdownCodeBlock)SingleBlock(Build("    var x = 1;"));
		Assert.IsNull(codeBlock.Language);
	}

	[TestMethod]
	public void Build_Quote_ProducesQuotedBlocks()
	{
		var quote = (MarkdownQuote)SingleBlock(Build("> quoted"));

		Assert.HasCount(1, quote.Blocks);
		Assert.AreEqual("quoted", GetText(((MarkdownParagraph)quote.Blocks.Single()).Inlines));
	}

	[TestMethod]
	public void Build_BulletList_IsUnorderedStartingAtOne()
	{
		var list = (MarkdownList)SingleBlock(Build("- one\n- two"));

		Assert.IsFalse(list.IsOrdered);
		Assert.AreEqual(1, list.StartNumber);
		Assert.HasCount(2, list.Items);
	}

	[TestMethod]
	public void Build_OrderedList_ReportsStartNumber()
	{
		var list = (MarkdownList)SingleBlock(Build("3. three\n4. four"));

		Assert.IsTrue(list.IsOrdered);
		Assert.AreEqual(3, list.StartNumber);
	}

	[TestMethod]
	public void Build_OrderedListStartingAtZero_ClampsToOne()
	{
		var list = (MarkdownList)SingleBlock(Build("0. zero\n1. one"));

		Assert.AreEqual(1, list.StartNumber);
		Assert.HasCount(2, list.Items);
	}

	[TestMethod]
	public void Build_TightList_ReportsTightAndLooseListReportsLoose()
	{
		Assert.IsFalse(((MarkdownList)SingleBlock(Build("- one\n- two"))).IsLoose);
		Assert.IsTrue(((MarkdownList)SingleBlock(Build("- one\n\n- two"))).IsLoose);
	}

	[TestMethod]
	public void Build_Table_ProducesHeaderRowCellsAndColumnAlignments()
	{
		var table = (MarkdownTable)SingleBlock(Build("| left | center | right |\n|:--|:-:|--:|\n| 1 | 2 | 3 |"));

		Assert.HasCount(2, table.Rows);
		Assert.IsTrue(table.Rows[0].IsHeader);
		Assert.IsFalse(table.Rows[1].IsHeader);
		Assert.HasCount(3, table.Rows[1].Cells);

		Assert.AreSequenceEqual(
			[MarkdownColumnAlignment.Left, MarkdownColumnAlignment.Center, MarkdownColumnAlignment.Right],
			[.. table.ColumnAlignments]
		);

		Assert.AreEqual(MarkdownColumnAlignment.Left, table.Rows[1].Cells[0].Alignment);
		Assert.AreEqual(MarkdownColumnAlignment.Center, table.Rows[1].Cells[1].Alignment);
		Assert.AreEqual(MarkdownColumnAlignment.Right, table.Rows[1].Cells[2].Alignment);
	}

	[TestMethod]
	public void Build_TableWithoutAlignment_ReportsNullColumnAlignment()
	{
		var table = (MarkdownTable)SingleBlock(Build("| a |\n|---|\n| 1 |"));

		Assert.HasCount(1, table.ColumnAlignments);
		Assert.IsNull(table.ColumnAlignments[0]);
		Assert.IsNull(table.Rows[1].Cells[0].Alignment);
	}

	[TestMethod]
	public void Build_ThematicBreak_ProducesThematicBreak()
	{
		MarkdownDocumentModel model = Build("before\n\n---\n\nafter");

		Assert.HasCount(3, model.Blocks);
		Assert.IsInstanceOfType<MarkdownThematicBreak>(model.Blocks[1]);
	}

	[TestMethod]
	public void Build_CodeBlockInsideBlockquote_ProducesNestedCodeBlock()
	{
		var quote = (MarkdownQuote)SingleBlock(Build("> ```\n> local x = 1\n> ```"));

		var codeBlock = (MarkdownCodeBlock)quote.Blocks.Single();

		Assert.AreEqual("local x = 1", codeBlock.Code.TrimEnd('\n'));
	}

	[TestMethod]
	public void Build_TaskListItems_StartTheirParagraphWithTheCheckbox()
	{
		var list = (MarkdownList)SingleBlock(Build("- [ ] open\n- [x] done\n- [X] done too\n- plain"));

		bool?[] states =
		[
			.. list.Items.Select(item =>
				((MarkdownParagraph)item.Blocks[0]).Inlines[0] is MarkdownTaskCheckbox checkbox ? checkbox.IsChecked : (bool?)null
			),
		];

		Assert.AreSequenceEqual([false, true, true, null], states);
	}

	[TestMethod]
	public void Build_TaskCheckbox_LeavesTheItemTextAfterIt()
	{
		var list = (MarkdownList)SingleBlock(Build("1. [x] done"));

		IReadOnlyList<MarkdownInline> inlines = ((MarkdownParagraph)list.Items.Single().Blocks.Single()).Inlines;

		Assert.AreEqual(new MarkdownTaskCheckbox(true), inlines[0]);
		Assert.AreEqual(" done", ((MarkdownText)inlines[1]).Text);
	}

	[TestMethod]
	public void Build_BracketsOutsideTheStartOfAListItem_StayLiteralText() =>
		Assert.AreEqual("[ ] not a task and - [x] neither", GetText(Build("[ ] not a task and - [x] neither")));

	[TestMethod]
	public void Build_FootnoteReferences_AreNumberedInTheOrderTheyAppear()
	{
		MarkdownDocumentModel model = Build("Second[^b] first[^a] again[^b].\n\n[^a]: A.\n\n[^b]: B.");

		IReadOnlyList<MarkdownInline> inlines = ((MarkdownParagraph)model.Blocks[0]).Inlines;
		int[] numbers = [.. inlines.OfType<MarkdownFootnoteReference>().Select(reference => reference.Number)];

		Assert.AreSequenceEqual([1, 2, 1], numbers);
	}

	[TestMethod]
	public void Build_FootnoteDefinitions_FollowARuleAsAnOrderedListInReferenceOrder()
	{
		MarkdownDocumentModel model = Build("One[^a] two[^b].\n\n[^b]: Bee.\n\n[^a]: Ay.");

		Assert.HasCount(3, model.Blocks);
		Assert.IsInstanceOfType<MarkdownThematicBreak>(model.Blocks[1]);

		var list = (MarkdownList)model.Blocks[2];

		Assert.IsTrue(list.IsOrdered);
		Assert.AreEqual(1, list.StartNumber);
		Assert.IsFalse(list.IsLoose);

		string[] notes = [.. list.Items.Select(item => GetText(((MarkdownParagraph)item.Blocks.Single()).Inlines))];

		Assert.AreSequenceEqual(["Ay.", "Bee."], notes);
	}

	[TestMethod]
	public void Build_FootnoteDefinition_DropsTheBackReferenceMarkdigAppends()
	{
		var list = (MarkdownList)Build("One[^a].\n\n[^a]: Ay.").Blocks[2];

		IReadOnlyList<MarkdownInline> inlines = ((MarkdownParagraph)list.Items.Single().Blocks.Single()).Inlines;

		Assert.IsFalse(inlines.Any(inline => inline is MarkdownFootnoteReference));
		Assert.AreEqual("Ay.", GetText(inlines));
	}

	[TestMethod]
	public void Build_FootnoteWithSeveralBlocks_MakesTheListLoose()
	{
		var list = (MarkdownList)Build("One[^a].\n\n[^a]: First.\n\n    Second.").Blocks[2];

		Assert.IsTrue(list.IsLoose);
		Assert.HasCount(2, list.Items.Single().Blocks);
	}

	[TestMethod]
	public void Build_FootnoteNoReferenceUses_IsLeftOut() =>
		Assert.IsInstanceOfType<MarkdownParagraph>(Build("Plain.\n\n[^unused]: Nobody points here.").Blocks.Single());

	[TestMethod]
	public void Build_Blocks_CarryTheirSourceText()
	{
		MarkdownDocumentModel model = Build("# Title\n\ntext line one\ntext line two\n\n```lua\nx = 1\n```\n\n- item\n  ```sh\n  ls\n  ```");

		Assert.AreEqual("# Title", model.Blocks[0].SourceText);
		Assert.AreEqual("text line one\ntext line two", model.Blocks[1].SourceText);
		Assert.AreEqual("```lua\nx = 1\n```", model.Blocks[2].SourceText);

		var list = (MarkdownList)model.Blocks[3];

		Assert.IsNotNull(list.SourceText);
		Assert.AreEqual("item", ((MarkdownParagraph)list.Items.Single().Blocks[0]).SourceText);
		Assert.Contains("```sh", list.Items.Single().Blocks[1].SourceText!);
	}

	[TestMethod]
	public void Build_Blocks_CarryTheOffsetsOfTheirSourceText()
	{
		const string Source = "# Title\n\ntext line one\ntext line two\n\n```lua\nx = 1\n```\n\n- item\n  ```sh\n  ls\n  ```";

		MarkdownDocumentModel model = Build(Source);

		Assert.AreEqual(new TextRange(0, 7), model.Blocks[0].SourceRange);
		Assert.AreEqual(new TextRange(9, 27), model.Blocks[1].SourceRange);
		Assert.AreEqual(new TextRange(38, 16), model.Blocks[2].SourceRange);

		// Every block that has source text names the range of that text, at every depth, and a block with none has no range.
		List<MarkdownBlock> blocks = [.. model.Blocks];

		for (int index = 0; index < blocks.Count; index++)
		{
			MarkdownBlock block = blocks[index];

			if (block.SourceText is null)
				Assert.IsNull(block.SourceRange);
			else
				Assert.AreEqual(block.SourceText, Source.Substring(block.SourceRange!.Value.Offset, block.SourceRange.Value.Length));

			if (block is MarkdownList list)
				blocks.AddRange(list.Items.SelectMany(item => item.Blocks));
		}

		Assert.IsGreaterThan(model.Blocks.Count, blocks.Count);
	}

	[TestMethod]
	public void Build_FootnoteList_HasNoSourceRange()
	{
		MarkdownDocumentModel model = Build("One[^a].\n\n[^a]: Ay.");

		Assert.IsNull(model.Blocks[1].SourceRange);
		Assert.IsNull(model.Blocks[2].SourceRange);
		Assert.AreEqual(new TextRange(0, 8), model.Blocks[0].SourceRange);
	}

	[TestMethod]
	public void Build_EmphasisTenThousandLevelsDeep_KeepsTheTextAndCapsTheNesting()
	{
		const int Levels = 10_000;

		MarkdownDocumentModel model = Build(new string('*', Levels) + "deep" + new string('*', Levels));

		AssertNestingIsCapped(model);
		Assert.Contains("deep", GetAllText(model));
	}

	[TestMethod]
	public void Build_QuotesPastTheCap_KeepTheTextOfTheDeepBlocks()
	{
		int levels = MarkdownDocumentModelBuilder.MaxNestingDepth + 30;

		MarkdownDocumentModel model = Build(string.Concat(Enumerable.Repeat("> ", levels)) + "buried");

		AssertNestingIsCapped(model);
		Assert.Contains("buried", GetAllText(model));
	}

	// The model keeps the structure up to the cap and holds the plain text of what is deeper: a paragraph above the first level and a text node
	// below the last add two nodes to the path.
	private static void AssertNestingIsCapped(MarkdownDocumentModel model)
	{
		int depth = GetNestingDepth(model);

		Assert.IsGreaterThanOrEqualTo(MarkdownDocumentModelBuilder.MaxNestingDepth, depth);
		Assert.IsLessThanOrEqualTo(MarkdownDocumentModelBuilder.MaxNestingDepth + 2, depth);
	}

	// Iterative on purpose: a regression of the cap must fail this test, not overflow the stack of the test host.
	private static int GetNestingDepth(MarkdownDocumentModel model)
	{
		int deepest = 0;
		var pending = new Stack<(object Node, int Depth)>();

		foreach (MarkdownBlock block in model.Blocks)
			pending.Push((block, 1));

		while (pending.Count > 0)
		{
			(object node, int depth) = pending.Pop();

			deepest = Math.Max(deepest, depth);

			foreach (object child in GetChildren(node))
				pending.Push((child, depth + 1));
		}

		return deepest;
	}

	private static string GetAllText(MarkdownDocumentModel model)
	{
		var builder = new System.Text.StringBuilder();
		var pending = new Stack<object>(model.Blocks.Reverse());

		while (pending.Count > 0)
		{
			object node = pending.Pop();

			if (node is MarkdownText text)
				builder.Append(text.Text);

			foreach (object child in GetChildren(node).Reverse())
				pending.Push(child);
		}

		return builder.ToString();
	}

	private static IEnumerable<object> GetChildren(object node)
	{
		return node switch
		{
			MarkdownParagraph paragraph => paragraph.Inlines,
			MarkdownHeading heading => heading.Inlines,
			MarkdownQuote quote => quote.Blocks,
			MarkdownList list => list.Items.SelectMany(item => item.Blocks),
			MarkdownTable table => table.Rows.SelectMany(row => row.Cells).SelectMany(cell => cell.Blocks),
			MarkdownEmphasis emphasis => emphasis.Inlines,
			MarkdownLink link => link.Inlines,
			MarkdownImage image => image.AltInlines,
			MarkdownSpan span => span.Inlines,
			_ => [],
		};
	}

	[TestMethod]
	public void Build_FootnoteList_HasNoSourceText()
	{
		MarkdownDocumentModel model = Build("One[^a].\n\n[^a]: Ay.");

		Assert.IsNull(model.Blocks[1].SourceText);
		Assert.IsNull(model.Blocks[2].SourceText);
		Assert.AreEqual("Ay.", ((MarkdownParagraph)((MarkdownList)model.Blocks[2]).Items.Single().Blocks.Single()).SourceText);
	}
}
