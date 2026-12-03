using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <param name="TextDocument">The targeted document.</param>
/// <param name="Options">The formatting options to apply.</param>
public readonly record struct DocumentFormattingParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("options")] FormattingOptionsPayload Options
);
