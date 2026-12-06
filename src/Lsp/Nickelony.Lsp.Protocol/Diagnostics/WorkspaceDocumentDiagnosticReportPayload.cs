using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>Represents the report of one document inside the answer to a workspace pull-diagnostics request.</summary>
/// <param name="Uri">The URI of the document the report is for.</param>
/// <param name="Version">
/// The document version the report was computed for, or <see langword="null"/> when the server read the file from disk.
/// </param>
/// <param name="Kind">
/// The report kind, <see cref="DocumentDiagnosticReportPayload.FullKind"/> or
/// <see cref="DocumentDiagnosticReportPayload.UnchangedKind"/>, or <see langword="null"/> when the server sent none.
/// </param>
/// <param name="ResultId">
/// The report identity a later request may send back in <see cref="WorkspaceDiagnosticParams.PreviousResultIds"/>,
/// or <see langword="null"/> when the server did not assign one.
/// </param>
/// <param name="Items">
/// The document's diagnostics for a full report, or <see langword="null"/> for an unchanged report.
/// </param>
public sealed record WorkspaceDocumentDiagnosticReportPayload(
	[property: JsonPropertyName("uri")] string? Uri,
	[property: JsonPropertyName("version")] int? Version,
	[property: JsonPropertyName("kind")] string? Kind,
	[property: JsonPropertyName("resultId")] [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ResultId,

	[property: JsonPropertyName("items")]
	[property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
		IReadOnlyList<DiagnosticPayload>? Items
)
{
	/// <summary>Whether this is a full report carrying the document's diagnostics in <see cref="Items"/>.</summary>
	/// <remarks>
	/// A report whose kind is <see langword="null"/> or another value is neither full nor unchanged; a host ignores it.
	/// </remarks>
	[JsonIgnore]
	public bool IsFull => string.Equals(Kind, DocumentDiagnosticReportPayload.FullKind, StringComparison.Ordinal);

	/// <summary>Whether this is an unchanged report, meaning the diagnostics the client holds still apply.</summary>
	/// <remarks>
	/// A report whose kind is <see langword="null"/> or another value is neither full nor unchanged; a host ignores it.
	/// </remarks>
	[JsonIgnore]
	public bool IsUnchanged => string.Equals(Kind, DocumentDiagnosticReportPayload.UnchangedKind, StringComparison.Ordinal);
}
