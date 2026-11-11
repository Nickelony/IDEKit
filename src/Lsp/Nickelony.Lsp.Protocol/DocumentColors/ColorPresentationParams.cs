using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>The parameters of a <c>textDocument/colorPresentation</c> request.</summary>
/// <param name="TextDocument">The document the color belongs to.</param>
/// <param name="Color">The color to present, which is the color the server listed or the one a picker chose.</param>
/// <param name="Range">The range of the text that stands for the color in the document.</param>
public readonly record struct ColorPresentationParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("color")] ColorPayload Color,
	[property: JsonPropertyName("range")] RangePayload Range
);
