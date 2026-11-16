using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the formatting options sent with a document-formatting request.</summary>
/// <param name="TabSize">The indentation size in columns.</param>
/// <param name="InsertSpaces">Whether indentation should use spaces instead of tabs.</param>
/// <remarks>
/// Carries <c>tabSize</c> and <c>insertSpaces</c>, and the optional <c>trimTrailingWhitespace</c>,
/// <c>insertFinalNewline</c> and <c>trimFinalNewlines</c> options, which the payload leaves out of the request
/// when they are <see langword="null"/>. The payload applies no formatting defaults, and it does not model
/// the free-form keys that a server may define.
/// </remarks>
public readonly record struct FormattingOptionsPayload(
	[property: JsonPropertyName("tabSize")] int TabSize,
	[property: JsonPropertyName("insertSpaces")] bool InsertSpaces
)
{
	/// <summary>
	/// Whether the server trims trailing whitespace on each line, or <see langword="null"/> to leave the option out.
	/// </summary>
	[JsonPropertyName("trimTrailingWhitespace")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? TrimTrailingWhitespace { get; init; }

	/// <summary>
	/// Whether the server inserts a final newline at the end of the file, or <see langword="null"/> to leave
	/// the option out.
	/// </summary>
	[JsonPropertyName("insertFinalNewline")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? InsertFinalNewline { get; init; }

	/// <summary>
	/// Whether the server trims all newlines after the final newline, or <see langword="null"/> to leave
	/// the option out.
	/// </summary>
	[JsonPropertyName("trimFinalNewlines")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public bool? TrimFinalNewlines { get; init; }
}

/// <param name="TextDocument">The targeted document.</param>
/// <param name="Options">The formatting options to apply.</param>
public readonly record struct DocumentFormattingParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,
	[property: JsonPropertyName("options")] FormattingOptionsPayload Options
);
