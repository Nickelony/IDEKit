using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Answers hover requests with the language server's <c>textDocument/hover</c> response.</summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
internal sealed class HoverProvider(IDocumentRequestPipeline pipeline) : IHoverProvider
{
	/// <inheritdoc/>
	public Task<HoverInformation?> GetHoverAsync(HoverRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<HoverResponse?, HoverInformation?>(
				buildRequest: static (textDocument, position, _) =>
					ServerRequest.Create(
						LspMethodNames.Hover,
						new TextDocumentPositionParams(textDocument, position),
						LanguageServerClientExtensions.RequestHoverAsync
					),

				parseResponse: static (response, document) => HoverResponseParser.Parse(response, document.LineMap),
				fallbackValue: null,
				offset: request.HoveredOffset
			),

			cancellationToken
		);
	}
}
