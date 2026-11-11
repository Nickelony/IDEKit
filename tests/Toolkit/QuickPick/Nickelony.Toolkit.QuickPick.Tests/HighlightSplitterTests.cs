using Nickelony.Toolkit.FuzzyMatching;

namespace Nickelony.Toolkit.QuickPick.Tests;

[TestClass]
public sealed class HighlightSplitterTests
{
	[TestMethod]
	public void Split_RangesInsideTheText_CutsBoldAndPlainRuns()
	{
		IReadOnlyList<(string Text, bool IsBold)> runs = HighlightSplitter.Split("Format Document", [new MatchRange(0, 1), new MatchRange(7, 3)]);
		Assert.AreSequenceEqual([("F", true), ("ormat ", false), ("Doc", true), ("ument", false)], runs);
	}

	[TestMethod]
	public void Split_NoRanges_ReturnsTheWholeTextAsOnePlainRun() =>
		Assert.AreSequenceEqual([("plain", false)], HighlightSplitter.Split("plain", []));

	[TestMethod]
	public void Split_EmptyText_HasNoRun() => Assert.IsEmpty(HighlightSplitter.Split(string.Empty, [new MatchRange(0, 3)]));

	[TestMethod]
	public void Split_ARangeThatRunsPastTheEnd_IsClampedToTheText() =>
		Assert.AreSequenceEqual([("ab", false), ("cd", true)], HighlightSplitter.Split("abcd", [new MatchRange(2, 50)]));

	[TestMethod]
	public void Split_ARangeThatStartsPastTheEnd_AddsNoBoldRun() =>
		Assert.AreSequenceEqual([("abcd", false)], HighlightSplitter.Split("abcd", [new MatchRange(9, 2)]));

	[TestMethod]
	public void Split_OverlappingRanges_DoNotRepeatText()
	{
		Assert.AreSequenceEqual([("abc", true), ("d", true), ("e", false)], HighlightSplitter.Split("abcde", [new MatchRange(0, 3), new MatchRange(1, 3)]));
	}

	[TestMethod]
	public void Split_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => HighlightSplitter.Split(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => HighlightSplitter.Split("a", null!));
	}
}
