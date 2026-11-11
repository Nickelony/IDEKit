using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>textDocument/inlayHint</c> request.</summary>
/// <param name="TextDocument">The document to list the hints of.</param>
/// <param name="Range">The range to list the hints of, which a client limits to the lines it shows.</param>
public readonly record struct InlayHintParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("range")] RangePayload Range
);
