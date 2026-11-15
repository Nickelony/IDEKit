using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.TreeList.Tests;

[TestClass]
public sealed class TreeListFilterMatcherTests
{
	private static TreeListFilterMatcher Create(string text, TreeListFilterMode mode) => new(new TreeListFilterQuery(text, mode));

	[TestMethod]
	public void Substring_ScoresAMatchAtTheStartAboveOneInsideTheLabel()
	{
		TreeListFilterMatcher matcher = Create("rea", TreeListFilterMode.Substring);

		Assert.AreEqual(0, matcher.Score("Reform"));
		Assert.IsGreaterThan(0, matcher.Score("Spread"));
		Assert.IsGreaterThan(matcher.Score("Spread"), matcher.Score("Readme"));
		Assert.AreEqual(0, matcher.Score("license"));
	}

	[TestMethod]
	public void Substring_IgnoresCase_AndReportsTheRangeOfTheText()
	{
		TreeListFilterMatcher matcher = Create("DOC", TreeListFilterMode.Substring);

		Assert.IsTrue(matcher.TryMatch("Format Document", out FuzzyMatch match));
		Assert.AreEqual(FuzzyMatchKind.Label, match.Kind);
		Assert.AreSequenceEqual([new MatchRange(7, 3)], match.LabelRanges);
		Assert.IsEmpty(match.DescriptionRanges);

		Assert.IsTrue(Create("doc", TreeListFilterMode.Substring).TryMatch("docs", out FuzzyMatch prefix));
		Assert.AreEqual(FuzzyMatchKind.LabelPrefix, prefix.Kind);
	}

	[TestMethod]
	public void Fuzzy_MatchesTheCharactersInOrder_AndReportsOneRangePerRun()
	{
		TreeListFilterMatcher matcher = Create("fmtdoc", TreeListFilterMode.Fuzzy);

		Assert.IsTrue(matcher.TryMatch("Format Document", out FuzzyMatch match));
		Assert.AreSequenceEqual([new MatchRange(0, 1), new MatchRange(3, 1), new MatchRange(5, 1), new MatchRange(7, 3)], match.LabelRanges);
		Assert.IsGreaterThan(0, matcher.Score("Format Document"));
		Assert.AreEqual(0, matcher.Score("Document Format"));
	}

	[TestMethod]
	public void Fuzzy_ScoresALabelThatStartsWithTheTextAboveOneThatHoldsItInside()
	{
		TreeListFilterMatcher matcher = Create("for", TreeListFilterMode.Fuzzy);
		Assert.IsGreaterThan(matcher.Score("Reform"), matcher.Score("Format"));
	}

	[TestMethod]
	[DataRow(TreeListFilterMode.Substring)]
	[DataRow(TreeListFilterMode.Fuzzy)]
	public void AnEmptyText_MatchesNoLabel(TreeListFilterMode mode)
	{
		TreeListFilterMatcher matcher = Create(string.Empty, mode);

		Assert.AreEqual(0, matcher.Score("anything"));
		Assert.IsFalse(matcher.TryMatch("anything", out FuzzyMatch match));
		Assert.AreEqual(default, match);
	}

	[TestMethod]
	public void TheArguments_AreChecked()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new TreeListFilterMatcher(null!));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => Create("a", (TreeListFilterMode)7));

		TreeListFilterMatcher matcher = Create("a", TreeListFilterMode.Substring);

		Assert.ThrowsExactly<ArgumentNullException>(() => matcher.Score(null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => matcher.TryMatch(null!, out _));
	}
}
