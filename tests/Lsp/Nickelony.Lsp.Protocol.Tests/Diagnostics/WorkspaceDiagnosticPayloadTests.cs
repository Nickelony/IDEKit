using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class WorkspaceDiagnosticPayloadTests
{
	[TestMethod]
	public void WorkspaceDiagnosticParams_WritesTheResultIdsAndTheTokenOnlyWhenTheyAreSet()
	{
		var withAll = new WorkspaceDiagnosticParams([new PreviousResultIdPayload("file:///a.lua", "r1")])
		{
			Identifier = "project",
			PartialResultToken = "token-1",
		};

		string full = JsonSerializer.Serialize(withAll, LspSerialization.ForPayloads());
		string bare = JsonSerializer.Serialize(new WorkspaceDiagnosticParams([]), LspSerialization.ForPayloads());

		Assert.AreEqual(
			"""{"previousResultIds":[{"uri":"file:///a.lua","value":"r1"}],"identifier":"project","partialResultToken":"token-1"}""",
			full
		);

		Assert.AreEqual("""{"previousResultIds":[]}""", bare);
	}

	[TestMethod]
	public void WorkspaceDiagnosticReportPayload_ReadsFullAndUnchangedReportsOfEachDocument()
	{
		WorkspaceDiagnosticReportPayload report = WireJsonTestHelpers.Deserialize<WorkspaceDiagnosticReportPayload>(
			"""
			{
			  "items": [
			    {
			      "uri": "file:///a.lua",
			      "version": null,
			      "kind": "full",
			      "resultId": "r1",
			      "items": [
			        { "range": { "start": { "line": 1, "character": 2 }, "end": { "line": 1, "character": 5 } }, "severity": 2, "message": "careful" }
			      ]
			    },
			    { "uri": "file:///b.lua", "version": 4, "kind": "unchanged", "resultId": "r2" }
			  ]
			}
			"""
		);

		Assert.IsNotNull(report.Items);
		Assert.HasCount(2, report.Items);

		WorkspaceDocumentDiagnosticReportPayload full = report.Items[0];
		WorkspaceDocumentDiagnosticReportPayload unchanged = report.Items[1];

		Assert.AreEqual("file:///a.lua", full.Uri);
		Assert.IsNull(full.Version);
		Assert.IsTrue(full.IsFull);
		Assert.IsFalse(full.IsUnchanged);
		Assert.AreEqual("r1", full.ResultId);
		Assert.AreEqual("careful", Assert.ContainsSingle(full.Items!).Message);

		Assert.AreEqual(4, unchanged.Version);
		Assert.IsTrue(unchanged.IsUnchanged);
		Assert.IsFalse(unchanged.IsFull);
		Assert.IsNull(unchanged.Items);
	}

	[TestMethod]
	[DataRow(null, DisplayName = "No kind")]
	[DataRow("other", DisplayName = "Another kind")]
	[DataRow("FULL", DisplayName = "A different case")]
	public void DiagnosticReports_OfAKindThatIsNullOrUnknown_AreNeitherFullNorUnchanged(string? kind)
	{
		var document = new DocumentDiagnosticReportPayload(kind, ResultId: null, Items: null);
		var workspaceDocument = new WorkspaceDocumentDiagnosticReportPayload("file:///a.lua", Version: null, kind, ResultId: null, Items: null);

		Assert.IsFalse(document.IsFull);
		Assert.IsFalse(document.IsUnchanged);
		Assert.IsFalse(workspaceDocument.IsFull);
		Assert.IsFalse(workspaceDocument.IsUnchanged);
	}

	[TestMethod]
	public void WorkspaceDiagnosticReportPayload_SkipsANullEntryANonObjectEntryAndAnEntryWithoutAUri()
	{
		using var logger = new RecordingLogger(LogLevel.Warning);

		JsonSerializerOptions options = LspSerialization.ForMessages(logger);

		WorkspaceDiagnosticReportPayload? report = JsonSerializer.Deserialize<WorkspaceDiagnosticReportPayload>(
			"""
			{
			  "items": [
			    null,
			    { "uri": "file:///a.lua", "kind": "full", "resultId": "r1", "items": [] },
			    5,
			    { "kind": "full", "items": [] },
			    "text",
			    { "uri": "file:///b.lua", "kind": "unchanged", "resultId": "r2" }
			  ]
			}
			""",
			options
		);

		Assert.IsNotNull(report);
		Assert.IsNotNull(report.Items);
		Assert.AreSequenceEqual(["file:///a.lua", "file:///b.lua"], [.. report.Items.Select(item => item.Uri)]);
		Assert.HasCount(4, logger.Entries.Where(entry => entry.Level == LogLevel.Warning).ToList());
	}

	[TestMethod]
	public void WorkspaceDiagnosticReportPayload_AnItemsMemberThatIsNoArray_FailsInsteadOfBecomingAnEmptyReport()
	{
		JsonSerializerOptions options = LspSerialization.ForMessages(new RecordingLogger());

		Assert.ThrowsExactly<JsonException>(() => JsonSerializer.Deserialize<WorkspaceDiagnosticReportPayload>("""{ "items": 5 }""", options));
	}

	[TestMethod]
	public void WorkspaceDiagnosticReportPayload_ReadsAnAnswerThatStreamedAsAnEmptyList()
	{
		WorkspaceDiagnosticReportPayload report = WireJsonTestHelpers.Deserialize<WorkspaceDiagnosticReportPayload>("""{ "items": [] }""");
		Assert.IsEmpty(report.Items!);
	}

	[TestMethod]
	[DataRow("{ }", DisplayName = "An absent items member")]
	[DataRow("""{ "items": null }""", DisplayName = "A null items member")]
	public void WorkspaceDiagnosticReportPayload_ReadsAnAnswerWithoutAnItemsArrayAsNull(string json)
	{
		WorkspaceDiagnosticReportPayload report = WireJsonTestHelpers.Deserialize<WorkspaceDiagnosticReportPayload>(json);
		Assert.IsNull(report.Items);
	}
}
