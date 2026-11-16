using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a pull-diagnostics request payload (<c>textDocument/diagnostic</c>).</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="PreviousResultId">
/// The <c>resultId</c> the previous report for this document carried,
/// or <see langword="null"/> when no previous report exists. A server that still recognizes the id may answer
/// with an unchanged report instead of resending every diagnostic; a server that does not recognize it answers
/// with a full report.
/// </param>
public readonly record struct DocumentDiagnosticParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,

	[property: JsonPropertyName("previousResultId")]
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		string? PreviousResultId = null
)
{
	/// <summary>
	/// The identifier of the diagnostic source to pull, or <see langword="null"/> to pull the source that states
	/// no identifier.
	/// </summary>
	/// <remarks>
	/// A server that registers several pull sources answers each request with the diagnostics of the source
	/// the identifier names, so the <see cref="PreviousResultId"/> of a request is the id that the same identifier's
	/// last report carried.
	/// </remarks>
	[JsonPropertyName("identifier")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Identifier { get; init; }
}
