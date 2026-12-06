using System.Text.Json;
using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a single typed completion item returned by a language server.</summary>
public sealed record CompletionItemPayload
{
	/// <summary>
	/// The display label shown for the completion item, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("label")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Label { get; init; }

	/// <summary>The additional label details the server sent, or <see langword="null"/> when it sent none.</summary>
	[JsonPropertyName("labelDetails")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CompletionItemLabelDetailsPayload? LabelDetails { get; init; }

	/// <summary>The typed protocol completion-item kind, or <see langword="null"/> when the server sent none.</summary>
	/// <remarks>
	/// An unknown protocol value stays representable as an unnamed <see cref="CompletionItemKind"/> value.
	/// </remarks>
	[JsonPropertyName("kind")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CompletionItemKind? Kind { get; init; }

	/// <summary>The detail text shown beside the label, or <see langword="null"/> when the server sent none.</summary>
	[JsonPropertyName("detail")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Detail { get; init; }

	/// <summary>The optional documentation of the completion item.</summary>
	/// <remarks>
	/// A bare string reads as plain text, and the payload writes back as <c>MarkupContent</c>;
	/// see <see cref="MarkupContentPayload"/>.
	/// </remarks>
	[JsonPropertyName("documentation")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public MarkupContentPayload? Documentation { get; init; }

	/// <summary>The insert text the server sent, or <see langword="null"/> when it sent none.</summary>
	/// <remarks>
	/// A commit inserts <see cref="TextEdit"/> when it is set, else <see cref="InsertText"/>, else <see cref="Label"/>.
	/// </remarks>
	[JsonPropertyName("insertText")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? InsertText { get; init; }

	/// <summary>The typed protocol insert-text format, or <see langword="null"/> when the server sent none.</summary>
	/// <remarks>
	/// An unknown protocol value stays representable as an unnamed <see cref="InsertTextFormat"/> value.
	/// </remarks>
	[JsonPropertyName("insertTextFormat")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public InsertTextFormat? InsertTextFormat { get; init; }

	/// <summary>
	/// The typed protocol insert-text mode, or <see langword="null"/> when neither the item nor the list defaults
	/// carry one.
	/// </summary>
	/// <remarks>
	/// An unknown protocol value stays representable as an unnamed <see cref="InsertTextMode"/> value.
	/// </remarks>
	[JsonPropertyName("insertTextMode")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public InsertTextMode? InsertTextMode { get; init; }

	/// <summary>
	/// The filter text used for completion matching, or <see langword="null"/> when the server sent none, in which case
	/// the label matches.
	/// </summary>
	[JsonPropertyName("filterText")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? FilterText { get; init; }

	/// <summary>
	/// The protocol sort text that orders the item relative to other items, or <see langword="null"/> when the server
	/// sent none, in which case the label orders it.
	/// </summary>
	[JsonPropertyName("sortText")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? SortText { get; init; }

	/// <summary>
	/// Whether the client preselects the item when the list is shown; <see langword="null"/> when the server omitted
	/// the <c>preselect</c> field.
	/// </summary>
	[JsonPropertyName("preselect")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? Preselect { get; init; }

	/// <summary>
	/// The additional annotations the server attached to the item, or <see langword="null"/> when the server sent none.
	/// </summary>
	/// <remarks>
	/// Unknown protocol values stay representable as unnamed <see cref="CompletionItemTag"/> values;
	/// a host that does not recognize a tag ignores it.
	/// </remarks>
	[JsonPropertyName("tags")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<CompletionItemTag>? Tags { get; init; }

	/// <summary>
	/// The characters that, when typed, accept the item, or <see langword="null"/> when the server sent none.
	/// </summary>
	/// <remarks>
	/// Entries are compared verbatim by a commit path; protocol-conforming servers send single-character entries
	/// and non-conforming entries are preserved as supplied. The items of one completion list that take the list
	/// default share one read-only list.
	/// </remarks>
	[JsonPropertyName("commitCharacters")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<string>? CommitCharacters { get; init; }

	/// <summary>
	/// The text edit applied when the completion item is committed, or <see langword="null"/> when neither the item nor
	/// the list defaults carry one.
	/// </summary>
	/// <remarks>
	/// A commit inserts <see cref="TextEdit"/> when it is set, else <see cref="InsertText"/>, else <see cref="Label"/>.
	/// Reading a completion list can fill this member from the <c>editRange</c> of the list defaults, with the
	/// <c>textEditText</c> of the item or its label as the new text, as <see cref="CompletionResponse"/> describes,
	/// so the member can hold an edit that the server never sent as <c>textEdit</c>.
	/// </remarks>
	[JsonPropertyName("textEdit")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CompletionTextEditPayload? TextEdit { get; init; }

	/// <summary>
	/// The secondary edits applied together with the item's commit, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	/// <remarks>
	/// Mirrors the protocol's <c>additionalTextEdits</c> array, such as an import insertion that belongs
	/// to an auto-import completion. Every entry carries its own replacement text; a commit path applies the entries
	/// together with the primary edit.
	/// </remarks>
	[JsonPropertyName("additionalTextEdits")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public IReadOnlyList<TextEditPayload>? AdditionalTextEdits { get; init; }

	/// <summary>
	/// The command the client runs after it inserts the item, or <see langword="null"/> when the server sent none.
	/// </summary>
	/// <remarks>
	/// A server may attach the command to the resolved item only, so a client reads
	/// it after <c>completionItem/resolve</c>.
	/// </remarks>
	[JsonPropertyName("command")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CommandPayload? Command { get; init; }

	/// <summary>
	/// The opaque server state that <c>completionItem/resolve</c> sends back, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	/// <remarks>
	/// The element is an independent clone that stays valid after the response document is disposed. An item that carries
	/// none takes the <c>data</c> of the <c>itemDefaults</c> of its list.
	/// </remarks>
	[JsonPropertyName("data")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(JsonElementJsonConverter))]
	public JsonElement? Data { get; init; }

	/// <summary>Protocol fields this type does not model explicitly.</summary>
	/// <remarks>
	/// They round-trip, so what a server sends beyond the modeled members reaches <c>completionItem/resolve</c> unchanged.
	/// </remarks>
	[JsonExtensionData]
	public IDictionary<string, JsonElement>? ExtensionData { get; init; }

	/// <summary>
	/// Whether the item is deprecated, by its Deprecated tag or by the older deprecated member a server may still send.
	/// </summary>
	/// <remarks>
	/// The item is deprecated when the <c>tags</c> array carries <see cref="CompletionItemTag.Deprecated"/>,
	/// or when an unmodeled <c>deprecated</c> member is <see langword="true"/>.
	/// </remarks>
	[JsonIgnore]
	public bool IsDeprecated => Tags?.Contains(CompletionItemTag.Deprecated) == true || UnmodeledDeprecated == true;

	private bool? UnmodeledDeprecated =>
		ExtensionData is { } data
		&& data.TryGetValue("deprecated", out JsonElement value)
		&& value.ValueKind is JsonValueKind.True or JsonValueKind.False
			? value.GetBoolean()
			: null;
}
