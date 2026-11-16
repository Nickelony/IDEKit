using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one color of a document, as <c>textDocument/documentColor</c> returns it.</summary>
/// <param name="Range">
/// The range of the text that stands for the color, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="Color">The color the text stands for, or <see langword="null"/> when the server sent none.</param>
/// <remarks>
/// The members stay nullable although LSP marks them required, so a missing member does not fail deserialization
/// of an entire response. Hosts treat an entry with a <see langword="null"/> member as unusable.
/// </remarks>
public readonly record struct ColorInformationPayload(
	[property: JsonPropertyName("range")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] RangePayload? Range,
	[property: JsonPropertyName("color")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] ColorPayload? Color
);
