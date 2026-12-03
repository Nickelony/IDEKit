using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the parameters of a <c>textDocument/onTypeFormatting</c> request.</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="Position">The position of the caret after the typed character.</param>
/// <param name="TriggerCharacter">
/// The typed character that triggered the request, which the wire names <c>ch</c>.
/// </param>
/// <param name="Options">The formatting options to apply.</param>
public readonly record struct DocumentOnTypeFormattingParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("position")] PositionPayload Position,
	[property: JsonPropertyName("ch")] string TriggerCharacter,
	[property: JsonPropertyName("options")] FormattingOptionsPayload Options
);
