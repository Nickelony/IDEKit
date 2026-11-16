using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers reference requests with the language server's <c>textDocument/references</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context, whose options decide whether a location is in the requested document.
/// </param>
internal sealed class ReferenceProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IReferenceProvider
{
	/// <inheritdoc/>
	public async Task<IReadOnlyList<ReferenceLocation>> GetReferencesAsync(ReferenceRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<LocationPayload>?, IReadOnlyList<ReferenceLocation>>(
					buildRequest: (textDocument, position, _) =>
						ServerRequest.Create(
							LspMethodNames.References,
							new ReferenceParams(textDocument, position, new ReferenceContextPayload(IncludeDeclaration: request.IncludeDeclaration)),
							LanguageServerClientExtensions.RequestReferencesAsync
						),

					parseResponse: (response, document) =>
						RequestedDocumentUriReplacer.Replace(
							locations: ReferenceResponseParser.Parse(
								response,
								context.Options.FileUriAuthority,
								document.BeginLocationPositions(context.PositionMapper, context.Options.DocumentIdentity.Comparer)
							),

							requestDocumentUri: request.DocumentUri,
							comparer: context.Options.DocumentIdentity.Comparer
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
