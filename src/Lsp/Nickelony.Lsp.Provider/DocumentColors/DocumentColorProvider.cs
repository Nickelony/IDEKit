using Nickelony.CodeKit.LanguageFeatures.DocumentColors;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers color requests with the language server's <c>textDocument/documentColor</c> response, and writes a color
/// back with its <c>textDocument/colorPresentation</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped requests.</param>
internal sealed class DocumentColorProvider(IDocumentRequestPipeline pipeline) : IDocumentColorProvider, IColorPresentationProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<DocumentColor>?> GetDocumentColorsAsync(DocumentColorRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the colors on show.
			request: new DocumentRequestDescriptor<IReadOnlyList<ColorInformationPayload>?, IReadOnlyList<DocumentColor>?>(
				buildRequest: static (textDocument, _, _) =>
					ServerRequest.Create(
						LspMethodNames.DocumentColor,
						new DocumentColorParams(textDocument),
						LanguageServerClientExtensions.RequestDocumentColorsAsync
					),

				parseResponse: static (response, document) => DocumentColorResponseParser.ParseColors(response, document),
				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsDocumentColors
			),

			cancellationToken
		);
	}

	/// <inheritdoc/>
	public async Task<IReadOnlyList<ColorPresentation>> GetColorPresentationsAsync(
		ColorPresentationRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<IReadOnlyList<ColorPresentationPayload>?, IReadOnlyList<ColorPresentation>>(
					buildRequest: (textDocument, _, document) =>
						ServerRequest.Create(
							LspMethodNames.ColorPresentation,

							new ColorPresentationParams(
								textDocument,
								DocumentColorResponseParser.ToPayload(request.Color),
								ProtocolRangeConversion.ToProtocolRange(document.LineMap.GetPositionRange(request.Range))
							),

							LanguageServerClientExtensions.RequestColorPresentationsAsync
						),

					parseResponse: (response, document) => DocumentColorResponseParser.ParsePresentations(response, document, request.Range),
					fallbackValue: [],
					supportsRequest: static client => client.NegotiatedCapabilities.SupportsDocumentColors
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
