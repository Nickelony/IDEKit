using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one part of the label of an inlay hint.</summary>
/// <remarks>
/// <see cref="Value"/> stays nullable although LSP marks it required, so a missing member does not fail deserialization
/// of an entire response.
/// </remarks>
public sealed record InlayHintLabelPartPayload
{
	/// <summary>The text of the part, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("value")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Value { get; init; }

	/// <summary>The tooltip of the part, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("tooltip")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public MarkupContentPayload? Tooltip { get; init; }

	/// <summary>The place that the part stands for, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("location")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public LocationPayload? Location { get; init; }

	/// <summary>The command that the part runs, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("command")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CommandPayload? Command { get; init; }
}
