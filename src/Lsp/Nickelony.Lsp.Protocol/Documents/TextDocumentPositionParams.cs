using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a request that targets one position in a text document.</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="Position">The zero-based position in the document that the request targets.</param>
public readonly record struct TextDocumentPositionParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("position")] PositionPayload Position
);
