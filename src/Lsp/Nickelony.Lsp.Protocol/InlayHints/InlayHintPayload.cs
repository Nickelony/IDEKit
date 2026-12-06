using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one inlay hint, as <c>textDocument/inlayHint</c> returns it and <c>inlayHint/resolve</c> completes it.
/// </summary>
/// <remarks>
/// <para>
/// Each member keeps what the server sent, so a hint that goes back in an <c>inlayHint/resolve</c>
/// request is the one the server produced. <see cref="Position"/> and <see cref="Label"/> stay nullable although LSP
/// marks them required, so a missing member does not fail deserialization of an entire response.
/// </para>
/// <para>
/// <see cref="Data"/> is an opaque detached clone that stays valid after its source document is disposed.
/// </para>
/// </remarks>
public sealed record InlayHintPayload
{
	/// <summary>The position the hint is shown at, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("position")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public PositionPayload? Position { get; init; }

	/// <summary>The label of the hint, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("label")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public InlayHintLabelPayload? Label { get; init; }

	/// <summary>The kind of the hint, or <see langword="null"/> when the server named none.</summary>
	/// <remarks>
	/// An unknown protocol value stays representable as an unnamed <see cref="InlayHintKind"/> value.
	/// </remarks>
	[JsonPropertyName("kind")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public InlayHintKind? Kind { get; init; }

	/// <summary>
	/// The edits that accepting the hint applies, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("textEdits")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<TextEditPayload>? TextEdits { get; init; }

	/// <summary>The tooltip of the hint, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("tooltip")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public MarkupContentPayload? Tooltip { get; init; }

	/// <summary>
	/// Whether the hint takes a space before it, or <see langword="null"/> when the server said nothing.
	/// </summary>
	[JsonPropertyName("paddingLeft")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? PaddingLeft { get; init; }

	/// <summary>
	/// Whether the hint takes a space after it, or <see langword="null"/> when the server said nothing.
	/// </summary>
	[JsonPropertyName("paddingRight")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? PaddingRight { get; init; }

	/// <summary>
	/// The opaque server state that <c>inlayHint/resolve</c> sends back, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("data")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(JsonElementJsonConverter))]
	public JsonElement? Data { get; init; }
}
