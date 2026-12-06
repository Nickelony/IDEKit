using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents a pull-diagnostics request payload (<c>textDocument/diagnostic</c>).</summary>
/// <param name="TextDocument">The targeted document.</param>
/// <param name="PreviousResultId">
/// The <c>resultId</c> of the previous report for this document, or <see langword="null"/> when none exists.
/// A server that recognizes the id may answer with an unchanged report instead of resending every diagnostic;
/// one that does not answers with a full report.
/// </param>
public readonly record struct DocumentDiagnosticParams(
	[property: JsonPropertyName("textDocument")] TextDocumentIdentifier TextDocument,

	[property: JsonPropertyName("previousResultId")]
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		string? PreviousResultId = null
)
{
	/// <summary>
	/// The identifier that the server gave the diagnostic provider when it registered it, or <see langword="null"/> for
	/// a provider registered without one.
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
