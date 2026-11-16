using Nickelony.CodeKit.LanguageFeatures.InlineValues;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers inline value requests with the language server's <c>textDocument/inlineValue</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
internal sealed class InlineValueProvider(IDocumentRequestPipeline pipeline) : IInlineValueProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<InlineValue>?> GetInlineValuesAsync(InlineValueRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the values on show.
			request: new DocumentRequestDescriptor<IReadOnlyList<InlineValuePayload>?, IReadOnlyList<InlineValue>?>(
				buildRequest: (textDocument, _, document) =>
					ServerRequest.Create(
						LspMethodNames.InlineValue,

						new InlineValueParams(
							textDocument,
							ProtocolRangeConversion.ToProtocolRange(document.LineMap.GetPositionRange(request.Range)),

							new InlineValueContextPayload(
								request.Context.FrameId,
								ProtocolRangeConversion.ToProtocolRange(document.LineMap.GetPositionRange(request.Context.StoppedLocation))
							)
						),

						LanguageServerClientExtensions.RequestInlineValueAsync
					),

				parseResponse: (response, document) => InlineValueResponseParser.Parse(response, document, request.DocumentText),
				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsInlineValues
			),

			cancellationToken
		);
	}
}
