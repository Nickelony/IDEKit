using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Describes the trigger context of a <c>textDocument/inlineCompletion</c> request.</summary>
/// <param name="TriggerKind">Why the request was made.</param>
public readonly record struct InlineCompletionContextPayload([property: JsonPropertyName("triggerKind")] InlineCompletionTriggerKind TriggerKind);

/// <summary>The parameters of a <c>textDocument/inlineCompletion</c> request.</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="Position">The caret position the suggestion follows.</param>
/// <param name="Context">Why the request was made.</param>
public readonly record struct InlineCompletionParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("position")] PositionPayload Position,
	[property: JsonPropertyName("context")] InlineCompletionContextPayload Context
);
