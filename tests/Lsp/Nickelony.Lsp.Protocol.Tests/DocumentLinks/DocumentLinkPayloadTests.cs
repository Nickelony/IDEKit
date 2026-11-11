using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class DocumentLinkPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRangeTheTargetTheTooltipAndTheData()
	{
		DocumentLinkPayload[] links = WireJsonTestHelpers.Deserialize<DocumentLinkPayload[]>(
			"""
			[
			  {
			    "range": { "start": { "line": 0, "character": 22 }, "end": { "line": 0, "character": 30 } },
			    "target": "file:///workspace/lib/util.lua",
			    "tooltip": "Open util",
			    "data": { "id": 17 }
			  }
			]
			"""
		);

		DocumentLinkPayload link = Assert.ContainsSingle(links);

		Assert.AreEqual(new RangePayload(new PositionPayload(0, 22), new PositionPayload(0, 30)), link.Range);
		Assert.AreEqual("file:///workspace/lib/util.lua", link.Target);
		Assert.AreEqual("Open util", link.Tooltip);
		Assert.AreEqual(17, link.Data?.GetProperty("id").GetInt32());
	}

	[TestMethod]
	public void Deserialize_ALinkWithoutATargetOrRange_KeepsThemNullInsteadOfFailingTheResponse()
	{
		DocumentLinkPayload[] links = WireJsonTestHelpers.Deserialize<DocumentLinkPayload[]>("""[ { "data": 3 }, { "target": null } ]""");

		Assert.HasCount(2, links);
		Assert.IsNull(links[0].Range);
		Assert.IsNull(links[0].Target);
		Assert.AreEqual(3, links[0].Data?.GetInt32());
		Assert.IsNull(links[1].Target);
	}

	[TestMethod]
	public void Serialize_ALinkGoesBackToTheServerAsItWasSent()
	{
		DocumentLinkPayload link = WireJsonTestHelpers.Deserialize<DocumentLinkPayload>(
			"""{ "range": { "start": { "line": 1, "character": 2 }, "end": { "line": 1, "character": 5 } }, "data": { "id": 17 } }"""
		);

		JsonElement element = JsonSerializer.SerializeToElement(link);

		Assert.AreEqual(5, element.GetProperty("range").GetProperty("end").GetProperty("character").GetInt32());
		Assert.AreEqual(17, element.GetProperty("data").GetProperty("id").GetInt32());
		Assert.IsFalse(element.TryGetProperty("target", out _));
		Assert.IsFalse(element.TryGetProperty("tooltip", out _));
	}

	[TestMethod]
	public void Serialize_DocumentLinkParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(new DocumentLinkParams(new TextDocumentIdentifier("file:///workspace/test.ext")));
		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
	}
}
