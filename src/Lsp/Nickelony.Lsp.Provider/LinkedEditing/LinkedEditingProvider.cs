using Nickelony.CodeKit.LanguageFeatures.LinkedEditing;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers linked editing requests with the language server's <c>textDocument/linkedEditingRange</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// An answer that holds a range without a usable position, or fewer than two ranges, links nothing, so the provider
/// answers <see langword="null"/> for it. A word pattern that is blank counts as none.
/// </remarks>
internal sealed class LinkedEditingProvider(IDocumentRequestPipeline pipeline) : ILinkedEditingRangeProvider
{
	/// <inheritdoc/>
	public Task<LinkedEditingRanges?> GetLinkedEditingRangesAsync(LinkedEditingRangeRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<LinkedEditingRangesResponse?, LinkedEditingRanges?>(
				buildRequest: static (textDocument, position, _) =>
					ServerRequest.Create(
						LspMethodNames.LinkedEditingRange,
						new TextDocumentPositionParams(textDocument, position),
						LanguageServerClientExtensions.RequestLinkedEditingRangeAsync
					),

				parseResponse: static (response, document) => Parse(response, document),
				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsLinkedEditing,
				offset: request.CaretOffset
			),

			cancellationToken
		);
	}

	private static LinkedEditingRanges? Parse(LinkedEditingRangesResponse? response, RequestedDocument document)
	{
		if (response?.Ranges is not { Count: >= 2 } payloads)
			return null;

		var ranges = new List<TextRange>(payloads.Count);

		foreach (RangePayload payload in payloads)
		{
			// A set with a range that cannot be placed would edit the wrong text, so the whole answer links nothing.
			if (!ProtocolRangeConversion.TryGetOffsetRange(payload, document.LineMap, out TextRange range))
				return null;

			ranges.Add(range);
		}

		return new LinkedEditingRanges(ranges, response.WordPattern);
	}
}
