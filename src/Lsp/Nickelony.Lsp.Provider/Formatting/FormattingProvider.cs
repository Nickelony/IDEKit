using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers formatting requests with the language server's <c>textDocument/formatting</c>,
/// <c>textDocument/rangeFormatting</c> and <c>textDocument/onTypeFormatting</c> responses.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// The edit names the document by the request's identifier, as the host named it, so a planner that matches
/// it ordinally finds it.
/// </remarks>
internal sealed class FormattingProvider(IDocumentRequestPipeline pipeline) : IFormattingProvider, IRangeFormattingProvider, IOnTypeFormattingProvider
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
							new DocumentFormattingParams(textDocument, ToPayload(request.Options)),
							LanguageServerClientExtensions.RequestFormattingAsync
						),

					parseResponse: (response, document) => ToWorkspaceEdit(response, request.DocumentUri, document),
					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsFormatting
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkspaceEdit?> GetRangeFormattingEditsAsync(RangeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, WorkspaceEdit?>(
					buildRequest: (textDocument, _, document) =>
						ServerRequest.Create(
							LspMethodNames.RangeFormatting,

							new DocumentRangeFormattingParams(
								textDocument,
								ProtocolRangeConversion.ToProtocolRange(document.LineMap.GetPositionRange(request.Range)),
								ToPayload(request.Options)
							),

							LanguageServerClientExtensions.RequestRangeFormattingAsync
						),

					parseResponse: (response, document) => ToWorkspaceEdit(response, request.DocumentUri, document),
					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsRangeFormatting
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<WorkspaceEdit?> GetOnTypeFormattingEditsAsync(OnTypeFormattingRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, WorkspaceEdit?>(
					buildRequest: (textDocument, position, _) =>
						ServerRequest.Create(
							LspMethodNames.OnTypeFormatting,

							new DocumentOnTypeFormattingParams(
								textDocument,
								position,
								TriggerCharacter: request.TriggerCharacter.ToString(),
								Options: ToPayload(request.Options)
							),

							LanguageServerClientExtensions.RequestOnTypeFormattingAsync
						),

					parseResponse: (response, document) => ToWorkspaceEdit(response, request.DocumentUri, document),
					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsOnTypeFormatting,
					offset: request.CaretOffset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static FormattingOptionsPayload ToPayload(FormattingOptions options)
	{
		return new FormattingOptionsPayload(options.TabSize, options.InsertSpaces)
		{
			TrimTrailingWhitespace = options.TrimTrailingWhitespace,
			InsertFinalNewline = options.InsertFinalNewline,
			TrimFinalNewlines = options.TrimFinalNewlines,
		};
	}

	private static WorkspaceEdit? ToWorkspaceEdit(IReadOnlyList<TextEditPayload>? response, DocumentUri documentUri, RequestedDocument document)
	{
		IReadOnlyList<TextEdit> textEdits = WorkspaceEditParser.ParseTextEdits(response, documentUri, document.Positions);
		return textEdits.Count == 0 ? null : new WorkspaceEdit([new TextDocumentEdit(documentUri, textEdits)]);
	}
}
