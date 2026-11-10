using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers reference requests with the language server's <c>textDocument/references</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">The provider context, whose options decide whether a location is in the requested document.</param>
internal sealed class ReferenceProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IReferenceProvider
{
	/// <inheritdoc/>
	public async Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<LocationPayload[]?, IReadOnlyList<ReferenceLocation>>(
					method: LspMethodNames.References,

					buildParameters: (textDocument, position, _) =>
						new ReferenceParams(textDocument, position, new ReferenceContextPayload(IncludeDeclaration: request.IncludeDeclaration)),

					parseResponse: (response, document) =>
						RequestedDocumentUriReplacer.Replace(
							locations: ReferenceResponseParser.Parse(response, context.Options.FileUriAuthority),
							requestDocumentUri: request.DocumentUri,
							requestFilePath: document.NormalizedFilePath,
							pathComparison: context.Options.PathComparison
						),

					fallbackValue: [],
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsReferences,
					offset: request.SymbolOffset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
