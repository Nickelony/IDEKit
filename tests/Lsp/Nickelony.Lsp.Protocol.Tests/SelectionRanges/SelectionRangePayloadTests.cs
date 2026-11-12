using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class SelectionRangePayloadTests
{
	[TestMethod]
	public void Deserialize_ReadsTheChainOfParents()
	{
		SelectionRangePayload[] chains = WireJsonTestHelpers.Deserialize<SelectionRangePayload[]>(
			"""
			[
			  {
			    "range": { "start": { "line": 0, "character": 14 }, "end": { "line": 0, "character": 17 } },
			    "parent": { "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 18 } } }
			  }
			]
			"""
		);

		SelectionRangePayload inner = Assert.ContainsSingle(chains);

		Assert.AreEqual(new RangePayload(new PositionPayload(0, 14), new PositionPayload(0, 17)), inner.Range);
		Assert.AreEqual(new RangePayload(new PositionPayload(0, 0), new PositionPayload(0, 18)), inner.Parent?.Range);
		Assert.IsNull(inner.Parent?.Parent);
	}

	[TestMethod]
	[DataRow(70)]
	[DataRow(400)]
	public void Deserialize_AChainOfMoreThanSixtyFourParents_ReadsEveryStep(int depth)
	{
		const string range = """{ "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }""";

		string chain = "{ \"range\": " + range + " }";

		for (int level = 1; level < depth; level++)
			chain = "{ \"range\": " + range + ", \"parent\": " + chain + " }";

		SelectionRangePayload? step = Assert.ContainsSingle(WireJsonTestHelpers.Deserialize<SelectionRangePayload[]>("[" + chain + "]"));
		int steps = 0;

		for (; step is not null; step = step.Parent)
			steps++;

		Assert.AreEqual(depth, steps);
	}

	[TestMethod]
	public void Deserialize_AStepWithoutARange_KeepsTheRangeNullInsteadOfFailingTheResponse()
	{
		SelectionRangePayload[] chains = WireJsonTestHelpers.Deserialize<SelectionRangePayload[]>("""[ { "parent": null } ]""");
		Assert.IsNull(Assert.ContainsSingle(chains).Range);
	}

	[TestMethod]
	public void Serialize_SelectionRangeParams_UsesSpecPropertyNames()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new SelectionRangeParams(new TextDocumentIdentifier("file:///workspace/test.ext"), [new PositionPayload(1, 2), new PositionPayload(3, 4)])
		);

		JsonElement positions = element.GetProperty("positions");

		Assert.AreEqual("file:///workspace/test.ext", element.GetProperty("textDocument").GetProperty("uri").GetString());
		Assert.AreEqual(2, positions.GetArrayLength());
		Assert.AreEqual(4, positions[1].GetProperty("character").GetInt32());
	}
}
