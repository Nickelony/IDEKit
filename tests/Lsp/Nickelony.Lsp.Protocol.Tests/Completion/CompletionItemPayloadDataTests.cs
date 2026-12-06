using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CompletionItemPayloadDataTests
{
	[TestMethod]
	public void Deserialize_ReadsTheDataMemberAsATypedElementOutsideTheExtensionData()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(
			"""{ "label": "print", "data": { "id": 7 }, "extra": true }"""
		);

		Assert.IsNotNull(item);
		Assert.IsNotNull(item.Data);
		Assert.AreEqual(7, item.Data.Value.GetProperty("id").GetInt32());
		Assert.IsNotNull(item.ExtensionData);
		Assert.IsFalse(item.ExtensionData.ContainsKey("data"));
		Assert.IsTrue(item.ExtensionData.ContainsKey("extra"));
	}

	[TestMethod]
	public void Deserialize_ANullOrAbsentData_LeavesTheMemberNull()
	{
		CompletionItemPayload? withNull = JsonSerializer.Deserialize<CompletionItemPayload>("""{ "label": "print", "data": null }""");
		CompletionItemPayload? without = JsonSerializer.Deserialize<CompletionItemPayload>("""{ "label": "print" }""");

		Assert.IsNotNull(withNull);
		Assert.IsNull(withNull.Data);
		Assert.IsNotNull(without);
		Assert.IsNull(without.Data);
	}

	[TestMethod]
	public void Serialize_WritesTheDataMemberAndOmitsANullOne()
	{
		JsonElement data = JsonSerializer.SerializeToElement(new { id = 7 });

		Assert.AreEqual("""{"label":"print","data":{"id":7}}""", JsonSerializer.Serialize(new CompletionItemPayload { Label = "print", Data = data }));
		Assert.AreEqual("""{"label":"print"}""", JsonSerializer.Serialize(new CompletionItemPayload { Label = "print" }));
	}

	[TestMethod]
	public void Deserialize_ListDefaultData_FillsOnlyTheItemsThatCarryNone()
	{
		CompletionResponse? response = JsonSerializer.Deserialize<CompletionResponse>(
			"""
			{
			  "itemDefaults": { "data": { "origin": "defaults" } },
			  "items": [
			    { "label": "own", "data": { "origin": "item" } },
			    { "label": "bare" },
			    { "label": "nulled", "data": null }
			  ]
			}
			"""
		);

		Assert.IsNotNull(response);
		Assert.IsNotNull(response.Items);
		Assert.HasCount(3, response.Items);
		Assert.AreEqual("item", response.Items[0].Data!.Value.GetProperty("origin").GetString());
		Assert.AreEqual("defaults", response.Items[1].Data!.Value.GetProperty("origin").GetString());
		Assert.AreEqual("defaults", response.Items[2].Data!.Value.GetProperty("origin").GetString());
		Assert.IsTrue(response.Items.All(item => item.ExtensionData is null or { Count: 0 }));
	}
}
