namespace Nickelony.Toolkit.FuzzyMatching.Tests;

[TestClass]
public sealed class ApproximateMatchTests
{
	[TestMethod]
	public void Constructor_DistanceAndRange_AreExposed()
	{
		var match = new ApproximateMatch(2, new MatchRange(3, 4));

		Assert.AreEqual(2, match.Distance);
		Assert.AreEqual(new MatchRange(3, 4), match.Range);
	}

	[TestMethod]
	public void Constructor_NegativeDistance_Throws()
		=> Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new ApproximateMatch(-1, new MatchRange(0, 0)));

	[TestMethod]
	public void Default_IsAnExactOccurrenceInAnEmptyRange_LikeTheResultOfAnEmptyQuery()
	{
		Assert.AreEqual(0, default(ApproximateMatch).Distance);
		Assert.AreEqual(new MatchRange(0, 0), default(ApproximateMatch).Range);
		Assert.AreEqual(default(ApproximateMatch), ApproximateMatcher.Find(string.Empty, "level map", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Equals_SameDistanceAndRange_AreEqual()
		=> Assert.AreEqual(new ApproximateMatch(1, new MatchRange(2, 3)), new ApproximateMatch(1, new MatchRange(2, 3)));
}
