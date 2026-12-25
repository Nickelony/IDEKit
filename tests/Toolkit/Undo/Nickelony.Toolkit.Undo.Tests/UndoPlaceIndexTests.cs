namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Compares the two structures that find overlapping places without a walk with the walk over all changes that they stand for.
/// </summary>
[TestClass]
public sealed class UndoPlaceIndexTests
{
	// Short names of which one begins with another, and one that sorts before the slash, so every order of the paths occurs.
	private static readonly string[] s_names = ["a", "ab", "a b", "b"];

	[TestMethod]
	public void ThePlacesOfSteps_AnswerAsTheWalkOverTheirChanges()
	{
		Random random = new(7);
		UndoStepList list = new(UndoHistoryOptions.Default, sequence: 1);

		for (int round = 0; round < 3000; round++)
		{
			UndoChange[] mine = CreateChanges(random, list);
			UndoChange[] others = CreateChanges(random, list);
			UndoChange single = CreateChanges(random, list)[0];

			UndoPlaceIndex index = new(list, mine);
			UndoPlaceSet held = new();

			foreach (UndoChange change in mine)
				held.Add(change.Places);

			string text = $"round {round}: {Show(mine)} and {Show(others)}, {Show([single])}";

			Assert.AreEqual(mine.Any(change => change.LiesOver(single)), index.HasAfter(single.Places, single.First), text);
			Assert.AreEqual(mine.Any(single.LiesOver), index.HasBefore(single.Places, single.Last), text);
			Assert.AreEqual(mine.Any(change => others.Any(change.LiesOver)), index.LiesOver(new UndoPlaceIndex(list, others)), text);
			Assert.AreEqual(mine.Any(change => change.Places.Overlaps(single.Places)), held.Overlaps(single.Places), text);
		}
	}

	[TestMethod]
	public void Covers_AnswersAsTheWalkOverAllPaths()
	{
		Random random = new(11);

		for (int round = 0; round < 3000; round++)
		{
			UndoPlaces places = CreatePlaces(random);
			UndoPlaces others = CreatePlaces(random);

			bool isCovered = others.PathsOrRoot.All(path => places.PathsOrRoot.Any(mine => mine.Length == 0 || path == mine || path.StartsWith(mine + "/", StringComparison.Ordinal)));
			Assert.AreEqual(isCovered, places.Covers(others), $"{places} and {others}");
		}
	}

	private static UndoChange[] CreateChanges(Random random, UndoStepList list) =>
	[
		.. Enumerable.Range(0, random.Next(1, 6)).Select(_ =>
		{
			int first = random.Next(20);

			return new UndoChange(new RecordingUndoEntry("change") { Places = CreatePlaces(random) }, [list], static _ => { })
			{
				First = first,
				Last = first + random.Next(4),
			};
		}),
	];

	private static UndoPlaces CreatePlaces(Random random) => random.Next(12) == 0
		? UndoPlaces.Everything
		: UndoPlaces.Of([.. Enumerable.Range(0, random.Next(1, 4)).Select(_ => string.Join('/', random.GetItems(s_names, random.Next(1, 4))))]);

	private static string Show(IEnumerable<UndoChange> changes) => string.Join(" + ", changes.Select(change => $"{change.First}-{change.Last} {change.Places}"));
}
