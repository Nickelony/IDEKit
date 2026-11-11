using Nickelony.CodeKit.LanguageFeatures.CodeLenses;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers code-lens requests with the language server's <c>textDocument/codeLens</c> response, and resolves the text of a listed lens
/// through <c>codeLens/resolve</c>.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">The client, the options and the logger the requests need.</param>
/// <param name="requestRunner">The runner that sends the resolve request, which is not scoped to a document.</param>
internal sealed class CodeLensProvider(IDocumentRequestPipeline pipeline, ProviderContext context, RequestRunner requestRunner)
	: ICodeLensProvider,
		ICodeLensResolver
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<CodeLens>?> GetCodeLensesAsync(CodeLensRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the lenses on show.
			request: new DocumentRequestDescriptor<IReadOnlyList<CodeLensPayload>?, IReadOnlyList<CodeLens>?>(
				buildRequest: static (textDocument, _, _) =>
					ServerRequest.Create(LspMethodNames.CodeLens, new CodeLensParams(textDocument), LanguageServerClientExtensions.RequestCodeLensesAsync),

				parseResponse: (response, document) =>
					CodeLensResponseParser.Parse(
						response,
						document,
						owner: this,
						// The connection that is active as the pipeline hands over the response answered it, and the data of each lens means something only to it.
						connectionGeneration: context.Client?.ConnectionGeneration ?? 0,
						executableCommands: context.Client?.NegotiatedCapabilities.ExecuteCommands ?? []
					),

				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsCodeLenses
			),

			cancellationToken
		);
	}

	/// <inheritdoc/>
	public async Task<CodeLens> ResolveAsync(CodeLens lens, CancellationToken cancellationToken = default)
	{
		// The data of a lens means something to the server that listed it, on the connection that listed it, and to no other.
		if (
			lens.Title is not null
			|| lens.Data is not CodeLensOffer offer
			|| !ReferenceEquals(offer.Owner, this)
			|| context.Client is not { } client
			|| !client.NegotiatedCapabilities.SupportsCodeLensResolve
			|| offer.ConnectionGeneration != client.ConnectionGeneration
		)
		{
			return lens;
		}

		return await ResolveRunner
			.RunAsync<CodeLensPayload, CodeLens>(
				requestRunner,
				request: ServerRequest.Create(LspMethodNames.CodeLensResolve, offer.Payload, LanguageServerClientExtensions.ResolveCodeLensAsync),
				unresolvedItem: lens,
				isListingConnectionActive: () => offer.ConnectionGeneration == client.ConnectionGeneration,
				// An answer without text gains the host nothing, so the lens stays as it was.
				adopt: resolved => CodeLensResponseParser.ParseResolved(resolved, lens, offer, executableCommands: client.NegotiatedCapabilities.ExecuteCommands),

				logFailure: exception =>
					context.Logger.LogWarning(
						exception,
						"Failed to resolve a {DisplayName} code lens; falling back to the unresolved lens.",
						context.ProviderDisplayName
					),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
