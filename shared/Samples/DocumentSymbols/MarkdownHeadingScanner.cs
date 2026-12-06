using Nickelony.CodeKit.Markdown;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Finds the headings of a Markdown text in document order, by walking the content model
/// of <c>Nickelony.CodeKit.Markdown</c>.
/// </summary>
/// <remarks>
/// The model carries no offsets, so a heading is found in the text by the source
/// it was parsed from, searching forward from the block before it.
/// </remarks>
internal static class MarkdownHeadingScanner
{
	/// <summary>Finds the headings of a text, including those inside quotes, lists and tables.</summary>
	/// <param name="text">The Markdown text.</param>
	/// <returns>The headings in document order.</returns>
	internal static IReadOnlyList<FoundHeading> Scan(string text)
	{
		MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(text);

		List<FoundHeading> headings = [];
		int cursor = 0;

		FindHeadings(blocks: model.Blocks, text, headings, ref cursor);

		return headings;
	}

	// Walks the blocks in document order. A block with a source is found from the end of the one before it, so a line of a code block that
	// repeats a heading is not taken for it; a container is entered at its start and left at its end.
	private static void FindHeadings(IReadOnlyList<MarkdownBlock> blocks, string text, List<FoundHeading> headings, ref int cursor)
	{
		foreach (MarkdownBlock block in blocks)
		{
			string source = block.SourceText ?? string.Empty;
			int start = source.Length > 0 ? text.IndexOf(source, cursor, StringComparison.Ordinal) : -1;

			if (start >= 0)
				cursor = start;

			switch (block)
			{
				case MarkdownHeading heading when start >= 0:
					// A Setext heading spans two lines, and the first one holds the name.
					int nameEnd = source.AsSpan().IndexOfAny('\r', '\n');

					headings.Add(
						new FoundHeading(
							Level: heading.Level,
							Name: PlainText(heading.Inlines),
							Range: new TextRange(start, source.Length),
							NameRange: new TextRange(start, nameEnd < 0 ? source.Length : nameEnd)
						)
					);

					break;

				case MarkdownQuote quote:
					FindHeadings(blocks: quote.Blocks, text, headings, ref cursor);
					break;

				case MarkdownList list:
					foreach (MarkdownListItem item in list.Items)
						FindHeadings(blocks: item.Blocks, text, headings, ref cursor);

					break;

				case MarkdownTable table:
					foreach (MarkdownTableRow row in table.Rows)
					{
						foreach (MarkdownTableCell cell in row.Cells)
							FindHeadings(blocks: cell.Blocks, text, headings, ref cursor);
					}

					break;

				case MarkdownParagraph
				or MarkdownCodeBlock
				or MarkdownThematicBreak:
					break;
			}

			if (start >= 0)
				cursor = start + source.Length;
		}
	}

	// A heading holds inline content, and its name is the text of that content without the marks around it.
	private static string PlainText(IReadOnlyList<MarkdownInline> inlines)
	{
		return string.Concat(
			inlines.Select(inline =>
				inline switch
				{
					MarkdownText text => text.Text,
					MarkdownCodeSpan code => code.Text,
					MarkdownImage image => ImageText(image),
					MarkdownLineBreak => " ",
					MarkdownEmphasis emphasis => PlainText(emphasis.Inlines),
					MarkdownLink link => PlainText(link.Inlines),
					MarkdownSpan span => PlainText(span.Inlines),
					MarkdownFootnoteReference reference => $"[{reference.Number}]",
					MarkdownTaskCheckbox => string.Empty,
					// A node of a later release has no text here.
					_ => string.Empty,
				}
			)
		);
	}

	// An image shows its alt content, or its target, or the renderer's placeholder word when it has neither.
	private static string ImageText(MarkdownImage image)
	{
		if (image.AltInlines.Count > 0)
			return PlainText(image.AltInlines);

		return image.Url ?? MarkdownRenderOptions.Default.ImagePlaceholderText;
	}
}
