using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one way to write a color in a document, as <c>textDocument/colorPresentation</c> returns it.
/// </summary>
/// <remarks>
/// <see cref="Label"/> stays nullable although LSP marks it required, so a missing member does not fail deserialization
/// of an entire response.
/// </remarks>
public sealed record ColorPresentationPayload
{
	/// <summary>
	/// The text the user reads, which is also the replacement when the server sent no <see cref="TextEdit"/>.
	/// </summary>
	[JsonPropertyName("label")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Label { get; init; }

	/// <summary>
	/// The edit that writes the color, or <see langword="null"/> when the label replaces the range of the color.
	/// </summary>
	[JsonPropertyName("textEdit")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public TextEditPayload? TextEdit { get; init; }

	/// <summary>
	/// The edits that go with the presentation, such as an import, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("additionalTextEdits")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<TextEditPayload>? AdditionalTextEdits { get; init; }
}
