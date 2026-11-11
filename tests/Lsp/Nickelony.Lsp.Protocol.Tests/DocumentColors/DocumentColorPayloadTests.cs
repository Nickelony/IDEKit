using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class DocumentColorPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRangeAndTheChannelsOfAColor()
	{
		ColorInformationPayload[] colors = WireJsonTestHelpers.Deserialize<ColorInformationPayload[]>(
			"""
			[
			  {
			    "range": { "start": { "line": 1, "character": 11 }, "end": { "line": 1, "character": 18 } },
			    "color": { "red": 1, "green": 0.5, "blue": 0, "alpha": 0.25 }
			  }
			]
			"""
		);

		ColorInformationPayload color = Assert.ContainsSingle(colors);

		Assert.AreEqual(new RangePayload(new PositionPayload(1, 11), new PositionPayload(1, 18)), color.Range);
		Assert.AreEqual(new ColorPayload(Red: 1.0, Green: 0.5, Blue: 0.0, Alpha: 0.25), color.Color);
	}

	[TestMethod]
	public void Deserialize_KeepsAMissingChannelAsNull_SoOneBadEntryDoesNotFailTheResponse()
	{
		ColorInformationPayload[] colors = WireJsonTestHelpers.Deserialize<ColorInformationPayload[]>(
			"""[ { "color": { "red": 1, "green": 0, "blue": 0 } }, { "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } } } ]"""
		);

		Assert.HasCount(2, colors);
		Assert.IsNull(colors[0].Range);
		Assert.IsNull(colors[0].Color!.Value.Alpha);
		Assert.IsNull(colors[1].Color);
	}

	[TestMethod]
	public void Serialize_WritesTheParametersOfAColorPresentationRequest()
	{
		var parameters = new ColorPresentationParams(
			new TextDocumentIdentifier("file:///a.lua"),
			new ColorPayload(Red: 1.0, Green: 0.0, Blue: 0.0, Alpha: 1.0),
			new RangePayload(new PositionPayload(0, 6), new PositionPayload(0, 13))
		);

		using JsonDocument document = JsonDocument.Parse(WireJsonTestHelpers.Serialize(parameters));
		JsonElement json = document.RootElement;

		Assert.AreEqual("file:///a.lua", json.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(1.0, json.GetProperty("color").GetProperty("red").GetDouble());
		Assert.AreEqual(0.0, json.GetProperty("color").GetProperty("green").GetDouble());
		Assert.AreEqual(13, json.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public void Deserialize_ReadsAPresentationWithItsEdits()
	{
		ColorPresentationPayload[] presentations = WireJsonTestHelpers.Deserialize<ColorPresentationPayload[]>(
			"""
			[
			  { "label": "#ff0000" },
			  {
			    "label": "rgb(255, 0, 0)",
			    "textEdit": { "range": { "start": { "line": 0, "character": 6 }, "end": { "line": 0, "character": 13 } }, "newText": "rgb(255, 0, 0)" },
			    "additionalTextEdits": [ { "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 0 } }, "newText": "-- \n" } ]
			  }
			]
			"""
		);

		Assert.AreEqual("#ff0000", presentations[0].Label);
		Assert.IsNull(presentations[0].TextEdit);
		Assert.IsNull(presentations[0].AdditionalTextEdits);

		Assert.AreEqual("rgb(255, 0, 0)", presentations[1].TextEdit!.Value.NewText);
		Assert.AreEqual("-- \n", Assert.ContainsSingle(presentations[1].AdditionalTextEdits!).NewText);
	}

	[TestMethod]
	[DataRow("true", true, DisplayName = "A boolean true")]
	[DataRow("false", false, DisplayName = "A boolean false")]
	[DataRow("{}", true, DisplayName = "An empty options object")]
	[DataRow("""{ "workDoneProgress": true }""", true, DisplayName = "An options object")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void ServerCapabilities_ReadTheColorProviderAsABooleanOrAnObject(string json, bool expected)
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>($$"""{ "colorProvider": {{json}}, "hoverProvider": true }""");

		Assert.AreEqual(expected, capabilities.ColorProvider?.IsSupported ?? false);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
