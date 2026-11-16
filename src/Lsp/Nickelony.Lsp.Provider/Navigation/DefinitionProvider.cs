using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers definition requests with the language server's <c>textDocument/definition</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context, whose options decide whether a location is in the requested document.
/// </param>
internal sealed class DefinitionProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IDefinitionProvider
{
	/// <inheritdoc/>
	public Task<DefinitionLocation?> GetDefinitionAsync(DefinitionRequest request, CancellationToken cancellationToken = default)
	{
		if (request.SymbolOffset is not { } symbolOffset)
			return Task.FromResult<DefinitionLocation?>(null);

		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<DefinitionResponse?, DefinitionLocation?>(
				buildRequest: static (textDocument, position, _) =>
					ServerRequest.Create(
						LspMethodNames.Definition,
						new TextDocumentPositionParams(textDocument, position),
						LanguageServerClientExtensions.RequestDefinitionAsync
					),

				parseResponse: (response, document) =>
					RequestedDocumentUriReplacer.Replace(
						DefinitionResponseParser.Parse(
							response,
							context.Options.FileUriAuthority,
							document.BeginLocationPositions(context.PositionMapper, context.Options.DocumentIdentity.Comparer)
						),

						document.DocumentUri,
						context.Options.DocumentIdentity.Comparer
					),

				fallbackValue: null,
				offset: symbolOffset
			),

			cancellationToken
		);
	}
}
