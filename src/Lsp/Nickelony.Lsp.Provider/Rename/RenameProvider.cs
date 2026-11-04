using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.CodeKit.LanguageFeatures.Rename;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers rename requests with the language server's <c>textDocument/rename</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="options">The provider tunables, whose path comparison decides whether two edited paths are one document.</param>
/// <param name="logger">The logger that records a workspace edit the parser had to drop.</param>
/// <param name="hostVersionOf">
/// Maps a document path and the version the server states for it to the host's version of that text, or <see langword="null"/> for edits that
/// state no version.
/// </param>
internal sealed class RenameProvider(
	IDocumentRequestPipeline pipeline,
	LanguageServerFeatureProviderOptions options,
	ILogger logger,
	Func<string, int, long?>? hostVersionOf = null
) : IRenameProvider
{
	/// <inheritdoc/>
	public async Task<WorkspaceEdit?> GetRenameEditsAsync(RenameRequest request, CancellationToken cancellationToken = default)
	{
		if (string.IsNullOrWhiteSpace(request.NewName))
			return null;

		return await pipeline
			.SendAsync(
				filePath: request.DocumentId,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<WorkspaceEditPayload?, WorkspaceEdit?>(
					method: LspMethodNames.Rename,
					buildParameters: (textDocument, position) => new RenameParams(textDocument, position, request.NewName),

					parseResponse: (response, document) =>
						RequestedDocumentNormalizer.Normalize(
							edit: WorkspaceEditParser.Parse(response, options.PathComparison, logger, hostVersionOf, options.FileUriAuthority, options.ServerOutput.MaxLoggedTextCharacters),
							requestDocumentId: request.DocumentId,
							requestFilePath: document.NormalizedFilePath,
							pathComparison: options.PathComparison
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
