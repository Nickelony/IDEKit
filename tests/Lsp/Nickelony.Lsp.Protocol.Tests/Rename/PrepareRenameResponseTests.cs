using System.Text.Json;

namespace Nickelony.Lsp.Protocol.Tests;

[TestClass]
public sealed class PrepareRenameResponseTests
{
	[TestMethod]
	public void Deserialize_ARangeWithAPlaceholder_ReadsBoth()
	{
		PrepareRenameResponse? response = Deserialize(
			"""{ "range": { "start": { "line": 1, "character": 4 }, "end": { "line": 1, "character": 9 } }, "placeholder": "total" }"""
		);

		Assert.IsNotNull(response);
		Assert.AreEqual(new RangePayload(new PositionPayload(1, 4), new PositionPayload(1, 9)), response.Range);
		Assert.AreEqual("total", response.Placeholder);
		Assert.IsFalse(response.DefaultBehavior);
	}

	[TestMethod]
	public void Deserialize_ABareRange_ReadsTheRangeAlone()
	{
		PrepareRenameResponse? response = Deserialize("""{ "start": { "line": 0, "character": 2 }, "end": { "line": 0, "character": 5 } }""");

		Assert.IsNotNull(response);
		Assert.AreEqual(new RangePayload(new PositionPayload(0, 2), new PositionPayload(0, 5)), response.Range);
		Assert.IsNull(response.Placeholder);
	}

	[TestMethod]
	public void Deserialize_TheDefaultBehaviorAnswer_SetsTheFlag()
	{
		PrepareRenameResponse? response = Deserialize("""{ "defaultBehavior": true }""");

		Assert.IsNotNull(response);
		Assert.IsTrue(response.DefaultBehavior);
		Assert.IsNull(response.Range);
	}

	[TestMethod]
	[DataRow("""{ "defaultBehavior": false }""", DisplayName = "Default behavior declined")]
	[DataRow("""{ "unrelated": 1 }""", DisplayName = "Unknown object")]
	[DataRow("""[ 1, 2 ]""", DisplayName = "Array")]
	[DataRow("""7""", DisplayName = "Number")]
	[DataRow("""{ "start": { "line": 3, "character": 4 }, "end": { "line": 1, "character": 0 } }""", DisplayName = "Reversed bare range")]
	[DataRow("""{ "range": { "start": { "line": -1, "character": 0 }, "end": { "line": 0, "character": 0 } } }""", DisplayName = "Negative range")]
	[DataRow("""{ "start": { "line": 3, "character": 4 } }""", DisplayName = "Bare range without an end")]
	public void Deserialize_AnAnswerOfNoUsableShape_NamesNoRange(string json)
	{
		PrepareRenameResponse? response = Deserialize(json);

		Assert.IsNotNull(response);
		Assert.IsNull(response.Range);
		Assert.IsFalse(response.DefaultBehavior);
	}

	[TestMethod]
	[DataRow("""{ "range": { "start": { "line": 1, "character": 4 } }, "placeholder": "total" }""", DisplayName = "A range member without an end")]
	[DataRow("""{ "range": { "start": { "line": 1, "character": 4 }, "end": 5 }, "placeholder": "total" }""", DisplayName = "A range member with a malformed end")]
	public void Deserialize_ARangeMemberWithoutAUsableEnd_ReadsAnEmptyRangeAtItsStart(string json)
	{
		PrepareRenameResponse? response = Deserialize(json);

		Assert.IsNotNull(response);
		Assert.AreEqual(new RangePayload(new PositionPayload(1, 4), new PositionPayload(1, 4)), response.Range);
		Assert.AreEqual("total", response.Placeholder);
	}

	[TestMethod]
	public void Deserialize_Null_ReturnsNull() => Assert.IsNull(Deserialize("null"));

	[TestMethod]
	public void Serialize_ARangeWithAPlaceholder_WritesTheObjectForm()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new PrepareRenameResponse { Range = new RangePayload(new PositionPayload(1, 2), new PositionPayload(1, 3)), Placeholder = "x" }
		);

		Assert.AreEqual("x", element.GetProperty("placeholder").GetString());
		Assert.AreEqual(2, element.GetProperty("range").GetProperty("start").GetProperty("character").GetInt32());
	}

	[TestMethod]
	public void Serialize_ARangeAlone_WritesTheBareRange()
	{
		JsonElement element = JsonSerializer.SerializeToElement(
			new PrepareRenameResponse { Range = new RangePayload(new PositionPayload(1, 2), new PositionPayload(1, 3)) }
		);

		Assert.AreEqual(3, element.GetProperty("end").GetProperty("character").GetInt32());
		Assert.IsFalse(element.TryGetProperty("range", out _));
	}

	[TestMethod]
	public void Serialize_TheDefaultBehavior_WritesTheFlag()
	{
		JsonElement element = JsonSerializer.SerializeToElement(new PrepareRenameResponse { DefaultBehavior = true });
		Assert.IsTrue(element.GetProperty("defaultBehavior").GetBoolean());
	}

	private static PrepareRenameResponse? Deserialize(string json) => JsonSerializer.Deserialize<PrepareRenameResponse>(json);
}
