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
	public void Split_ARangeThatEndsBetweenTheHalvesOfASurrogatePair_KeepsThePairWhole() =>
		Assert.AreSequenceEqual([("\U0001F600", true), ("x", false)], HighlightSplitter.Split("\U0001F600x", [new MatchRange(0, 1)]));

	[TestMethod]
	public void Split_ARangeThatStartsBetweenTheHalvesOfASurrogatePair_KeepsThePairWhole() =>
		Assert.AreSequenceEqual([("x", false), ("\U0001F601", true)], HighlightSplitter.Split("x\U0001F601", [new MatchRange(2, 1)]));

	[TestMethod]
	public void Split_TwoRangesOnTheHalvesOfOnePair_MarkThePairOnce() =>
		Assert.AreSequenceEqual([("\U0001F600", true), ("x", false)], HighlightSplitter.Split("\U0001F600x", [new MatchRange(0, 1), new MatchRange(1, 1)]));

	[TestMethod]
	public void Split_ALoneSurrogate_IsNotMovedToAPair() =>
		Assert.AreSequenceEqual([("a", false), ("\uDE01", true)], HighlightSplitter.Split("a\uDE01", [new MatchRange(1, 1)]));

	[TestMethod]
	[DataRow("\U0001F601", "\U0001F600x\U0001F601")]
	[DataRow("a\U0001F601", "a\U0001F600 \U0001F601")]
	[DataRow("x\U0001F601", "\U0001F600x\U0001F602\U0001F601")]
	[DataRow("\U0001F600\U0001F601", "\U0001F600 b \U0001F601")]
	public void Split_TheRangesOfAMatchOverSurrogatePairs_YieldRunsWithoutALoneSurrogate(string query, string label)
	{
		foreach (FuzzyMatchMode mode in new[] { FuzzyMatchMode.Text, FuzzyMatchMode.Path })
		{
			Assert.IsTrue(new FuzzyMatcher(query, mode).TryMatch(label, null, out FuzzyMatch match));

			IReadOnlyList<(string Text, bool IsBold)> runs = HighlightSplitter.Split(label, match.LabelRanges);

			Assert.AreEqual(label, string.Concat(runs.Select(run => run.Text)));

			foreach ((string runText, _) in runs)
				Assert.IsTrue(IsWellFormed(runText), $"The run '{runText}' of {mode} holds half of a surrogate pair.");
		}
	}

	private static bool IsWellFormed(string text)
	{
		for (int index = 0; index < text.Length; index++)
		{
			if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
				index++;
			else if (char.IsSurrogate(text[index]))
				return false;
		}

		return true;
	}

	[TestMethod]
	public void Split_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => HighlightSplitter.Split(null!, []));
		Assert.ThrowsExactly<ArgumentNullException>(() => HighlightSplitter.Split("a", null!));
	}
}
