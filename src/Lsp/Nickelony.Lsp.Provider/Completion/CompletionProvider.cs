using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers completion requests with the language server's <c>textDocument/completion</c> response, and gives each item
/// that the server can complete the callback that resolves it on demand.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <param name="resolver">The collaborator that creates the resolve callback of each listed item.</param>
internal sealed class CompletionProvider(IDocumentRequestPipeline pipeline, CompletionItemResolver resolver) : ICompletionProvider
{
	/// <inheritdoc/>
	public async Task<IReadOnlyList<CompletionItem>> GetCompletionItemsAsync(CompletionRequest request, CancellationToken cancellationToken = default)
	{
		return await pipeline
			.SendAsync(
				documentUri: request.DocumentUri,
				documentText: request.DocumentText,

				request: new DocumentRequestDescriptor<CompletionResponse?, IReadOnlyList<CompletionItem>>(
					buildRequest: (textDocument, protocolPosition, _) =>
						ServerRequest.Create(
							LspMethodNames.Completion,
							new CompletionParams(textDocument, protocolPosition, CompletionContextConversion.ToProtocol(request.Context)),
							LanguageServerClientExtensions.RequestCompletionAsync
						),

					parseResponse: (response, document) =>
					{
						IReadOnlyList<CompletionItemPayload> itemPayloads = response?.Items ?? [];

						if (itemPayloads.Count == 0)
							return [];

						return CompletionResponseParser.Parse(
							itemPayloads,
							lineMap: document.LineMap,

							resolveFactory: resolver.CreateFactory(
								documentUri: document.DocumentUri,
								content: request.DocumentText,
								lineMap: document.LineMap
							),

							commands: resolver.CreateCommandReader()
						);
					},

					fallbackValue: [],
					offset: request.CaretOffset
				),

				cancellationToken
			)
			.ConfigureAwait(false);
	}
}
