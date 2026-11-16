using Nickelony.CodeKit.LanguageFeatures.DocumentSymbols;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers document-symbol requests with the language server's <c>textDocument/documentSymbol</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context: its options decide whether a flat symbol entry targets the requested document, and its logger
/// records a symbol the parser had to drop.
/// </param>
internal sealed class DocumentSymbolProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IDocumentSymbolProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<DocumentSymbol>> GetDocumentSymbolsAsync(DocumentSymbolRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<DocumentSymbolResponse?, IReadOnlyList<DocumentSymbol>>(
				buildRequest: static (textDocument, _, _) =>
					ServerRequest.Create(
						LspMethodNames.DocumentSymbol,
						new DocumentSymbolParams(textDocument),
						LanguageServerClientExtensions.RequestDocumentSymbolAsync
					),

				parseResponse: (response, document) =>
					DocumentSymbolFilter.FilterByName(
						DocumentSymbolResponseParser.Parse(
							response,
							lineMap: document.LineMap,
							requestDocumentUri: document.DocumentUri,
							documentIdentity: context.Options.DocumentIdentity,
							logger: context.Logger,
							maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters
						),

						request.FilterText
					),

				fallbackValue: [],
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsDocumentSymbols
			),

			cancellationToken
		);
	}
}
