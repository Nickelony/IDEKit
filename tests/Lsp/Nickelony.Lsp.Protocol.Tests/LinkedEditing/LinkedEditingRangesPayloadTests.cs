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
}
