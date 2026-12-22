namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoPlacesTests
{
	[TestMethod]
	[DataRow("rooms/3", "rooms/3", true)]
	[DataRow("rooms/3", "rooms/3/geometry", true)]
	[DataRow("rooms/3/objects/17", "rooms/3", true)]
	[DataRow("rooms/3", "rooms/30", false)]
	[DataRow("rooms/3", "rooms/4", false)]
	[DataRow("rooms/3/objects/17,rooms/4/objects/17", "rooms/4", true)]
	[DataRow("rooms/3/objects/17,rooms/4/objects/17", "rooms/3/objects/18,rooms/5", false)]
	[DataRow("a,c,e", "b,d,e/x", true)]
	[DataRow("a-b,a", "a/x", true)]
	[DataRow("Rooms/3", "rooms/3", false)]
	public void Overlaps_WhenAPathCoversOneOfTheOther(string left, string right, bool expected)
	{
		UndoPlaces first = UndoPlaces.Of(left.Split(','));
		UndoPlaces second = UndoPlaces.Of(right.Split(','));

		Assert.AreEqual(expected, first.Overlaps(second));
		Assert.AreEqual(expected, second.Overlaps(first));
	}

	[TestMethod]
	public void Everything_OverlapsAllOthers()
	{
		Assert.IsTrue(UndoPlaces.Everything.Overlaps(UndoPlaces.Everything));
		Assert.IsTrue(UndoPlaces.Everything.Overlaps(UndoPlaces.Of("rooms/3")));
		Assert.IsTrue(UndoPlaces.Of("rooms/3").Overlaps(UndoPlaces.Everything));

		Assert.IsTrue(UndoPlaces.Everything.IsEverything);
		Assert.IsEmpty(UndoPlaces.Everything.Paths);
		Assert.IsFalse(UndoPlaces.Of("rooms").IsEverything);
	}

	// A character that sorts before the slash must not put a path between another one and what it covers.
	[TestMethod]
	public void Overlaps_ComparesEveryPairOfPaths()
	{
		string[] paths = ["a", "a/b", "a-b", "a b", "a/b/c", "a-b/c", "a!", "ab", "b", "b/a"];

		foreach (string left in paths)
		{
			foreach (string right in paths)
			{
				bool expected = $"{left}/".StartsWith($"{right}/", StringComparison.Ordinal) || $"{right}/".StartsWith($"{left}/", StringComparison.Ordinal);

				Assert.AreEqual(expected, UndoPlaces.Of(left).Overlaps(UndoPlaces.Of(right)), $"{left} and {right}");

				string[] others = [.. paths.Where(path => path != right && !UndoPlaces.Of(path).Overlaps(UndoPlaces.Of(right)))];

				if (others.Length > 0)
					Assert.IsFalse(UndoPlaces.Of(others).Overlaps(UndoPlaces.Of(right)), $"{right} and the paths apart from it");

				Assert.IsTrue(UndoPlaces.Of([.. others, right]).Overlaps(UndoPlaces.Of(left)) || !expected, $"{left} and {right} among others");
			}
		}
	}

	[TestMethod]
	public void Paths_LeaveOutWhatAnotherPathCovers()
	{
		UndoPlaces places = UndoPlaces.Of("rooms/3/geometry", "rooms/4", "rooms/3", "rooms/3");

		Assert.AreSequenceEqual(["rooms/3", "rooms/4"], places.Paths);
		Assert.AreEqual("rooms/3, rooms/4", places.ToString());
		Assert.AreEqual("Everything", UndoPlaces.Everything.ToString());
	}

	[TestMethod]
	public void Union_CoversWhatEachCovers_AndEverythingWithEverything()
	{
		Assert.AreEqual("a, b/c", UndoPlaces.Union([UndoPlaces.Of("a/x"), UndoPlaces.Of("b/c"), UndoPlaces.Of("a")]).ToString());
		Assert.IsTrue(UndoPlaces.Union([UndoPlaces.Of("a"), UndoPlaces.Everything]).IsEverything);
	}

	[TestMethod]
	[DataRow("")]
	[DataRow(" ")]
	[DataRow("/rooms")]
	[DataRow("rooms/")]
	[DataRow("rooms//3")]
	public void Of_WithAPathThatNamesNothing_Throws(string path) => _ = Assert.Throws<ArgumentException>(() => UndoPlaces.Of("rooms", path));

	[TestMethod]
	public void Of_WithNoPath_Throws_BecauseSuchAChangeWouldDependOnNothing()
	{
		_ = Assert.Throws<ArgumentException>(() => UndoPlaces.Of());
		_ = Assert.Throws<ArgumentNullException>(() => UndoPlaces.Of(null!));
		_ = Assert.Throws<ArgumentException>(() => UndoPlaces.Of("rooms", null!));
	}
}
