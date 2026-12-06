using Nickelony.CodeKit.LanguageFeatures.DocumentHighlights;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers document highlight requests with the language server's <c>textDocument/documentHighlight</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// An occurrence without a usable range is left out, and <see cref="DocumentHighlightKindConversion"/> maps its kind.
/// </remarks>
internal sealed class DocumentHighlightProvider(IDocumentRequestPipeline pipeline) : IDocumentHighlightProvider
{
	/// <inheritdoc/>
	public async Task<IReadOnlyList<DocumentHighlight>> GetDocumentHighlightsAsync(
		DocumentHighlightRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<DocumentHighlightPayload>?, IReadOnlyList<DocumentHighlight>>(
					buildRequest: static (textDocument, position, _) =>
						ServerRequest.Create(
							LspMethodNames.DocumentHighlight,
							new TextDocumentPositionParams(textDocument, position),
							LanguageServerClientExtensions.RequestDocumentHighlightAsync
						),

					parseResponse: static (response, document) => Parse(response, document),
					fallbackValue: [],
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsDocumentHighlights,
					offset: request.CaretOffset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static List<DocumentHighlight> Parse(IReadOnlyList<DocumentHighlightPayload>? response, RequestedDocument document)
	{
		if (response is null)
			return [];

		var highlights = new List<DocumentHighlight>(response.Count);

		foreach (DocumentHighlightPayload payload in response)
		{
			if (ProtocolRangeConversion.TryGetOffsetRange(payload.Range, document.LineMap, out TextRange offsets))
				highlights.Add(new DocumentHighlight(offsets, DocumentHighlightKindConversion.FromProtocol(payload.Kind)));
		}

		return highlights;
	}
}
