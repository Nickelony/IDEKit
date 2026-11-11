using Nickelony.CodeKit.LanguageFeatures.InlayHints;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers inlay-hint requests with the language server's <c>textDocument/inlayHint</c> response, and resolves the tooltip of a listed hint
/// through <c>inlayHint/resolve</c>.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">The client, the options and the logger the requests need.</param>
/// <param name="requestRunner">The runner that sends the resolve request, which is not scoped to a document.</param>
internal sealed class InlayHintProvider(IDocumentRequestPipeline pipeline, ProviderContext context, RequestRunner requestRunner)
	: IInlayHintProvider,
		IInlayHintResolver
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<InlayHint>?> GetInlayHintsAsync(InlayHintRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the hints on show.
			request: new DocumentRequestDescriptor<IReadOnlyList<InlayHintPayload>?, IReadOnlyList<InlayHint>?>(
				buildRequest: (textDocument, _, document) =>
					ServerRequest.Create(
						LspMethodNames.InlayHint,
						new InlayHintParams(textDocument, ProtocolRangeConversion.ToProtocolRange(document.LineMap.GetPositionRange(request.Range))),
						LanguageServerClientExtensions.RequestInlayHintsAsync
					),

				parseResponse: (response, document) =>
					InlayHintResponseParser.Parse(
						response,
						document,
						owner: this,
						// The connection that is active as the pipeline hands over the response answered it, and the data of each hint means something only to it.
						connectionGeneration: context.Client?.ConnectionGeneration ?? 0
					),

				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsInlayHints
			),

			cancellationToken
		);
	}

	/// <inheritdoc/>
	public async Task<InlayHint> ResolveAsync(InlayHint hint, CancellationToken cancellationToken = default)
	{
		// The data of a hint means something to the server that listed it, on the connection that listed it, and to no other.
		if (
			hint.Tooltip is not null
			|| hint.Data is not InlayHintOffer offer
			|| !ReferenceEquals(offer.Owner, this)
			|| context.Client is not { } client
			|| !client.NegotiatedCapabilities.SupportsInlayHintResolve
			|| offer.ConnectionGeneration != client.ConnectionGeneration
		)
		{
			return hint;
		}

		return await ResolveRunner
			.RunAsync<InlayHintPayload, InlayHint>(
				requestRunner,
				request: ServerRequest.Create(LspMethodNames.InlayHintResolve, offer.Payload, LanguageServerClientExtensions.ResolveInlayHintAsync),
				unresolvedItem: hint,
				isListingConnectionActive: () => offer.ConnectionGeneration == client.ConnectionGeneration,
				// An answer without a tooltip gains the host nothing, so the hint the user pointed at stays as it was.
				adopt: resolved => InlayHintResponseParser.ParseResolved(resolved, hint, offer),

				logFailure: exception =>
					context.Logger.LogWarning(
						exception,
						"Failed to resolve a {DisplayName} inlay hint; falling back to the unresolved hint.",
						context.ProviderDisplayName
					),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
