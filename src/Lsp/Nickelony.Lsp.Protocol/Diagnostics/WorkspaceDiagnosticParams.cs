using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the request payload of a workspace pull-diagnostics request (<c>workspace/diagnostic</c>).
/// </summary>
/// <param name="PreviousResultIds">
/// The <c>resultId</c> of the last report the client holds for each document, so a server that still recognizes an id
/// may answer that document with an unchanged report. The list is empty when the client holds none.
/// </param>
public sealed record WorkspaceDiagnosticParams(
	[property: JsonPropertyName("previousResultIds")] IReadOnlyList<PreviousResultIdPayload> PreviousResultIds
)
{
	/// <summary>
	/// The identifier that the server gave the diagnostic provider
	/// when it registered it, or <see langword="null"/> for a provider registered without one.
	/// </summary>
	[JsonPropertyName("identifier")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? Identifier { get; init; }

	/// <summary>
	/// The token under which the server may stream partial reports in <c>$/progress</c> notifications,
	/// or <see langword="null"/> to ask for the whole report in the response.
	/// </summary>
	/// <remarks>
	/// A host subscribes with <c>ILanguageServerClient.SubscribePartialResults&lt;TResult&gt;</c> under this token
	/// before it sends the request. Each batch reads as <see cref="WorkspaceDiagnosticReportPayload"/>,
	/// and <c>ProgressParams</c> does not carry it.
	/// </remarks>
	[JsonPropertyName("partialResultToken")]
	[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
	public string? PartialResultToken { get; init; }
}
