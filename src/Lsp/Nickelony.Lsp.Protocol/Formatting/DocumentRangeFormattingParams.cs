using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the parameters of a <c>textDocument/rangeFormatting</c> request.</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="Range">The range to format.</param>
/// <param name="Options">The formatting options to apply.</param>
public readonly record struct DocumentRangeFormattingParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("range")] RangePayload Range,
	[property: JsonPropertyName("options")] FormattingOptionsPayload Options
);
