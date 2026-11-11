namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class LinkedEditingRangesPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRangesAndTheWordPattern()
	{
		LinkedEditingRangesPayload payload = WireJsonTestHelpers.Deserialize<LinkedEditingRangesPayload>(
			"""
			{
			  "ranges": [
			    { "start": { "line": 0, "character": 1 }, "end": { "line": 0, "character": 4 } },
			    { "start": { "line": 2, "character": 2 }, "end": { "line": 2, "character": 5 } }
			  ],
			  "wordPattern": "[a-z]+"
			}
			"""
		);

		Assert.HasCount(2, payload.Ranges!);
		Assert.AreEqual(new RangePayload(new PositionPayload(2, 2), new PositionPayload(2, 5)), payload.Ranges![1]);
		Assert.AreEqual("[a-z]+", payload.WordPattern);
	}

	[TestMethod]
	public void Deserialize_KeepsAMissingMemberAsNull()
	{
		LinkedEditingRangesPayload payload = WireJsonTestHelpers.Deserialize<LinkedEditingRangesPayload>("{}");

		Assert.IsNull(payload.Ranges);
		Assert.IsNull(payload.WordPattern);
	}

	[TestMethod]
	[DataRow("true", true, DisplayName = "A boolean true")]
	[DataRow("false", false, DisplayName = "A boolean false")]
	[DataRow("{}", true, DisplayName = "An empty options object")]
	[DataRow("""{ "documentSelector": null }""", true, DisplayName = "Registration options")]
	[DataRow("null", false, DisplayName = "A JSON null")]
	public void ServerCapabilities_ReadTheLinkedEditingRangeProviderAsABooleanOrAnObject(string json, bool expected)
	{
		ServerCapabilities capabilities = WireJsonTestHelpers.Deserialize<ServerCapabilities>($$"""{ "linkedEditingRangeProvider": {{json}}, "hoverProvider": true }""");

		Assert.AreEqual(expected, capabilities.LinkedEditingRangeProvider?.IsSupported ?? false);
		Assert.IsTrue(capabilities.HoverProvider?.IsSupported);
	}
}
