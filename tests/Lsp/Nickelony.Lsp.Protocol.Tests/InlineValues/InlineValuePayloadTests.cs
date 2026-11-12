using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class InlineValuePayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheThreeShapesOfAnEntry()
	{
		InlineValuePayload[] values = WireJsonTestHelpers.Deserialize<InlineValuePayload[]>(
			"""
			[
			  { "range": { "start": { "line": 1, "character": 0 }, "end": { "line": 1, "character": 3 } }, "text": "x = 4" },
			  { "range": { "start": { "line": 2, "character": 4 }, "end": { "line": 2, "character": 5 } }, "variableName": "y", "caseSensitiveLookup": true },
			  { "range": { "start": { "line": 3, "character": 0 }, "end": { "line": 3, "character": 7 } }, "expression": "a + b" }
			]
			"""
		);

		Assert.HasCount(3, values);

		Assert.AreEqual(new RangePayload(new PositionPayload(1, 0), new PositionPayload(1, 3)), values[0].Range);
		Assert.AreEqual("x = 4", values[0].Text);
		Assert.IsNull(values[0].CaseSensitiveLookup);

		Assert.AreEqual("y", values[1].VariableName);
		Assert.AreEqual(true, values[1].CaseSensitiveLookup);
		Assert.IsNull(values[1].Text);

		Assert.AreEqual("a + b", values[2].Expression);
		Assert.IsNull(values[2].CaseSensitiveLookup);
	}

	[TestMethod]
	public void Deserialize_KeepsAMissingMemberAsNull_SoOneBadEntryDoesNotFailTheResponse()
	{
		InlineValuePayload[] values = WireJsonTestHelpers.Deserialize<InlineValuePayload[]>(
			"""[ { "text": "x" }, { "caseSensitiveLookup": false }, {} ]"""
		);

		Assert.HasCount(3, values);
		Assert.IsNull(values[0].Range);
		Assert.IsNull(values[1].VariableName);
		Assert.AreEqual(false, values[1].CaseSensitiveLookup);
		Assert.IsNull(values[2].Expression);
	}

	[TestMethod]
	public void Serialize_WritesTheParametersOfAnInlineValueRequest()
	{
		var parameters = new InlineValueParams(
			new TextDocumentIdentifier("file:///a.lua"),
			new RangePayload(new PositionPayload(0, 0), new PositionPayload(9, 0)),
			new InlineValueContextPayload(FrameId: 7, StoppedLocation: new RangePayload(new PositionPayload(4, 0), new PositionPayload(4, 6)))
		);

		using JsonDocument document = JsonDocument.Parse(WireJsonTestHelpers.Serialize(parameters));
		JsonElement json = document.RootElement;

		Assert.AreEqual("file:///a.lua", json.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(9, json.GetProperty("range").GetProperty("end").GetProperty("line").GetInt32());
		Assert.AreEqual(7, json.GetProperty("context").GetProperty("frameId").GetInt32());
		Assert.AreEqual(6, json.GetProperty("context").GetProperty("stoppedLocation").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public void Serialize_LeavesOutTheMembersAnEntryDoesNotHave()
	{
		var payload = new InlineValuePayload { Range = new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)), Text = "x" };

		using JsonDocument document = JsonDocument.Parse(WireJsonTestHelpers.Serialize(payload));

		Assert.IsFalse(document.RootElement.TryGetProperty("variableName", out _));
		Assert.IsFalse(document.RootElement.TryGetProperty("caseSensitiveLookup", out _));
		Assert.IsFalse(document.RootElement.TryGetProperty("expression", out _));
	}

	[TestMethod]
	[DataRow("true", true, DisplayName = "A boolean true")]
	[DataRow("false", false, DisplayName = "A boolean false")]
	[DataRow("{}", true, DisplayName = "An empty options object")]
	[DataRow("""{ "documentSelector": null }""", true, DisplayName = "Registration options")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void ServerCapabilities_ReadTheInlineValueProviderAsABooleanOrAnObject(string json, bool expected)
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>($$"""{ "inlineValueProvider": {{json}}, "hoverProvider": true }""");

		Assert.AreEqual(expected, capabilities.InlineValueProvider?.IsSupported ?? false);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
