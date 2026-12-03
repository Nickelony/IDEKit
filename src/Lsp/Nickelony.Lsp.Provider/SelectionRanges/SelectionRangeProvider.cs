using Nickelony.CodeKit.LanguageFeatures.SelectionRanges;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers selection range requests with the language server's <c>textDocument/selectionRange</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// The chain ends at the first step that has no usable range, and a step that does not hold
/// the one before it or repeats it is left out, so each range of the answer holds the one before it.
/// </remarks>
internal sealed class SelectionRangeProvider(IDocumentRequestPipeline pipeline) : ISelectionRangeProvider
{
	/// <inheritdoc/>
	public async Task<IReadOnlyList<TextRange>> GetSelectionRangesAsync(SelectionRangeRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<SelectionRangePayload>?, IReadOnlyList<TextRange>>(
					buildRequest: static (textDocument, position, _) =>
						ServerRequest.Create(
							LspMethodNames.SelectionRange,
							new SelectionRangeParams(textDocument, [position]),
							LanguageServerClientExtensions.RequestSelectionRangeAsync
						),

					parseResponse: static (response, document) => Parse(response, document),
					fallbackValue: [],
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsSelectionRanges,
					offset: request.Offset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private static List<TextRange> Parse(IReadOnlyList<SelectionRangePayload>? response, RequestedDocument document)
	{
		var chain = new List<TextRange>();

		// One position was asked, so the first chain answers it.
		for (SelectionRangePayload? step = response is { Count: > 0 } ? response[0] : null; step is not null; step = step.Parent)
		{
			if (!ProtocolRangeConversion.TryGetOffsetRange(step.Range, document.LineMap, out TextRange range))
				break;

			if (chain.Count > 0 && (chain[^1] == range || range.Offset > chain[^1].Offset || range.EndOffset < chain[^1].EndOffset))
				continue;

			chain.Add(range);
		}

		return chain;
	}
}
