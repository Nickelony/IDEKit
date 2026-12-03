using Nickelony.CodeKit.LanguageFeatures.InlineCompletions;
using Nickelony.CodeKit.Text;
using Nickelony.Lsp.Protocol;
using FeatureTriggerKind = Nickelony.CodeKit.LanguageFeatures.InlineCompletions.InlineCompletionTriggerKind;
using LspTriggerKind = Nickelony.Lsp.Protocol.InlineCompletionTriggerKind;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Answers inline completion requests with the language server's <c>textDocument/inlineCompletion</c> response.
/// </summary>
/// <param name="pipeline">The pipeline that sends the document-scoped request.</param>
/// <remarks>
/// A suggestion without insert text, and one whose range does not convert, is left out. The provider asks only a server
/// that advertises <c>inlineCompletionProvider</c>.
/// </remarks>
internal sealed class InlineCompletionProvider(IDocumentRequestPipeline pipeline) : IInlineCompletionProvider
{
	/// <inheritdoc/>
	public Task<IReadOnlyList<InlineCompletionItem>?> GetInlineCompletionsAsync(
		InlineCompletionRequest request,
		CancellationToken cancellationToken = default
	)
	{
		return pipeline.SendAsync(
			documentUri: request.DocumentUri,
			documentText: request.DocumentText,

			// The fallback is null, which a controller reads as no answer, so a timeout or an error response never removes the suggestion on show.
			request: new DocumentRequestDescriptor<InlineCompletionResponse?, IReadOnlyList<InlineCompletionItem>?>(
				buildRequest: (textDocument, position, _) =>
					ServerRequest.Create(
						LspMethodNames.InlineCompletion,
						new InlineCompletionParams(textDocument, position, new InlineCompletionContextPayload(ToTriggerKind(request.TriggerKind))),
						LanguageServerClientExtensions.RequestInlineCompletionAsync
					),

				parseResponse: static (response, document) => Parse(response, document),
				fallbackValue: null,
				supportsRequest: static client => client.NegotiatedCapabilities.SupportsInlineCompletions,
				offset: request.CaretOffset
			),

			cancellationToken
		);
	}

	private static LspTriggerKind ToTriggerKind(FeatureTriggerKind kind) =>
		kind == FeatureTriggerKind.Invoked ? LspTriggerKind.Invoked : LspTriggerKind.Automatic;

	// A response of JSON null says the server has nothing to suggest, which differs from no answer at all.
	private static List<InlineCompletionItem> Parse(InlineCompletionResponse? response, RequestedDocument document)
	{
		var items = new List<InlineCompletionItem>(response?.Items.Count ?? 0);

		foreach (InlineCompletionItemPayload payload in response?.Items ?? [])
		{
			if (payload.InsertText is not { Value.Length: > 0 } insertText)
				continue;

			TextRange? range = null;

			if (payload.Range is { } protocolRange)
			{
				if (!ProtocolRangeConversion.TryGetOffsetRange(protocolRange, document.LineMap, out TextRange offsets))
					continue;

				range = offsets;
			}

			items.Add(new InlineCompletionItem(insertText.Value, range) { IsSnippet = insertText.IsSnippet });
		}

		return items;
	}
}
