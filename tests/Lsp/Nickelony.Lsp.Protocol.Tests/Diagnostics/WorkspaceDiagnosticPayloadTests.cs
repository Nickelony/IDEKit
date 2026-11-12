using System.Text.Json;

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

		Assert.AreEqual("""{"previousResultIds":[{"uri":"file:///a.lua","value":"r1"}],"identifier":"project","partialResultToken":"token-1"}""", full);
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
	public void WorkspaceDiagnosticReportPayload_ReadsAnAnswerThatStreamedAsAnEmptyList()
	{
		WorkspaceDiagnosticReportPayload report = WireJsonTestHelpers.Deserialize<WorkspaceDiagnosticReportPayload>("""{ "items": [] }""");
		Assert.IsEmpty(report.Items!);
	}

	[TestMethod]
	public void DiagnosticProviderCapability_ReadsWorkspaceDiagnosticsOnlyWhenTheOptionIsTrue()
	{
		ServerCapabilities on = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "diagnosticProvider": { "workspaceDiagnostics": true } }""");
		ServerCapabilities off = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "diagnosticProvider": { "workspaceDiagnostics": false } }""");
		ServerCapabilities odd = WireJsonTestHelpers.Deserialize<ServerCapabilities>("""{ "diagnosticProvider": { "workspaceDiagnostics": "yes" } }""");

		Assert.IsTrue(on.DiagnosticProvider!.Value.WorkspaceDiagnostics);
		Assert.IsFalse(off.DiagnosticProvider!.Value.WorkspaceDiagnostics);
		Assert.IsFalse(odd.DiagnosticProvider!.Value.WorkspaceDiagnostics);
	}
}
