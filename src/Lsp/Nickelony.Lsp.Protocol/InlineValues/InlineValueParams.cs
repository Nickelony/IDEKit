using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>textDocument/inlineValue</c> request.</summary>
/// <param name="TextDocument">The document to list the values of.</param>
/// <param name="Range">The range to list the values of, which a client limits to the lines it shows.</param>
/// <param name="Context">The state of the debugger the values describe.</param>
public readonly record struct InlineValueParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("range")] RangePayload Range,
	[property: JsonPropertyName("context")] InlineValueContextPayload Context
);
