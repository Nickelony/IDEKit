using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers rename requests with the language server's <c>textDocument/rename</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="context">
/// The provider context: its options decide whether two edited URIs are one document, its logger records a workspace edit the parser had to drop,
/// and its tracked documents map the version the server states for a document to the host's version of that text.
/// </param>
internal sealed class RenameProvider(IDocumentRequestPipeline pipeline, ProviderContext context) : IRenameProvider
{
	/// <inheritdoc/>
	public async Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(request.NewName))
			return null;

		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<WorkspaceEditPayload?, WorkspaceEdit?>(
					method: LspMethodNames.Rename,
					buildParameters: (textDocument, position, _) => new RenameParams(textDocument, position, request.NewName),

					parseResponse: (response, document) =>
						RequestedDocumentUriReplacer.Replace(
							edit: WorkspaceEditParser.Parse(
								response,
								documentIdentity: context.Options.DocumentIdentity,
								logger: context.Logger,
								hostVersionOf: context.Documents.GetHostVersion,
								isTracked: context.Documents.IsTracked,
								authority: context.Options.FileUriAuthority,
								maxLoggedTextCharacters: context.Options.ServerOutput.MaxLoggedTextCharacters
							),

							requestDocumentUri: request.DocumentUri,
							comparer: context.Options.DocumentIdentity.Comparer
						),

					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsRename,
					offset: request.SymbolOffset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
