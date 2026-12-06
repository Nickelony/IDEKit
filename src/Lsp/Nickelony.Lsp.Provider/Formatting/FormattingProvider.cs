using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers formatting requests with the language server's <c>textDocument/formatting</c>,
/// <c>textDocument/rangeFormatting</c> and <c>textDocument/onTypeFormatting</c> responses.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// A formatting answer addresses the document of its request, so the provider answers the list of edits and no
/// document identifier. A server that answers no edit, a server without the request and a request that gets
/// no answer are <see langword="null"/>, and a server that answers an empty list needs no change.
/// </remarks>
internal sealed class FormattingProvider(IDocumentRequestPipeline pipeline) : IFormattingProvider, IRangeFormattingProvider, IOnTypeFormattingProvider
{
	/// <inheritdoc/>
	public async Task<IReadOnlyList<TextEdit>?> GetFormattingEditsAsync(FormattingRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, IReadOnlyList<TextEdit>?>(
					buildRequest: (textDocument, _, _) =>
						ServerRequest.Create(
							LspMethodNames.Formatting,
							new DocumentFormattingParams(textDocument, ToPayload(request.Options)),
							LanguageServerClientExtensions.RequestFormattingAsync
						),

					parseResponse: (response, document) => WorkspaceEditParser.ParseTextEdits(response, request.DocumentUri, document.Positions),
					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsFormatting
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<TextEdit>?> GetRangeFormattingEditsAsync(
		RangeFormattingRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, IReadOnlyList<TextEdit>?>(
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

					parseResponse: (response, document) => WorkspaceEditParser.ParseTextEdits(response, request.DocumentUri, document.Positions),
					fallbackValue: null,
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsRangeFormatting
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<TextEdit>?> GetOnTypeFormattingEditsAsync(
		OnTypeFormattingRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<TextEditPayload>?, IReadOnlyList<TextEdit>?>(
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

					parseResponse: (response, document) => WorkspaceEditParser.ParseTextEdits(response, request.DocumentUri, document.Positions),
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
}
