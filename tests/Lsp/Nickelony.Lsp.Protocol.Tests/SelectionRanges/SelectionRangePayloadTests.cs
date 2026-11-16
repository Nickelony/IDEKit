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
	public void Deserialize_ADeepChainOnAThreadWithASmallStack_ReadsEveryStep()
	{
		const int depth = 490;
		const string range = """{ "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }""";

		string chain = "{ \"range\": " + range + " }";

		for (int level = 1; level < depth; level++)
			chain = "{ \"range\": " + range + ", \"parent\": " + chain + " }";

		string json = "[" + chain + "]";

		// A server decides the depth of its answer, and a host reads it on any thread, so a stack that holds one frame set for each step
		// must not be what the read needs. The stack is a fraction of the one of a default thread.
		int steps = 0;
		Exception? failure = null;

		var thread = new Thread(
			() =>
			{
				try
				{
					SelectionRangePayload? step = WireJsonTestHelpers.Deserialize<SelectionRangePayload[]>(json)[0];

					for (; step is not null; step = step.Parent)
						steps++;
				}
				catch (Exception exception)
				{
					failure = exception;
				}
			},

			maxStackSize: 256 * 1024
		);

		thread.Start();
		thread.Join();

		Assert.IsNull(failure, failure?.ToString());
		Assert.AreEqual(depth, steps);
	}

	[TestMethod]
	[DataRow("""[ { "range": 5 } ]""", DisplayName = "A range that is not an object")]
	[DataRow(
		"""[ { "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }, "parent": 7 } ]""",
		DisplayName = "A parent that is not an object"
	)]
	[DataRow("""[ 3 ]""", DisplayName = "A chain that is not an object")]
	[DataRow(
		"""[ { "range": { "start": { "line": 0, "character": 0 }, "end": { "line": 0, "character": 1 } }, "parent": { "range": "x" } } ]""",
		DisplayName = "A malformed step in the middle"
	)]
	public void Deserialize_AMalformedStep_AnswersAnEmptyChainForThatPositionOnly(string json)
	{
		SelectionRangePayload[] chains = WireJsonTestHelpers.Deserialize<SelectionRangePayload[]>(json);

		SelectionRangePayload chain = Assert.ContainsSingle(chains);

		Assert.IsNull(chain.Range);
		Assert.IsNull(chain.Parent);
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
