using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class HierarchyPayloadTests
{
	private const string ItemJson = """
		{
		  "name": "run",
		  "kind": 12,
		  "tags": [ 1 ],
		  "detail": "main.lua",
		  "uri": "file:///c:/scripts/main.lua",
		  "range": { "start": { "line": 1, "character": 0 }, "end": { "line": 4, "character": 3 } },
		  "selectionRange": { "start": { "line": 1, "character": 15 }, "end": { "line": 1, "character": 18 } },
		  "data": { "id": 17 }
		}
		""";

	[TestMethod]
	public void Deserialize_ReadsEveryMemberOfAnItem()
	{
		HierarchyItemPayload item = WireJsonTestHelpers.Deserialize<HierarchyItemPayload>(ItemJson);

		Assert.AreEqual("run", item.Name);
		Assert.AreEqual(SymbolKind.Function, item.Kind);

		CollectionAssert.AreEqual(new[] { SymbolTag.Deprecated }, item.Tags!.ToArray());

		Assert.AreEqual("main.lua", item.Detail);
		Assert.AreEqual("file:///c:/scripts/main.lua", item.Uri);
		Assert.AreEqual(new RangePayload(new PositionPayload(1, 0), new PositionPayload(4, 3)), item.Range);
		Assert.AreEqual(new RangePayload(new PositionPayload(1, 15), new PositionPayload(1, 18)), item.SelectionRange);
		Assert.AreEqual(17, item.Data?.GetProperty("id").GetInt32());
	}

	[TestMethod]
	public void Deserialize_AnItemWithoutRangesOrAUri_KeepsThemNullInsteadOfFailingTheResponse()
	{
		HierarchyItemPayload[] items = WireJsonTestHelpers.Deserialize<HierarchyItemPayload[]>("""[ { "name": "a", "kind": 12 }, { "data": 3 } ]""");

		Assert.HasCount(2, items);
		Assert.IsNull(items[0].Uri);
		Assert.IsNull(items[0].Range);
		Assert.IsNull(items[0].SelectionRange);
		Assert.IsNull(items[1].Name);
		Assert.AreEqual(3, items[1].Data?.GetInt32());
	}

	[TestMethod]
	public void Serialize_AnItemGoesBackToTheServerAsItWasSent()
	{
		HierarchyItemPayload item = WireJsonTestHelpers.Deserialize<HierarchyItemPayload>(ItemJson);

		JsonElement element = JsonSerializer.SerializeToElement(new HierarchyItemParams(item)).GetProperty("item");

		Assert.AreEqual("run", element.GetProperty("name").GetString());
		Assert.AreEqual(12, element.GetProperty("kind").GetInt32());
		Assert.AreEqual(1, element.GetProperty("tags")[0].GetInt32());
		Assert.AreEqual(17, element.GetProperty("data").GetProperty("id").GetInt32());
		Assert.AreEqual(18, element.GetProperty("selectionRange").GetProperty("end").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public void Deserialize_IncomingAndOutgoingCalls_ReadTheItemAndTheRanges()
	{
		const string calls = """
			[
			  {
			    "from": { "name": "caller", "kind": 12, "uri": "file:///a.lua", "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 2, "character": 0 } }, "selectionRange": { "start": { "line": 0, "character": 9 }, "end": { "line": 0, "character": 15 } } },
			    "fromRanges": [ { "start": { "line": 1, "character": 2 }, "end": { "line": 1, "character": 5 } } ]
			  }
			]
			""";

		CallHierarchyIncomingCallPayload incoming = Assert.ContainsSingle(WireJsonTestHelpers.Deserialize<CallHierarchyIncomingCallPayload[]>(calls));

		Assert.AreEqual("caller", incoming.From?.Name);
		Assert.AreEqual(new RangePayload(new PositionPayload(1, 2), new PositionPayload(1, 5)), Assert.ContainsSingle(incoming.FromRanges!));

		CallHierarchyOutgoingCallPayload outgoing = Assert.ContainsSingle(
			WireJsonTestHelpers.Deserialize<CallHierarchyOutgoingCallPayload[]>(calls.Replace("\"from\"", "\"to\"", StringComparison.Ordinal))
		);

		Assert.AreEqual("caller", outgoing.To?.Name);
		Assert.HasCount(1, outgoing.FromRanges!);
	}

	[TestMethod]
	public void Deserialize_ACallWithoutItsItemOrRanges_KeepsThemNull()
	{
		CallHierarchyIncomingCallPayload call = Assert.ContainsSingle(WireJsonTestHelpers.Deserialize<CallHierarchyIncomingCallPayload[]>("[ {} ]"));

		Assert.IsNull(call.From);
		Assert.IsNull(call.FromRanges);
	}
}
