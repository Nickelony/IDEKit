using Nickelony.CodeKit.LanguageFeatures.SignatureHelp;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers signature-help requests with the language server's <c>textDocument/signatureHelp</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
internal sealed class SignatureHelpProvider(IDocumentRequestPipeline pipeline) : ISignatureHelpProvider
{
	/// <inheritdoc/>
	public Task<SignatureHelpInformation?> GetSignatureHelpAsync(SignatureHelpRequest request, CancellationToken cancellationToken = default)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			request: new DocumentRequestDescriptor<SignatureHelpPayload?, SignatureHelpInformation?>(
				buildRequest: (textDocument, position, _) =>
					ServerRequest.Create(
						LspMethodNames.SignatureHelp,
						new SignatureHelpParams(textDocument, position, SignatureHelpContextConversion.ToProtocol(request.Context)),
						LanguageServerClientExtensions.RequestSignatureHelpAsync
					),

				parseResponse: static (response, _) => SignatureHelpResponseParser.Parse(response),
				fallbackValue: null,
				offset: request.CaretOffset
			),

			cancellationToken
		);
	}
}
