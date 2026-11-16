using System.Text.Json.Nodes;

namespace Nickelony.Toolkit.Settings.Tests;

/// <summary>
/// Covers the three-way merge of the file, the document the store last saw and the document it saves.
/// </summary>
[TestClass]
public sealed class JsonDocumentMergerTests
{
	private static readonly IReadOnlySet<string> s_noSets = new HashSet<string>();

	private static JsonObject Object(string json) => (JsonObject)JsonNode.Parse(json)!;

	private static string Merge(string file, string known, string saved, params string[] sets) =>
		JsonDocumentMerger.Merge(file: Object(file), known: Object(known), saved: Object(saved), sets: new HashSet<string>(sets)).ToJsonString();

	[TestMethod]
	public void Merge_OfAValueOnlyTheSavedDocumentChanged_TakesTheSavedValue() =>
		Assert.AreEqual("""{"a":2,"b":5}""", Merge("""{"a":1,"b":5}""", """{"a":1,"b":5}""", """{"a":2,"b":5}"""));

	[TestMethod]
	public void Merge_OfAValueOnlyTheFileChanged_KeepsTheFileValue() =>
		Assert.AreEqual("""{"a":1,"b":9}""", Merge("""{"a":1,"b":9}""", """{"a":1,"b":5}""", """{"a":1,"b":5}"""));

	[TestMethod]
	public void Merge_OfAValueBothChanged_TakesTheSavedValue() => Assert.AreEqual("""{"a":2}""", Merge("""{"a":3}""", """{"a":1}""", """{"a":2}"""));

	[TestMethod]
	public void Merge_OfAPropertyOnlyTheFileHolds_KeepsIt() =>
		Assert.AreEqual("""{"a":1,"fromTheFuture":{"x":1}}""", Merge("""{"a":1,"fromTheFuture":{"x":1}}""", """{"a":1}""", """{"a":1}"""));

	[TestMethod]
	public void Merge_OfAPropertyTheSavedDocumentRemoved_DropsIt() =>
		Assert.AreEqual("""{"a":1}""", Merge("""{"a":1,"b":2}""", """{"a":1,"b":2}""", """{"a":1}"""));

	[TestMethod]
	public void Merge_OfAPropertyTheFileLacks_AddsTheSavedValue() =>
		Assert.AreEqual("""{"a":1,"b":2}""", Merge("""{"a":1}""", """{"a":1,"b":2}""", """{"a":1,"b":2}"""));

	[TestMethod]
	public void Merge_OfASetBothSidesAddedTo_HoldsBothAdditionsInTheOrderOfTheFile() =>
		Assert.AreEqual("""{"s":["x","theirs","mine"]}""", Merge("""{"s":["x","theirs"]}""", """{"s":["x"]}""", """{"s":["x","mine"]}""", "s"));

	[TestMethod]
	public void Merge_OfASetBothSidesRemovedFrom_DropsBothRemovals() =>
		Assert.AreEqual("""{"s":["c"]}""", Merge("""{"s":["b","c"]}""", """{"s":["a","b","c"]}""", """{"s":["a","c"]}""", "s"));

	[TestMethod]
	public void Merge_OfASetTheFileRemovedAMemberFrom_DoesNotBringItBack() =>
		Assert.AreEqual("""{"s":["a","b"]}""", Merge("""{"s":["a","b"]}""", """{"s":["a","b","c"]}""", """{"s":["a","b","c"]}""", "s"));

	[TestMethod]
	public void Merge_OfAListThatIsNoSet_TakesTheListOfTheSideThatChangedIt() =>
		Assert.AreEqual("""{"l":["z","y"]}""", Merge("""{"l":["a","b"]}""", """{"l":["a"]}""", """{"l":["z","y"]}"""));

	[TestMethod]
	public void Merge_OfANestedObject_MergesEntryByEntry()
	{
		Assert.AreEqual(
			"""{"m":{"k1":"mine","k2":"theirs","k3":"new"}}""",
			Merge("""{"m":{"k1":"v1","k2":"theirs"}}""", """{"m":{"k1":"v1","k2":"v2"}}""", """{"m":{"k1":"mine","k2":"v2","k3":"new"}}""")
		);
	}

	[TestMethod]
	public void Merge_OfANestedEntryTheFileRemoved_KeepsItRemovedUnlessTheSavedDocumentChangedIt()
	{
		Assert.AreEqual(
			"""{"m":{"k2":"edited"}}""",
			Merge("""{"m":{"k2":"v2"}}""", """{"m":{"k1":"v1","k2":"v2"}}""", """{"m":{"k1":"v1","k2":"edited"}}""")
		);
	}

	[TestMethod]
	public void Merge_OfANestedEntryTheFileRemovedAndTheSavedDocumentChanged_RestoresTheSavedEntry()
	{
		Assert.AreEqual(
			"""{"m":{"k2":"v2","k1":"mine"}}""",
			Merge("""{"m":{"k2":"v2"}}""", """{"m":{"k1":"v1","k2":"v2"}}""", """{"m":{"k1":"mine","k2":"v2"}}""")
		);
	}

	[TestMethod]
	public void Merge_ThatNamesNoSets_MergesAListAsOneValue()
	{
		Assert.AreEqual(
			"""{"s":["x","mine"]}""",

			JsonDocumentMerger
				.Merge(
					file: Object("""{"s":["x","theirs"]}"""),
					known: Object("""{"s":["x"]}"""),
					saved: Object("""{"s":["x","mine"]}"""),
					sets: s_noSets
				)
				.ToJsonString()
		);
	}

	[TestMethod]
	public void Merge_DoesNotShareNodesWithItsInputs()
	{
		JsonObject file = Object("""{"o":{"x":1}}""");
		JsonObject saved = Object("""{"o":{"x":2}}""");

		JsonObject merged = JsonDocumentMerger.Merge(file, known: Object("""{"o":{"x":1}}"""), saved, sets: s_noSets);

		Assert.AreEqual(2, (int)merged["o"]!["x"]!);
		Assert.AreEqual(2, (int)saved["o"]!["x"]!, "The merge leaves the saved document as it was.");
		Assert.AreEqual(1, (int)file["o"]!["x"]!, "The merge leaves the file as it was.");
	}
}
