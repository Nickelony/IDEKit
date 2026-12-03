namespace Nickelony.Toolkit.FuzzyMatching.Tests;

[TestClass]
public sealed class FuzzyCandidateComparerTests
{
	private sealed record Entry(string Label, string? Description, FuzzyCandidate Candidate, int Recency = 0);

	private static Entry Match(FuzzyMatcher matcher, string label, string? description = null, int recency = 0)
	{
		Assert.IsTrue(matcher.TryMatch(label, description, out FuzzyMatch match));
		return new Entry(label, description, Candidate: new FuzzyCandidate(label, description, match), recency);
	}

	private static FuzzyCandidateComparer<Entry> ComparerOf(IComparer<Entry>? tieBreaker = null) => new(entry => entry.Candidate, tieBreaker);

	private static string[] Order(IEnumerable<Entry> entries, IComparer<Entry> comparer) =>
		[.. entries.OrderBy(entry => entry, comparer).Select(entry => entry.Label)];

	[TestMethod]
	public void Compare_ALabelPrefixOutranksALabelMatch()
	{
		var matcher = new FuzzyMatcher("form");

		Entry[] entries = [Match(matcher, "Reformat"), Match(matcher, "Format")];

		Assert.AreSequenceEqual(["Format", "Reformat"], Order(entries, ComparerOf()));
	}

	[TestMethod]
	public void Compare_AShorterLabelOutranksALongerOne()
	{
		var matcher = new FuzzyMatcher("doc");

		Entry[] entries = [Match(matcher, "docs and more"), Match(matcher, "docs")];

		Assert.AreSequenceEqual(["docs", "docs and more"], Order(entries, ComparerOf()));
	}

	[TestMethod]
	public void Compare_TheTieBreaker_RunsBetweenTheScoreAndTheOtherRules()
	{
		var matcher = new FuzzyMatcher("doc");

		Entry[] entries = [Match(matcher, "docs", recency: 5), Match(matcher, "docx", recency: 1)];
		var byRecency = Comparer<Entry>.Create((left, right) => left.Recency.CompareTo(right.Recency));

		// The label that sorts first wins without a tie-breaker, and the lower recency wins with one.
		Assert.AreSequenceEqual(["docs", "docx"], Order(entries, ComparerOf()));
		Assert.AreSequenceEqual(["docx", "docs"], Order(entries, ComparerOf(byRecency)));
	}

	[TestMethod]
	public void Compare_TheTieBreaker_NeverOutranksTheKindOrTheScore()
	{
		var matcher = new FuzzyMatcher("form");

		Entry[] entries = [Match(matcher, "Reformat", recency: 0), Match(matcher, "Format", recency: 9)];
		var byRecency = Comparer<Entry>.Create((left, right) => left.Recency.CompareTo(right.Recency));

		Assert.AreSequenceEqual(["Format", "Reformat"], Order(entries, ComparerOf(byRecency)));
	}

	[TestMethod]
	public void Compare_TheSameCandidate_IsEqual()
	{
		var matcher = new FuzzyMatcher("a");
		Entry entry = Match(matcher, "alpha");

		Assert.AreEqual(0, ComparerOf().Compare(entry, entry));
	}

	[TestMethod]
	public void Compare_NullItems_OrderFirst()
	{
		var matcher = new FuzzyMatcher("a");
		Entry entry = Match(matcher, "alpha");

		Assert.IsLessThan(0, ComparerOf().Compare(null, entry));
		Assert.IsGreaterThan(0, ComparerOf().Compare(entry, null));
		Assert.AreEqual(0, ComparerOf().Compare(null, null));
	}

	[TestMethod]
	public void Constructor_NullSelector_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new FuzzyCandidateComparer<Entry>(null!));

	[TestMethod]
	public void FuzzyCandidate_FromAMatch_TakesTheSpanOfTheRanges()
	{
		var matcher = new FuzzyMatcher("fmtdoc");

		Assert.IsTrue(matcher.TryMatch("Format Document", description: null, out FuzzyMatch match));

		var candidate = new FuzzyCandidate("Format Document", description: null, match);

		Assert.AreEqual(match.Score, candidate.Score);
		Assert.AreEqual(match.Kind, candidate.Kind);
		Assert.AreEqual(new MatchRange(0, 10), candidate.Extent.Label);
		Assert.AreEqual(default, candidate.Extent.Description);
	}

	[TestMethod]
	public void FuzzyCandidate_FromTheScore_AgreesWithTheExtentOfTheMatch()
	{
		var matcher = new FuzzyMatcher("src doc");

		int score = matcher.Score(label: "Document", description: "src/docs", out FuzzyMatchKind kind, out FuzzyMatchExtent extent);

		Assert.IsTrue(matcher.TryMatch("Document", "src/docs", out FuzzyMatch match));

		Assert.AreEqual(
			new FuzzyCandidate(label: "Document", description: "src/docs", score, kind, extent),
			new FuzzyCandidate("Document", "src/docs", match)
		);
	}

	[TestMethod]
	public void FuzzyCandidate_NullLabel_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FuzzyCandidate(null!, description: null, default));

	[TestMethod]
	public void FuzzyMatcher_IsAnIFuzzyMatcher_AndAHostMatcherBuildsAMatch()
	{
		IFuzzyMatcher matcher = new FuzzyMatcher("a");

		Assert.IsFalse(matcher.IsEmpty);
		Assert.IsTrue(matcher.TryMatch("alpha", description: null, out FuzzyMatch match));
		Assert.AreEqual(match.Score, matcher.Score(label: "alpha", description: null, kind: out _, extent: out _));

		var built = new FuzzyMatch(score: 3, kind: FuzzyMatchKind.Label, labelRanges: [new MatchRange(0, 1)], descriptionRanges: []);
		var extent = new FuzzyMatchExtent(new MatchRange(0, 1), default);

		Assert.AreEqual(3, built.Score);
		Assert.AreEqual(1, extent.Label.Length);
	}
}
