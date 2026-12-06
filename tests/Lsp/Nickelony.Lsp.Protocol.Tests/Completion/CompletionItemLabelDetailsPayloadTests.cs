using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class CompletionItemLabelDetailsPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheDetailAndTheDescription()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(
			"""{ "label": "print", "labelDetails": { "detail": "(value)", "description": "System.Console" } }"""
		);

		Assert.IsNotNull(item);
		Assert.AreEqual(new CompletionItemLabelDetailsPayload("(value)", "System.Console"), item.LabelDetails);
	}

	[TestMethod]
	public void Deserialize_WithOneMemberMissing_LeavesItNull()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(
			"""{ "label": "print", "labelDetails": { "detail": "(value)" } }"""
		);

		Assert.IsNotNull(item);
		Assert.AreEqual("(value)", item.LabelDetails?.Detail);
		Assert.IsNull(item.LabelDetails?.Description);
	}

	[TestMethod]
	public void Deserialize_WithoutLabelDetails_LeavesThemNull()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>("""{ "label": "print" }""");

		Assert.IsNotNull(item);
		Assert.IsNull(item.LabelDetails);
	}

	[TestMethod]
	public void Deserialize_KeepsLabelDetailsOutOfTheExtensionData()
	{
		CompletionItemPayload? item = JsonSerializer.Deserialize<CompletionItemPayload>(
			"""{ "label": "print", "labelDetails": { "detail": "(value)" }, "data": 1 }"""
		);

		Assert.IsNotNull(item);
		Assert.IsNotNull(item.Data);
		Assert.AreEqual(1, item.Data.Value.GetInt32());
		Assert.IsTrue(item.ExtensionData is null or { Count: 0 });
	}

	[TestMethod]
	public void Serialize_WritesOnlyTheMembersThatAreSet()
	{
		string json = JsonSerializer.Serialize(
			new CompletionItemPayload { Label = "print", LabelDetails = new CompletionItemLabelDetailsPayload("(value)") }
		);

		Assert.AreEqual("""{"label":"print","labelDetails":{"detail":"(value)"}}""", json);
	}
}
