using Nickelony.CodeKit.LanguageFeatures.Folding;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers folding-range requests with the language server's <c>textDocument/foldingRange</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
internal sealed class FoldingRangeProvider(IDocumentRequestPipeline pipeline) : IFoldingRangeProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<FoldingRange>> GetFoldingRangesAsync(FoldingRangeRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			filePath: request.DocumentId,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<FoldingRangePayload[]?, IReadOnlyList<FoldingRange>>(
				method: LspMethodNames.FoldingRange,
				buildParameters: static (textDocument, _) => new FoldingRangeParams(textDocument),
				parseResponse: static (response, _) => FoldingRangeResponseParser.Parse(response),
				fallbackValue: [],
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsFoldingRange
			),

			cancellationToken
		);
	}
}
