using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;

namespace Nickelony.Samples;

/// <summary>Answers a document-symbol request with the headings of a Markdown document, each below the nearest heading of a lower level.</summary>
/// <remarks>
/// It reads the headings from the content model of <c>Nickelony.CodeKit.Markdown</c>, the way a host with its own consumer of the model does.
/// </remarks>
internal sealed class MarkdownHeadingSymbolProvider : IDocumentSymbolProvider
{
	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		IReadOnlyList<FoundHeading> headings = MarkdownHeadingScanner.Scan(request.DocumentText);

		int next = 0;
		List<DocumentSymbol> symbols = Nest(headings, ref next, parentLevel: 0);

		return Task.FromResult(DocumentSymbolFilter.FilterByName(symbols, request.FilterText));
	}

	private static List<DocumentSymbol> Nest(IReadOnlyList<FoundHeading> headings, ref int next, int parentLevel)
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
}
