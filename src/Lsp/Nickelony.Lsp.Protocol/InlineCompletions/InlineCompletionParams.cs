using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Names why a <c>textDocument/inlineCompletion</c> request was made, using the LSP
/// <c>InlineCompletionTriggerKind</c> mapping.
/// </summary>
/// <remarks>
/// The numeric values match the protocol values and are serialized as numbers.
/// </remarks>
public enum InlineCompletionTriggerKind
{
	/// <summary>The user asked for the completion explicitly.</summary>
	Invoked = 1,

	/// <summary>The client asked while the user typed.</summary>
	Automatic = 2,
}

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
