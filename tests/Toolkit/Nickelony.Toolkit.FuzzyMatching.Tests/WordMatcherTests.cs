namespace Nickelony.Toolkit.FuzzyMatching.Tests;

/// <summary>
/// Pins the three forms of the match of the command palette: a prefix, the starts of words, and a contiguous substring.
/// </summary>
[TestClass]
public sealed class WordMatcherTests
{
	[TestMethod]
	public void TryMatch_NullQueryOrText_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => WordMatcher.TryMatch(null!, "text", out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => WordMatcher.TryMatch("query", null!, out _));
	}

	[TestMethod]
	public void TryMatch_PrefixOfTheText_MatchesTheWholePrefixIgnoringCase()
	{
		Assert.IsTrue(WordMatcher.TryMatch("FORM", "Format Document", out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(0, 4)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_StartsOfWords_MatchesTheFirstCharacterOfEachWord()
	{
		Assert.IsTrue(WordMatcher.TryMatch("tlc", "Toggle Line Comment", out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(0, 1), new MatchRange(7, 1), new MatchRange(12, 1)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_StartsOfWordsWithRunsInsideAWord_MergesTheRuns()
	{
		Assert.IsTrue(WordMatcher.TryMatch("gtdef", "Go To Definition", out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(0, 1), new MatchRange(3, 1), new MatchRange(6, 3)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_AWordStartThatNeedsBacktracking_StillMatches()
	{
		// The first word offers "a" twice, and only the second branch lets the next word supply the "b".
		Assert.IsTrue(WordMatcher.TryMatch("aab", "aac ab", out IReadOnlyList<MatchRange> ranges));
		Assert.IsNotEmpty(ranges);
	}

	[TestMethod]
	public void TryMatch_ContiguousSubstring_MatchesWhereverItIs()
	{
		Assert.IsTrue(WordMatcher.TryMatch("rmat", "Format Document", out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(2, 4)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_CharactersInsideWordsThatAreNotContiguous_DoNotMatch()
	{
		Assert.IsFalse(WordMatcher.TryMatch("fmt", "Format Document", out IReadOnlyList<MatchRange> ranges));
		Assert.IsEmpty(ranges);
	}

	[TestMethod]
	public void TryMatch_AQueryLongerThanTheText_DoesNotMatch() => Assert.IsFalse(WordMatcher.TryMatch("format document", "Format", out _));

	[TestMethod]
	public void TryMatch_EmptyQueryOrText_DoesNotMatch()
	{
		Assert.IsFalse(WordMatcher.TryMatch(string.Empty, "Format", out _));
		Assert.IsFalse(WordMatcher.TryMatch("f", string.Empty, out _));
	}

	[TestMethod]
	public void TryMatch_ATextThatExhaustsTheBacktrackingBudget_DoesNotMatchAndReturns()
	{
		string text = string.Concat(Enumerable.Repeat("a ", 200));
		string query = new string('a', 100) + "b";

		Assert.IsFalse(WordMatcher.TryMatch(query, text, out IReadOnlyList<MatchRange> ranges));
		Assert.IsEmpty(ranges);
	}

	[TestMethod]
	public void TryMatch_AQueryAboveTheWordStartCap_MatchesAsASubstringInsteadOfWordStarts()
	{
		const int queryLength = 513;

		// Word starts alone would match the first 513 one-letter words as scattered ranges; the substring form finds the final word.
		string scattered = string.Join(' ', Enumerable.Repeat("a", queryLength));
		string text = scattered + " " + new string('a', queryLength);

		Assert.IsTrue(WordMatcher.TryMatch(new string('a', queryLength), text, out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(scattered.Length + 1, queryLength)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_AVeryLongQuery_MatchesAsASubstringWithoutRecursing()
	{
		const int queryLength = 20_000;

		string text = "x " + new string('a', queryLength);

		Assert.IsTrue(WordMatcher.TryMatch(new string('a', queryLength), text, out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(2, queryLength)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_AMissOnAMixedCaseText_AllocatesNothing()
	{
		const string query = "fmtq";
		const string text = "Format Document With Mixed Case";

		// The first calls warm the type and the pool, so the measured calls show the steady state.
		for (int index = 0; index < 100; index++)
			_ = WordMatcher.TryMatch(query, text, out _);

		long before = GC.GetAllocatedBytesForCurrentThread();

		for (int index = 0; index < 1000; index++)
			_ = WordMatcher.TryMatch(query, text, out _);

		Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	public void TryMatch_AMissOnATextLongerThanTheStackBuffer_AllocatesNothing()
	{
		string query = new('b', 300);
		string text = string.Concat(Enumerable.Repeat("Aa ", 150));

		for (int index = 0; index < 100; index++)
			_ = WordMatcher.TryMatch(query, text, out _);

		long before = GC.GetAllocatedBytesForCurrentThread();

		for (int index = 0; index < 1000; index++)
			_ = WordMatcher.TryMatch(query, text, out _);

		Assert.AreEqual(0, GC.GetAllocatedBytesForCurrentThread() - before);
	}

	[TestMethod]
	public void TryMatch_AQueryAndTextLongerThanTheStackBuffer_FindsTheSubstring()
	{
		string text = new string('x', 300) + "Needle" + new string('y', 300);
		string query = new string('x', 290).ToUpperInvariant() + "NEEDLE";

		Assert.IsTrue(WordMatcher.TryMatch(query, text, out IReadOnlyList<MatchRange> ranges));
		Assert.AreSequenceEqual([new MatchRange(10, 296)], [.. ranges]);
	}

	[TestMethod]
	public void TryMatch_AQueryAtTheWordStartCap_StillMatchesWordStarts()
	{
		const int queryLength = 512;

		string text = string.Join(' ', Enumerable.Repeat("a", queryLength));

		Assert.IsTrue(WordMatcher.TryMatch(new string('a', queryLength), text, out IReadOnlyList<MatchRange> ranges));
		Assert.HasCount(queryLength, ranges);
	}
}
