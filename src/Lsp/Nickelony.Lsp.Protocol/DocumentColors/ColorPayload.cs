using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a color as the protocol writes it, with each channel between 0 and 1.</summary>
/// <param name="Red">The red channel, or <see langword="null"/> when the server sent none.</param>
/// <param name="Green">The green channel, or <see langword="null"/> when the server sent none.</param>
/// <param name="Blue">The blue channel, or <see langword="null"/> when the server sent none.</param>
/// <param name="Alpha">The alpha channel, or <see langword="null"/> when the server sent none.</param>
/// <remarks>
/// The channels stay nullable although LSP marks them required, so a missing member does not fail deserialization of an entire response.
/// Hosts treat a color with a <see langword="null"/> channel as unusable.
/// </remarks>
public readonly record struct ColorPayload(
	[property: JsonPropertyName("red")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Red,
	[property: JsonPropertyName("green")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Green,
	[property: JsonPropertyName("blue")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Blue,
	[property: JsonPropertyName("alpha")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] double? Alpha
);
