using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class InlayHintPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsAStringLabelThePositionTheKindThePaddingAndTheData()
	{
		InlayHintPayload[] hints = WireJsonTestHelpers.Deserialize<InlayHintPayload[]>(
			"""
			[
			  {
			    "position": { "line": 2, "character": 14 },
			    "label": "count:",
			    "kind": 2,
			    "paddingRight": true,
			    "tooltip": "The number of items.",
			    "data": { "id": 7 }
			  }
			]
			"""
		);

		InlayHintPayload hint = Assert.ContainsSingle(hints);

		Assert.AreEqual(new PositionPayload(2, 14), hint.Position);
		Assert.AreEqual("count:", hint.Label?.Text);
		Assert.AreEqual(InlayHintKind.Parameter, hint.Kind);
		Assert.IsNull(hint.PaddingLeft);
		Assert.AreEqual(true, hint.PaddingRight);
		Assert.AreEqual("The number of items.", hint.Tooltip?.Value);
		Assert.AreEqual(7, hint.Data?.GetProperty("id").GetInt32());
	}

	[TestMethod]
	public void Deserialize_TheKindsOfTheProtocol_ReadAsTheirNamedMembers()
	{
		InlayHintPayload[] hints = WireJsonTestHelpers.Deserialize<InlayHintPayload[]>("""[ { "kind": 1 }, { "kind": 2 }, { "kind": null }, {} ]""");

		Assert.AreSequenceEqual([InlayHintKind.Type, InlayHintKind.Parameter, null, null], [.. hints.Select(hint => hint.Kind)]);
	}

	[TestMethod]
	public void Deserialize_AKindTheProtocolDoesNotNumber_StaysRepresentableAndWritesBackAsANumber()
	{
		InlayHintPayload hint = Assert.ContainsSingle(WireJsonTestHelpers.Deserialize<InlayHintPayload[]>("""[ { "kind": 7 } ]"""));

		Assert.AreEqual((InlayHintKind)7, hint.Kind);
		Assert.AreEqual("""{"kind":7}""", JsonSerializer.Serialize(hint));
		Assert.AreEqual("""{"kind":1}""", JsonSerializer.Serialize(new InlayHintPayload { Kind = InlayHintKind.Type }));
	}

	[TestMethod]
	public void Deserialize_ReadsALabelOfPartsWithTheirTooltipLocationAndCommand()
	{
		InlayHintPayload hint = WireJsonTestHelpers.Deserialize<InlayHintPayload>(
			"""
			{
			  "position": { "line": 0, "character": 3 },
			  "label": [
			    { "value": ": ", "tooltip": { "kind": "markdown", "value": "**type**" } },
			    {
			      "value": "Widget",
			      "location": { "uri": "file:///workspace/widget.lua", "range": { "start": { "line": 1, "character": 0 }, "end": { "line": 1, "character": 6 } } },
			      "command": { "title": "Go", "command": "goto", "arguments": [ 1 ] }
			    }
			  ]
			}
			"""
		);

		InlayHintLabelPayload label = hint.Label!;
		InlayHintLabelPartPayload widget = label.Parts[1];

		Assert.AreEqual(": Widget", label.Text);
		Assert.AreEqual("Widget", widget.Value);
		Assert.HasCount(2, hint.Label!.Parts);
		Assert.AreEqual("**type**", hint.Label.Parts[0].Tooltip?.Value);
		Assert.AreEqual("file:///workspace/widget.lua", hint.Label.Parts[1].Location?.Uri);
		Assert.AreEqual("goto", hint.Label.Parts[1].Command?.Command);
	}

	[TestMethod]
	public void Deserialize_AHintWithoutAPositionOrALabel_KeepsThemNullInsteadOfFailingTheResponse()
	{
		InlayHintPayload[] hints = WireJsonTestHelpers.Deserialize<InlayHintPayload[]>("""[ { "data": 3 }, { "label": 5 } ]""");

		Assert.HasCount(2, hints);
		Assert.IsNull(hints[0].Position);
		Assert.IsNull(hints[0].Label);
		Assert.IsNull(hints[1].Label);
	}

	[TestMethod]
	public void Serialize_AStringLabelGoesBackAsAString_AndALabelOfPartsAsParts()
	{
		InlayHintPayload plain = WireJsonTestHelpers.Deserialize<InlayHintPayload>(
			"""{ "position": { "line": 1, "character": 2 }, "label": "a:", "data": 9 }"""
		);

		JsonElement plainElement = JsonSerializer.SerializeToElement(plain);

		Assert.AreEqual(JsonValueKind.String, plainElement.GetProperty("label").ValueKind);
		Assert.AreEqual("a:", plainElement.GetProperty("label").GetString());
		Assert.AreEqual(9, plainElement.GetProperty("data").GetInt32());
		Assert.IsFalse(plainElement.TryGetProperty("tooltip", out _));

		InlayHintPayload parts = WireJsonTestHelpers.Deserialize<InlayHintPayload>(
			"""{ "position": { "line": 1, "character": 2 }, "label": [ { "value": "a", "tooltip": "t" }, { "value": ":" } ] }"""
		);

		JsonElement partsElement = JsonSerializer.SerializeToElement(parts);

		Assert.AreEqual(JsonValueKind.Array, partsElement.GetProperty("label").ValueKind);
		Assert.AreEqual(2, partsElement.GetProperty("label").GetArrayLength());
	}

	[TestMethod]
	public void Serialize_InlayHintParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new InlayHintParams(
				new TextDocumentIdentifier("file:///workspace/test.ext"),
				new RangePayload(new PositionPayload(1, 0), new PositionPayload(9, 0))
			)
		);

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(9, element.GetProperty("range").GetProperty("end").GetProperty("line").GetInt32());
	}
}
