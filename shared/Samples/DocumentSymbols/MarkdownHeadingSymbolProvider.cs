using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.CodeKit.Text;

namespace Nickelony.Samples;

/// <summary>
/// Answers a document-symbol request with the headings of a Markdown document, each below the nearest heading
/// of a lower level.
/// </summary>
/// <remarks>
/// The range of a symbol is its section, from the heading to the next
/// heading of the same or a higher level, so the breadcrumbs and the sticky scroll can tell which sections the caret
/// and the view are inside; the selection range is the line that holds the name. It reads the headings from the content
/// model of <c>Nickelony.CodeKit.Markdown</c>, the way a host with its own consumer of the model does.
/// </remarks>
internal sealed class MarkdownHeadingSymbolProvider : IDocumentSymbolProvider
{
	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<FoundHeading> headings = MarkdownHeadingScanner.Scan(request.DocumentText);

		int next = 0;
		List<DocumentSymbol> symbols = Nest(headings, textLength: request.DocumentText.Length, ref next, parentLevel: 0);

		return Task.FromResult(DocumentSymbolFilter.FilterByName(symbols, request.FilterText));
	}

	private static List<DocumentSymbol> Nest(IReadOnlyList<FoundHeading> headings, int textLength, ref int next, int parentLevel)
	{
		List<DocumentSymbol> symbols = [];

		while (next < headings.Count && headings[next].Level > parentLevel)
		{
			FoundHeading heading = headings[next++];
			List<DocumentSymbol> children = Nest(headings, textLength, ref next, parentLevel: heading.Level);

			// The section ends where the next heading of the same or a higher level starts, which is where the nesting stopped.
			int sectionEnd = next < headings.Count ? headings[next].Range.Offset : textLength;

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
					range: TextRange.FromBounds(heading.Range.Offset, Math.Max(heading.Range.EndOffset, sectionEnd)),
					selectionRange: heading.NameRange
				)
				{
					Children = children,
				}
			);
		}

		return symbols;
	}
}
