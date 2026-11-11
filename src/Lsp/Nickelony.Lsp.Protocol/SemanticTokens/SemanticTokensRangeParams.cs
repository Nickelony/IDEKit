using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the payload of <c>textDocument/semanticTokens/range</c>.</summary>
/// <param name="TextDocument">The document whose tokens are requested.</param>
/// <param name="Range">The range the server answers tokens for.</param>
public readonly record struct SemanticTokensRangeParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("range")] RangePayload Range
);
