using Nickelony.CodeKit.Markdown;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Finds the headings of a Markdown text in document order, by walking the content model
/// of <c>Nickelony.CodeKit.Markdown</c>.
/// </summary>
/// <remarks>
/// A block carries the range of the text it was parsed from, so a heading is found without a search for its source.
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

		FindHeadings(blocks: model.Blocks, headings);

		return headings;
	}

	// Walks the blocks in document order; a container is entered at its start and left at its end.
	private static void FindHeadings(IReadOnlyList<MarkdownBlock> blocks, List<FoundHeading> headings)
	{
		foreach (MarkdownBlock block in blocks)
		{
			switch (block)
			{
				case MarkdownHeading { SourceRange: { } range, SourceText: { } source } heading:
					// A Setext heading spans two lines, and the first one holds the name.
					int nameEnd = source.AsSpan().IndexOfAny('\r', '\n');

					headings.Add(
						new FoundHeading(
							Level: heading.Level,
							Name: PlainText(heading.Inlines),
							Range: range,
							NameRange: new TextRange(range.Offset, nameEnd < 0 ? range.Length : nameEnd)
						)
					);

					break;

				case MarkdownQuote quote:
					FindHeadings(blocks: quote.Blocks, headings);
					break;

				case MarkdownList list:
					foreach (MarkdownListItem item in list.Items)
						FindHeadings(blocks: item.Blocks, headings);

					break;

				case MarkdownTable table:
					foreach (MarkdownTableRow row in table.Rows)
					{
						foreach (MarkdownTableCell cell in row.Cells)
							FindHeadings(blocks: cell.Blocks, headings);
					}

					break;

				case MarkdownParagraph
				or MarkdownCodeBlock
				or MarkdownThematicBreak:
					break;
			}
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
