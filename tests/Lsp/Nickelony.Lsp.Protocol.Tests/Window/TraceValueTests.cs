using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class TraceValueTests
{
	[TestMethod]
	[DataRow(TraceValue.Off, "\"off\"")]
	[DataRow(TraceValue.Messages, "\"messages\"")]
	[DataRow(TraceValue.Verbose, "\"verbose\"")]
	public void Serialize_WritesTheLowerCaseProtocolString(TraceValue value, string expectedJson) =>
		Assert.AreEqual(expectedJson, JsonSerializer.Serialize(value));

	[TestMethod]
	[DataRow("\"off\"", TraceValue.Off)]
	[DataRow("\"messages\"", TraceValue.Messages)]
	[DataRow("\"verbose\"", TraceValue.Verbose)]
	[DataRow("\"unknown\"", TraceValue.Off)]
	[DataRow("3", TraceValue.Off)]
	public void Deserialize_ReadsTheProtocolStringAndTreatsAnythingElseAsOff(string json, TraceValue expected) =>
		Assert.AreEqual(expected, JsonSerializer.Deserialize<TraceValue>(json));

	[TestMethod]
	public void SetTraceParams_WritesTheValueMember() =>
		Assert.AreEqual("""{"value":"verbose"}""", JsonSerializer.Serialize(new SetTraceParams(TraceValue.Verbose)));

	[TestMethod]
	public void LogTraceParams_ReadsTheMessageAndTheVerboseDetails()
	{
		LogTraceParams parameters = JsonSerializer.Deserialize<LogTraceParams>("""{ "message": "Handled hover", "verbose": "took 3 ms" }""");
		Assert.AreEqual(new LogTraceParams("Handled hover", "took 3 ms"), parameters);
	}

	[TestMethod]
	public void LogTraceParams_WithoutVerboseDetails_LeavesThemNull()
	{
		LogTraceParams parameters = JsonSerializer.Deserialize<LogTraceParams>("""{ "message": "Handled hover" }""");
		Assert.IsNull(parameters.Verbose);
	}

	[TestMethod]
	public void InitializeParams_WithATraceLevel_WritesTheTraceMember()
	{
		InitializeParams initializeParams = new InitializeParams(
			ProcessId: 1,
			InitializationOptions: null,
			RootUri: null,
			WorkspaceFolders: null,
			Capabilities: []
		) with
		{
			Trace = TraceValue.Messages,
		};

		JsonElement wire = JsonSerializer.SerializeToElement(initializeParams);

		Assert.AreEqual("messages", wire.GetProperty("trace").GetString());
	}

	[TestMethod]
	public void InitializeParams_WithoutATraceLevel_OmitsTheTraceMember()
	{
		var initializeParams = new InitializeParams(
			ProcessId: 1,
			InitializationOptions: null,
			RootUri: null,
			WorkspaceFolders: null,
			Capabilities: []
		);

		Assert.IsFalse(JsonSerializer.SerializeToElement(initializeParams).TryGetProperty("trace", out _));
	}
}
