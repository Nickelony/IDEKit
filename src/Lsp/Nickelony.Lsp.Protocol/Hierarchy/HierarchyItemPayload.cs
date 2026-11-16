using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents one item of a call or type hierarchy, as the prepare requests return it and the expansion requests send
/// it back.
/// </summary>
/// <remarks>
/// <para>
/// Each member keeps what the server sent, so an item that goes back in an expansion request
/// is the one the server produced. The members stay nullable although LSP marks some required, so a missing member
/// does not fail deserialization of an entire response.
/// </para>
/// <para>
/// <see cref="Data"/> is an opaque detached clone that stays valid after its source document is disposed.
/// </para>
/// </remarks>
public sealed record HierarchyItemPayload
{
	/// <summary>The display name of the item.</summary>
	[JsonPropertyName("name")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Name { get; init; }

	/// <summary>The protocol symbol kind of the item.</summary>
	[JsonPropertyName("kind")]
	public SymbolKind Kind { get; init; }

	/// <summary>The tags of the item, such as deprecated.</summary>
	[JsonPropertyName("tags")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<SymbolTag>? Tags { get; init; }

	/// <summary>The short detail line shown beside the name, such as its signature or its container.</summary>
	[JsonPropertyName("detail")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Detail { get; init; }

	/// <summary>The URI of the document that declares the item.</summary>
	[JsonPropertyName("uri")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Uri { get; init; }

	/// <summary>
	/// The full range of the item in its document, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("range")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public RangePayload? Range { get; init; }

	/// <summary>
	/// The range of the name of the item, which lies inside <see cref="Range"/>,
	/// or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("selectionRange")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public RangePayload? SelectionRange { get; init; }

	/// <summary>
	/// The opaque server state that the expansion requests send back, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("data")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(JsonElementJsonConverter))]
	public JsonElement? Data { get; init; }
}
