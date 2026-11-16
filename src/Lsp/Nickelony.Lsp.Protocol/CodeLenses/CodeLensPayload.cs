using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one code lens, as <c>textDocument/codeLens</c> returns it and <c>codeLens/resolve</c> completes it.
/// </summary>
/// <remarks>
/// <para>
/// Each member keeps what the server sent, so a lens that goes back in a <c>codeLens/resolve</c> request
/// is the one the server produced. <see cref="Range"/> stays nullable although LSP marks it required, so a missing
/// member does not fail deserialization of an entire response.
/// </para>
/// <para>
/// <see cref="Data"/> is an opaque detached clone that stays valid after its source document is disposed.
/// </para>
/// </remarks>
public sealed record CodeLensPayload
{
	/// <summary>The range of the lens in the document, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("range")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public RangePayload? Range { get; init; }

	/// <summary>
	/// The command the lens runs, or <see langword="null"/> when the server leaves it to <c>codeLens/resolve</c>.
	/// </summary>
	[JsonPropertyName("command")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CommandPayload? Command { get; init; }

	/// <summary>
	/// The opaque server state that <c>codeLens/resolve</c> sends back, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("data")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(JsonElementJsonConverter))]
	public JsonElement? Data { get; init; }
}
