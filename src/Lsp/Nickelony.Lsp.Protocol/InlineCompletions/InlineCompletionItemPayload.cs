using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents one suggestion of a <c>textDocument/inlineCompletion</c> response.</summary>
/// <remarks>
/// Each member keeps what the server sent. <see cref="InsertText"/> stays nullable although LSP marks it required,
/// so a missing member does not fail deserialization of an entire response.
/// </remarks>
public sealed record InlineCompletionItemPayload
{
	/// <summary>
	/// The text to insert, as a plain string or as a snippet, or <see langword="null"/> when the server sent none.
	/// </summary>
	[JsonPropertyName("insertText")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	[JsonConverter(typeof(InlineCompletionInsertTextJsonConverter))]
	public InlineCompletionInsertTextPayload? InsertText { get; init; }

	/// <summary>
	/// The text that a client matches against the text before the caret, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("filterText")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? FilterText { get; init; }

	/// <summary>The range the suggestion replaces, or <see langword="null"/> when it inserts at the caret.</summary>
	[JsonPropertyName("range")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public RangePayload? Range { get; init; }

	/// <summary>
	/// The command the client runs after it inserts the suggestion, or <see langword="null"/> when the server
	/// sent none.
	/// </summary>
	[JsonPropertyName("command")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public CommandPayload? Command { get; init; }
}
