using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Markdown.Model;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>Answers a document-symbol request with the headings of a Markdown document, each below the nearest heading of a lower level.</summary>
/// <remarks>
/// It reads the content model of <c>Nickelony.CodeKit.Markdown</c>
/// the way a host with its own consumer of the model does. The model carries no offsets, so a heading is found in the text by the source
/// it was parsed from, searching forward from the block before it.
/// </remarks>
internal sealed class MarkdownHeadingSymbolProvider : IDocumentSymbolProvider
{
	private static readonly IReadOnlySet<string> s_noSchemes = new HashSet<string>();

	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		string text = request.DocumentText;
		MarkdownDocumentModel model = MarkdownDocumentModelBuilder.Build(text, s_noSchemes);

		List<FoundHeading> headings = [];
		int cursor = 0;

		FindHeadings(blocks: model.Blocks, text, headings, ref cursor);

		int next = 0;
		List<DocumentSymbol> symbols = Nest(headings, ref next, parentLevel: 0);

		return Task.FromResult(DocumentSymbolFilter.FilterByName(symbols, request.FilterText));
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
					MarkdownImagePlaceholder placeholder => placeholder.Text,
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

	private static List<DocumentSymbol> Nest(List<FoundHeading> headings, ref int next, int parentLevel)
	{
		List<DocumentSymbol> symbols = [];

		while (next < headings.Count && headings[next].Level > parentLevel)
		{
			FoundHeading heading = headings[next++];
			List<DocumentSymbol> children = Nest(headings, ref next, heading.Level);

			// A heading with no text, such as one that holds only an image, has no name to list.
			if (string.IsNullOrWhiteSpace(heading.Name))
			{
				symbols.AddRange(children);
				continue;
			}

			symbols.Add(
				new DocumentSymbol(
					name: heading.Name.Trim(),
					kind: DocumentSymbolKind.String,
					range: heading.Range,
					selectionRange: heading.NameRange
				)
				{
					Children = children,
				}
			);
		}

		return symbols;
	}

	private sealed record FoundHeading(int Level, string Name, TextRange Range, TextRange NameRange);
}
