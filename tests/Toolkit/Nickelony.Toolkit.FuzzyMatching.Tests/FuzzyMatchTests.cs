namespace Nickelony.Toolkit.FuzzyMatching.Tests;

[TestClass]
public sealed class FuzzyMatchTests
{
	[TestMethod]
	public void Constructor_ScoreKindAndRanges_AreExposed()
	{
		MatchRange[] label = [new MatchRange(0, 2)];
		MatchRange[] description = [new MatchRange(1, 3)];

		var match = new FuzzyMatch(score: 7, kind: FuzzyMatchKind.Label, labelRanges: label, descriptionRanges: description);

		Assert.AreEqual(7, match.Score);
		Assert.AreEqual(FuzzyMatchKind.Label, match.Kind);
		Assert.AreSequenceEqual(label, [.. match.LabelRanges]);
		Assert.AreSequenceEqual(description, [.. match.DescriptionRanges]);
	}

	[TestMethod]
	public void Constructor_NoneOrUndefinedKind_Throws()
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new FuzzyMatch(score: 1, kind: FuzzyMatchKind.None, labelRanges: [], descriptionRanges: [])
		);

		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new FuzzyMatch(score: 1, kind: (FuzzyMatchKind)99, labelRanges: [], descriptionRanges: [])
		);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	[DataRow(int.MinValue)]
	public void Constructor_ScoreThatIsNotPositive_Throws(int score)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new FuzzyMatch(score, kind: FuzzyMatchKind.Label, labelRanges: [], descriptionRanges: [])
		);
	}

	[TestMethod]
	public void Constructor_NullRanges_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FuzzyMatch(score: 1, kind: FuzzyMatchKind.Label, labelRanges: null!, descriptionRanges: [])
		);

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FuzzyMatch(score: 1, kind: FuzzyMatchKind.Label, labelRanges: [], descriptionRanges: null!)
		);
	}

	[TestMethod]
	public void Default_HoldsEmptyListsAndNoKind()
	{
		FuzzyMatch match = default;

		Assert.IsEmpty(match.LabelRanges);
		Assert.IsEmpty(match.DescriptionRanges);
		Assert.AreEqual(0, match.Score);
		Assert.AreEqual(FuzzyMatchKind.None, match.Kind);
	}

	[TestMethod]
	public void Equals_SameScoreKindAndLists_AreEqual()
	{
		MatchRange[] label = [new MatchRange(0, 1)];

		var match = new FuzzyMatch(score: 3, kind: FuzzyMatchKind.Label, labelRanges: label, descriptionRanges: []);
		var same = new FuzzyMatch(score: 3, kind: FuzzyMatchKind.Label, labelRanges: label, descriptionRanges: []);
		var other = new FuzzyMatch(score: 3, kind: FuzzyMatchKind.Description, labelRanges: label, descriptionRanges: []);

		Assert.AreEqual(match, same);
		Assert.AreNotEqual(match, other);
	}
}
