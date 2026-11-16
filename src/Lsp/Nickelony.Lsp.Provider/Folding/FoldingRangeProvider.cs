using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers folding-range requests with the language server's <c>textDocument/foldingRange</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
internal sealed class FoldingRangeProvider(IDocumentRequestPipeline pipeline) : IFoldingRangeProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<FoldingRange>?> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the folds on show.
			request: new DocumentRequestDescriptor<IReadOnlyList<FoldingRangePayload>?, IReadOnlyList<FoldingRange>?>(
				buildRequest: static (textDocument, _, _) =>
					ServerRequest.Create(
						LspMethodNames.FoldingRange,
						new FoldingRangeParams(textDocument),
						LanguageServerClientExtensions.RequestFoldingRangeAsync
					),

				parseResponse: static (response, document) => FoldingRangeResponseParser.Parse(response, document),
				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsFoldingRanges
			),

			cancellationToken
		);
	}
}
