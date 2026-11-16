using Nickelony.CodeKit.LanguageFeatures.DocumentLinks;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers document-link requests with the language server's <c>textDocument/documentLink</c> response,
/// and resolves the target of a listed link through <c>documentLink/resolve</c>.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">The client, the options and the logger the requests need.</param>
/// <param name="requestRunner">The runner that sends the resolve request, which is not scoped to a document.</param>
internal sealed class DocumentLinkProvider(IDocumentRequestPipeline pipeline, ProviderContext context, RequestRunner requestRunner)
	: IDocumentLinkProvider,
		IDocumentLinkResolver
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<DocumentLink>?> GetDocumentLinksAsync(DocumentLinkRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the links on show.
			request: new DocumentRequestDescriptor<IReadOnlyList<DocumentLinkPayload>?, IReadOnlyList<DocumentLink>?>(
				buildRequest: static (textDocument, _, _) =>
					ServerRequest.Create(
						LspMethodNames.DocumentLink,
						new DocumentLinkParams(textDocument),
						LanguageServerClientExtensions.RequestDocumentLinkAsync
					),

				parseResponse: (response, document) =>
					DocumentLinkResponseParser.Parse(
						response,
						document,
						owner: this,
						// The connection that is active as the pipeline hands over the response answered it, and the data of each link means something only to it.
						connectionGeneration: context.Client?.ConnectionGeneration ?? 0,
						logger: context.Logger,
						authority: context.Options.FileUriAuthority,
						maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters
					),

				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsDocumentLinks
			),

			cancellationToken
		);
	}

	/// <inheritdoc/>
	public async Task<DocumentLink> ResolveAsync(DocumentLink link, CancellationToken cancellationToken = default)
	{
		// The data of a link means something to the server that listed it, on the connection that listed it, and to no other.
		if (
			link.Target is not null
			|| link.Data is not DocumentLinkOffer offer
			|| !ReferenceEquals(offer.Owner, this)
			|| context.Client is not { } client
			|| !client.NegotiatedCapabilities.SupportsDocumentLinkResolve
			|| offer.ConnectionGeneration != client.ConnectionGeneration
		)
		{
			return link;
		}

		return await ResolveRunner
			.RunAsync<DocumentLinkPayload, DocumentLink>(
				requestRunner,

				request: ServerRequest.Create(
					LspMethodNames.DocumentLinkResolve,
					offer.Payload,
					LanguageServerClientExtensions.ResolveDocumentLinkAsync
				),

				unresolvedItem: link,
				isListingConnectionActive: () => offer.ConnectionGeneration == client.ConnectionGeneration,

				// An answer without a target gains the host nothing, so the link the user chose stays as it was.
				adopt: resolved =>
					DocumentLinkResponseParser.ParseResolved(
						resolved,
						link,
						offer,
						logger: context.Logger,
						authority: context.Options.FileUriAuthority,
						maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters
					),

				logFailure: exception =>
					context.Logger.LogWarning(
						exception,
						"Failed to resolve a {DisplayName} document link; falling back to the unresolved link.",
						context.ProviderDisplayName
					),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
