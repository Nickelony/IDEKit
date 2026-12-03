using System.Globalization;
using System.Text;
using Markdig;
using Markdig.Extensions.EmphasisExtras;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Helpers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdigBlock = Markdig.Syntax.Block;
using MarkdigInline = Markdig.Syntax.Inlines.Inline;
using MarkdigMarkdown = Markdig.Markdown;
using MarkdigTable = Markdig.Extensions.Tables.Table;
using MarkdigTableCell = Markdig.Extensions.Tables.TableCell;
using MarkdigTableRow = Markdig.Extensions.Tables.TableRow;

namespace Nickelony.CodeKit.Markdown.Model;

/// <summary>
/// Parses Markdown and walks the Markdig AST into the engine-neutral <see cref="MarkdownDocumentModel"/>.
/// </summary>
/// <remarks>
/// The pipeline is deliberately narrow so unsupported Markdig constructs render as literal
/// text instead of an approximation with the wrong style. Raw HTML is shown literally rather than interpreted.
/// A footnote definition becomes an item of the ordered list that follows a thematic break at the end
/// of the document, and a footnote reference becomes a <see cref="MarkdownFootnoteReference"/>. Blocks and inlines
/// nest at most <see cref="MaxNestingDepth"/> levels deep, and anything nested deeper becomes the plain text it holds,
/// so hostile input cannot overflow the stack of the walk or of a renderer.
/// </remarks>
public static class MarkdownDocumentModelBuilder
{
	/// <summary>
	/// The number of levels of nested blocks and inlines the model keeps; deeper content becomes plain text.
	/// </summary>
	public static int MaxNestingDepth => 64;

	// The text of an image that has no URL, which MarkdownRenderOptions offers a host to replace.
	internal const string DefaultImagePlaceholderText = "image";

	private static readonly MarkdownPipeline s_pipeline = new MarkdownPipelineBuilder()
		.UsePipeTables()
		.UseAutoLinks()
		.UseEmphasisExtras(EmphasisExtraOptions.Strikethrough)
		.UseTaskLists()
		.UseFootnotes()
		.Build();

	/// <summary>Parses the given Markdown and walks it into the neutral document model.</summary>
	/// <param name="markdown">
	/// The Markdown content to parse; its line terminators should be line feeds, because code text keeps
	/// them unchanged.
	/// </param>
	/// <param name="supportedSchemes">
	/// The URI schemes a link target may use to be reported as openable, matched against the lowercase scheme
	/// of the target.
	/// </param>
	/// <param name="imagePlaceholderText">
	/// The text that stands for an image that has no URL, such as a localized word; <c>image</c> by default.
	/// </param>
	/// <returns>The document model.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="markdown"/>, <paramref name="supportedSchemes"/> or <paramref name="imagePlaceholderText"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="imagePlaceholderText"/> is empty or white space.</exception>
	public static MarkdownDocumentModel Build(
		string markdown,
		IReadOnlySet<string> supportedSchemes,
		string imagePlaceholderText = DefaultImagePlaceholderText
	)
	{
		ArgumentNullException.ThrowIfNull(markdown);
		ArgumentNullException.ThrowIfNull(supportedSchemes);

		ArgumentException.ThrowIfNullOrWhiteSpace(imagePlaceholderText);

		MarkdownDocument document = MarkdigMarkdown.Parse(markdown, s_pipeline);

		return new MarkdownDocumentModel(
			BuildChildren(container: document, markdown, context: new MarkdownBuildContext(supportedSchemes, imagePlaceholderText), depth: 0)
		);
	}

	// What a walk needs besides the syntax tree: the schemes that make a link openable and the text of an image that has no URL.
	private sealed record MarkdownBuildContext(IReadOnlySet<string> SupportedSchemes, string ImagePlaceholderText);

	private static MarkdownBlock? BuildBlock(MarkdigBlock block, string markdown, MarkdownBuildContext context, int depth)
	{
		return block switch
		{
			ParagraphBlock paragraphBlock => BuildParagraph(paragraphBlock.Inline, context, depth),
			HeadingBlock headingBlock => new MarkdownHeading(headingBlock.Level, BuildInlines(headingBlock.Inline, context, depth)),
			FencedCodeBlock fencedCodeBlock => new MarkdownCodeBlock(fencedCodeBlock.Info?.Trim() ?? string.Empty, LineGroupText(fencedCodeBlock)),
			CodeBlock codeBlock => new MarkdownCodeBlock(null, LineGroupText(codeBlock)),
			QuoteBlock quoteBlock => new MarkdownQuote(BuildChildren(container: quoteBlock, markdown, context, depth: depth + 1)),
			ListBlock listBlock => BuildList(listBlock, markdown, context, depth),
			ThematicBreakBlock => new MarkdownThematicBreak(),
			MarkdigTable tableBlock => BuildTable(tableBlock, markdown, context, depth),
			// Raw HTML is not interpreted; the documented contract is that unsupported constructs render as literal text, and dropping
			// the block would also merge the surrounding paragraphs visually. The line group is normalized (line feeds, terminator
			// dropped) exactly like a code block's, so the literal text does not carry the terminator that ends its last line.
			HtmlBlock htmlBlock => new MarkdownParagraph([new MarkdownText(MarkdownBlockTextNormalizer.Normalize(LineGroupText(htmlBlock)))]),
			// Defensive fallback for a leaf block with inline content that the enabled pipeline does not produce;
			// unsupported constructs are handled as literal text before they reach this point.
			_ => block is LeafBlock { Inline: not null } leafBlock ? BuildParagraph(leafBlock.Inline, context, depth) : null,
		};
	}

	private static List<MarkdownBlock> BuildChildren(ContainerBlock container, string markdown, MarkdownBuildContext context, int depth)
	{
		if (depth >= MaxNestingDepth)
			return FlattenToParagraphs(container);

		var blocks = new List<MarkdownBlock>(container.Count);

		foreach (MarkdigBlock child in container)
		{
			if (child is FootnoteGroup footnoteGroup)
			{
				AddFootnotes(blocks, group: footnoteGroup, markdown, context, depth);
				continue;
			}

			MarkdownBlock? modelBlock = BuildBlock(block: child, markdown, context, depth);

			if (modelBlock is not null)
				blocks.Add(modelBlock with { SourceText = GetSourceText(child, markdown) });
		}

		return blocks;
	}

	// Markdig puts every footnote definition into one group at the end of the document and drops the ones no reference uses, and the span it gives
	// the group covers the whole document. The group becomes a rule and an ordered list without a source range of their own, whose items keep the
	// numbers the references show.
	private static void AddFootnotes(List<MarkdownBlock> blocks, FootnoteGroup group, string markdown, MarkdownBuildContext context, int depth)
	{
		var items = new List<MarkdownListItem>(group.Count);

		int startNumber = 1;
		bool isLoose = false;

		foreach (Footnote footnote in group.OfType<Footnote>())
		{
			if (items.Count == 0)
				startNumber = Math.Max(1, footnote.Order);

			List<MarkdownBlock> footnoteBlocks = BuildChildren(container: footnote, markdown, context, depth: depth + 1);

			isLoose |= footnoteBlocks.Count > 1;
			items.Add(new MarkdownListItem(footnoteBlocks));
		}

		if (items.Count == 0)
			return;

		blocks.Add(new MarkdownThematicBreak());
		blocks.Add(new MarkdownList(IsOrdered: true, startNumber, isLoose, items));
	}

	private static string? GetSourceText(MarkdigBlock block, string markdown)
	{
		SourceSpan span = block.Span;
		return span.Start >= 0 && span.End >= span.Start && span.End < markdown.Length ? markdown.Substring(span.Start, span.Length) : null;
	}

	// Markdig's line group ends without the terminator of its last line. Restoring it keeps an authored trailing blank line, because the
	// normalizer removes one final line feed and would otherwise take the terminator of that blank line for the end of the block.
	private static string LineGroupText(LeafBlock block)
	{
		StringLineGroup lines = block.Lines;
		return lines.Count == 0 ? string.Empty : lines.ToString() + lines.Lines[lines.Count - 1].NewLine.AsString();
	}

	private static MarkdownParagraph BuildParagraph(ContainerInline? inline, MarkdownBuildContext context, int depth) =>
		new(BuildInlines(inline, context, depth));

	private static MarkdownList BuildList(ListBlock listBlock, string markdown, MarkdownBuildContext context, int depth)
	{
		var items = new List<MarkdownListItem>(listBlock.Count);

		foreach (MarkdigBlock item in listBlock)
		{
			if (item is ListItemBlock listItemBlock)
				items.Add(new MarkdownListItem(BuildChildren(container: listItemBlock, markdown, context, depth: depth + 1)));
		}

		// The text marker styles reject a start number below one, while CommonMark allows an ordered list to
		// start at zero; such a list renders as a number-one list instead of failing the whole document.
		int startNumber = 1;

		if (
			listBlock.IsOrdered
			&& int.TryParse(s: listBlock.OrderedStart, style: NumberStyles.None, provider: CultureInfo.InvariantCulture, result: out int start)
		)
		{
			startNumber = Math.Max(1, start);
		}

		return new MarkdownList(IsOrdered: listBlock.IsOrdered, startNumber, IsLoose: listBlock.IsLoose, items);
	}

	private static MarkdownTable BuildTable(MarkdigTable tableBlock, string markdown, MarkdownBuildContext context, int depth)
	{
		var columnAlignments = new List<MarkdownColumnAlignment?>(tableBlock.ColumnDefinitions.Count);

		foreach (TableColumnDefinition columnDefinition in tableBlock.ColumnDefinitions)
			columnAlignments.Add(GetColumnAlignment(columnDefinition.Alignment));

		var rows = new List<MarkdownTableRow>(tableBlock.Count);

		foreach (MarkdigTableRow markdownRow in tableBlock.Cast<MarkdigTableRow>())
		{
			var cells = new List<MarkdownTableCell>(markdownRow.Count);
			int columnIndex = 0;

			foreach (MarkdigTableCell markdownCell in markdownRow.Cast<MarkdigTableCell>())
			{
				cells.Add(
					new MarkdownTableCell(
						BuildChildren(container: markdownCell, markdown, context, depth: depth + 1),
						GetColumnAlignment(tableBlock, columnIndex)
					)
				);

				// GFM column alignment is carried by the table's column definitions, not by the cells, and a
				// pipe table has no spanning cells, so each cell advances exactly one column.
				columnIndex++;
			}

			rows.Add(new MarkdownTableRow(markdownRow.IsHeader, cells));
		}

		return new MarkdownTable(rows, columnAlignments);
	}

	private static MarkdownColumnAlignment? GetColumnAlignment(MarkdigTable table, int columnIndex)
	{
		if (columnIndex < 0 || columnIndex >= table.ColumnDefinitions.Count)
			return null;

		return GetColumnAlignment(table.ColumnDefinitions[columnIndex].Alignment);
	}

	private static MarkdownColumnAlignment? GetColumnAlignment(TableColumnAlign? alignment)
	{
		return alignment switch
		{
			TableColumnAlign.Left => MarkdownColumnAlignment.Left,
			TableColumnAlign.Center => MarkdownColumnAlignment.Center,
			TableColumnAlign.Right => MarkdownColumnAlignment.Right,
			_ => null,
		};
	}

	private static List<MarkdownInline> BuildInlines(ContainerInline? container, MarkdownBuildContext context, int depth)
	{
		if (container is null)
			return [];

		if (depth >= MaxNestingDepth)
		{
			string text = GetInlineText(container);
			return text.Length == 0 ? [] : [new MarkdownText(text)];
		}

		var inlines = new List<MarkdownInline>();
		MarkdigInline? current = container.FirstChild;

		while (current is not null)
		{
			MarkdigInline? next = current.NextSibling;
			MarkdownInline? modelInline = BuildInline(current, context, depth);

			if (modelInline is not null)
				inlines.Add(modelInline);

			current = next;
		}

		return inlines;
	}

	private static MarkdownInline? BuildInline(MarkdigInline inline, MarkdownBuildContext context, int depth)
	{
		return inline switch
		{
			LiteralInline literalInline => new MarkdownText(literalInline.Content.ToString()),
			CodeInline codeInline => new MarkdownCodeSpan(codeInline.Content.ToString()),
			// CommonMark decodes entity references to their characters; an unhandled node would delete the character
			// from the rendered text instead of showing it.
			HtmlEntityInline htmlEntityInline => new MarkdownText(htmlEntityInline.Transcoded.ToString()),
			TaskList taskList => new MarkdownTaskCheckbox(taskList.Checked),
			// The back reference that Markdig appends to the last paragraph of a footnote has no counterpart in a display-only reference.
			FootnoteLink { IsBackLink: true } => null,
			FootnoteLink footnoteLink => new MarkdownFootnoteReference(footnoteLink.Footnote.Order),
			LinkInline linkInline => BuildLink(linkInline, context, depth),
			AutolinkInline autolinkInline => BuildAutolink(autolinkInline, context),
			EmphasisInline emphasisInline => new MarkdownEmphasis(GetEmphasisKind(emphasisInline), BuildInlines(emphasisInline, context, depth + 1)),
			// CommonMark soft breaks join the lines of a paragraph with a space; only hard breaks
			// (two trailing spaces or a trailing backslash) start a new line.
			LineBreakInline lineBreakInline => lineBreakInline.IsHard ? new MarkdownLineBreak() : new MarkdownText(" "),
			// Raw inline HTML is shown literally instead of being dropped, matching the contract that
			// unsupported constructs render as literal text.
			HtmlInline htmlInline => new MarkdownText(htmlInline.Tag ?? string.Empty),
			_ => inline is ContainerInline container ? new MarkdownSpan(BuildInlines(container, context, depth + 1)) : null,
		};
	}

	private static MarkdownInline BuildLink(LinkInline linkInline, MarkdownBuildContext context, int depth)
	{
		List<MarkdownInline> inlines = BuildInlines(linkInline, context, depth + 1);

		if (linkInline.IsImage)
		{
			// An image whose alt text is empty would otherwise render as nothing at all; the image target is
			// shown as a muted italic placeholder so the image stays visible in the flow.
			return inlines.Count == 0
				? new MarkdownSpan([new MarkdownImagePlaceholder(CreateImagePlaceholderText(linkInline, context))])
				: new MarkdownSpan(inlines);
		}

		return new MarkdownLink(ResolveOpenableUri(linkInline.Url, context), inlines);
	}

	private static MarkdownLink BuildAutolink(AutolinkInline autolinkInline, MarkdownBuildContext context)
	{
		// An email autolink carries the bare address as its URL, so the mailto target is added here;
		// the display text stays the address, matching CommonMark. A "mailto:" autolink keeps both the
		// target and the display text as written.
		string url = autolinkInline.Url;
		string target = autolinkInline.IsEmail && url.Length > 0 ? "mailto:" + url : url;

		return new MarkdownLink(ResolveOpenableUri(target, context), [new MarkdownText(url)]);
	}

	private static Uri? ResolveOpenableUri(string? url, MarkdownBuildContext context) =>
		Uri.TryCreate(url, UriKind.Absolute, out Uri? uri) && context.SupportedSchemes.Contains(uri.Scheme) ? uri : null;

	private static string CreateImagePlaceholderText(LinkInline image, MarkdownBuildContext context) =>
		string.IsNullOrWhiteSpace(image.Url) ? context.ImagePlaceholderText : image.Url!;

	// Content past the depth cap keeps its words and loses its structure. Both walks are iterative, because the depth that needs the cap
	// is the depth a recursive walk cannot survive.
	private static List<MarkdownBlock> FlattenToParagraphs(ContainerBlock container)
	{
		var paragraphs = new List<MarkdownBlock>();

		foreach (LeafBlock leaf in container.Descendants<LeafBlock>())
		{
			string text = leaf.Inline is { } inline ? GetInlineText(inline) : MarkdownBlockTextNormalizer.Normalize(LineGroupText(leaf));

			if (text.Length > 0)
				paragraphs.Add(new MarkdownParagraph([new MarkdownText(text)]));
		}

		return paragraphs;
	}

	private static string GetInlineText(ContainerInline container)
	{
		var builder = new StringBuilder();

		foreach (MarkdigInline inline in container.Descendants().Cast<MarkdigInline>())
		{
			switch (inline)
			{
				case LiteralInline literalInline:
					builder.Append(literalInline.Content);
					break;

				case CodeInline codeInline:
					builder.Append(codeInline.Content);
					break;

				case HtmlEntityInline htmlEntityInline:
					builder.Append(htmlEntityInline.Transcoded);
					break;

				case HtmlInline htmlInline:
					builder.Append(htmlInline.Tag);
					break;

				case AutolinkInline autolinkInline:
					builder.Append(autolinkInline.Url);
					break;

				case LineBreakInline:
					builder.Append(' ');
					break;
			}
		}

		return builder.ToString();
	}

	private static MarkdownEmphasisKind GetEmphasisKind(EmphasisInline emphasisInline)
	{
		if (emphasisInline.DelimiterChar == '~')
			return MarkdownEmphasisKind.Strikethrough;

		return emphasisInline.DelimiterCount >= 2 ? MarkdownEmphasisKind.Bold : MarkdownEmphasisKind.Italic;
	}
}
