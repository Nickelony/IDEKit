namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class LinkedEditingRangesResponseTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRangesAndTheWordPattern()
	{
		LinkedEditingRangesResponse response = WireJsonTestHelpers.Deserialize<LinkedEditingRangesResponse>(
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

		Assert.HasCount(2, response.Ranges!);
		Assert.AreEqual(new RangePayload(new PositionPayload(2, 2), new PositionPayload(2, 5)), response.Ranges![1]);
		Assert.AreEqual("[a-z]+", response.WordPattern);
	}

	[TestMethod]
	public void Deserialize_KeepsAMissingMemberAsNull()
	{
		LinkedEditingRangesResponse response = WireJsonTestHelpers.Deserialize<LinkedEditingRangesResponse>("{}");

		Assert.IsNull(response.Ranges);
		Assert.IsNull(response.WordPattern);
	}
}
