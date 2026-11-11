using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers formatting requests with the language server's <c>textDocument/formatting</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// The edit names the document by the request's identifier, as the host named it, so a planner that matches it ordinally finds it.
/// </remarks>
internal sealed class FormattingProvider(IDocumentRequestPipeline pipeline) : IFormattingProvider
{
	/// <inheritdoc/>
	public async Task<WorkspaceEdit?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, WorkspaceEdit?>(
					buildRequest: (textDocument, _, _) =>
						ServerRequest.Create(
							LspMethodNames.Formatting,

							new DocumentFormattingParams(
								textDocument,

								new FormattingOptionsPayload(request.Options.TabSize, request.Options.InsertSpaces)
								{
									TrimTrailingWhitespace = request.Options.TrimTrailingWhitespace,
									InsertFinalNewline = request.Options.InsertFinalNewline,
									TrimFinalNewlines = request.Options.TrimFinalNewlines,
								}
							),

							LanguageServerClientExtensions.RequestFormattingAsync
						),

					parseResponse: (response, document) =>
					{
						IReadOnlyList<TextEdit> textEdits = WorkspaceEditParser.ParseTextEdits(response, request.DocumentUri, document.Positions);
						return textEdits.Count == 0 ? null : new WorkspaceEdit([new TextDocumentEdit(request.DocumentUri, textEdits)]);
					},

					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsFormatting
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
