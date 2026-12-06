using System.Text.Json.Serialization;

namespace Nickelony.Lsp.Protocol;

/// <summary>
/// Represents the answer to a workspace pull-diagnostics request (<c>workspace/diagnostic</c>), or one partial report
/// of it.
/// </summary>
/// <param name="Items">
/// The reports of the documents the answer covers; an empty list is an answer with no reports
/// (a streaming server's final answer), and <see langword="null"/> means that the answer carried no items array
/// (the member was absent or <see langword="null"/>).
/// </param>
/// <remarks>
/// A server that streams sends each partial report as this shape in a <c>$/progress</c> notification and answers
/// the request with an empty list, so the reports of a request are the partial reports and the response together.
/// </remarks>
public sealed record WorkspaceDiagnosticReportPayload(
	[property: JsonPropertyName("items")] IReadOnlyList<WorkspaceDocumentDiagnosticReportPayload>? Items
);
