using System.Text.Json;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class ProgressParamsJsonConverterTests
{
	private static readonly JsonSerializerOptions s_options = LspSerialization.ForMessages(NullLogger.Instance);

	[TestMethod]
	[DataRow(
		"""{ "token": "t", "value": { "kind": "begin", "title": "Loading", "message": "m", "percentage": 5 } }""",
		"t",
		"begin",
		"Loading",
		"m",
		5
	)]
	[DataRow("""{ "token": 42, "value": { "kind": "report", "percentage": 60 } }""", "42", "report", null, null, 60)]
	[DataRow("""{ "token": "t", "value": { "kind": "end", "message": "done" } }""", "t", "end", null, "done", null)]
	[DataRow("""{ "token": "t", "value": { "kind": "report", "percentage": "half" } }""", "t", "report", null, null, null)]
	public void Deserialize_ReadsAWorkDoneReport(string json, string token, string kind, string? title, string? message, int? percentage)
	{
		ProgressParams? progress = Read(json);

		Assert.IsNotNull(progress);
		Assert.AreEqual(token, progress.Token);
		Assert.AreEqual(new WorkDoneProgressPayload(kind, title, message, percentage), progress.Value);
	}

	[TestMethod]
	[DataRow("""{ "value": { "kind": "begin" } }""", DisplayName = "No token")]
	[DataRow("""{ "token": "", "value": { "kind": "begin" } }""", DisplayName = "An empty token")]
	[DataRow("""{ "token": true, "value": { "kind": "begin" } }""", DisplayName = "A token that is neither a string nor an integer")]
	[DataRow("""{ "token": "t" }""", DisplayName = "No value")]
	[DataRow("""{ "token": "t", "value": [ 1, 2 ] }""", DisplayName = "A partial-result value")]
	[DataRow("""{ "token": "t", "value": { "kind": "unknown" } }""", DisplayName = "An unknown kind")]
	[DataRow("""{ "token": "t", "value": { "title": "x" } }""", DisplayName = "No kind")]
	[DataRow("[]", DisplayName = "Parameters that are not an object")]
	[DataRow("null", DisplayName = "A JSON null")]
	public void Deserialize_ForWhatIsNoWorkDoneReport_YieldsNull(string json) =>
		Assert.IsNull(Read(json));

	[TestMethod]
	public void Serialize_WritesTheTokenAsAStringAndOmitsTheAbsentFields()
	{
		var progress = new ProgressParams("7", new WorkDoneProgressPayload(Kind: "report", Title: null, Message: "m", Percentage: null));
		Assert.AreEqual("""{"token":"7","value":{"kind":"report","message":"m"}}""", WireJsonTestHelpers.Serialize(progress));
	}

	private static ProgressParams? Read(string json) => JsonSerializer.Deserialize<ProgressParams>(json, s_options);
}
