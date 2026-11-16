using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class DocumentHighlightPayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheRangeAndTheOptionalKind()
	{
		DocumentHighlightPayload[] highlights = WireJsonTestHelpers.Deserialize<DocumentHighlightPayload[]>(
			"""
			[
			  { "range": { "start": { "line": 0, "character": 6 }, "end": { "line": 0, "character": 11 } }, "kind": 3 },
			  { "range": { "start": { "line": 1, "character": 0 }, "end": { "line": 1, "character": 5 } } }
			]
			"""
		);

		Assert.HasCount(2, highlights);
		Assert.AreEqual(new RangePayload(new PositionPayload(0, 6), new PositionPayload(0, 11)), highlights[0].Range);
		Assert.AreEqual(3, highlights[0].Kind);
		Assert.IsNull(highlights[1].Kind);
	}

	[TestMethod]
	public void Deserialize_AnOccurrenceWithoutARange_KeepsTheRangeNullInsteadOfFailingTheResponse()
	{
		DocumentHighlightPayload[] highlights = WireJsonTestHelpers.Deserialize<DocumentHighlightPayload[]>("""[ { "kind": 2 } ]""");
		Assert.IsNull(Assert.ContainsSingle(highlights).Range);
	}

	[TestMethod]
	public void Serialize_LeavesAnAbsentKindOut()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new DocumentHighlightPayload(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 1)))
		);

		Assert.IsTrue(element.TryGetProperty("range", out _));
		Assert.IsFalse(element.TryGetProperty("kind", out _));
	}
}
