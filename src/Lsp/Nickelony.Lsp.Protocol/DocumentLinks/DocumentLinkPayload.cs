using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one link of a document, as <c>textDocument/documentLink</c> returns it and <c>documentLink/resolve</c>
/// completes it.
/// </summary>
/// <remarks>
/// <para>
/// Each member keeps what the server sent, so a link that goes back in a <c>documentLink/resolve</c> request
/// is the one the server produced. <see cref="Range"/> stays nullable although LSP marks it required, so a missing
/// member does not fail deserialization of an entire response.
/// </para>
/// <para>
/// <see cref="Data"/> is an opaque detached clone that stays valid after its source document is disposed.
/// </para>
/// </remarks>
public sealed record DocumentLinkPayload
{
	/// <summary>The range of the link in the document, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("range")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public RangePayload? Range { get; init; }

	/// <summary>
	/// The URI the link points to, or <see langword="null"/> when the server leaves it to <c>documentLink/resolve</c>.
	/// </summary>
	[JsonPropertyName("target")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Target { get; init; }

	/// <summary>The text that explains the link, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("tooltip")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Tooltip { get; init; }

	/// <summary>
	/// The opaque server state that <c>documentLink/resolve</c> sends back, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("data")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(JsonElementJsonConverter))]
	public JsonElement? Data { get; init; }
}
