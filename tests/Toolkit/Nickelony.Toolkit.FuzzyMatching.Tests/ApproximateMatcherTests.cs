namespace Nickelony.Toolkit.FuzzyMatching.Tests;

/// <summary>
/// Pins the cost model of the approximate match (a free start at a word start, a cost of 1 inside a word, a free end), the returned range with its
/// tie rules, the empty inputs and the two case choices.
/// </summary>
[TestClass]
public sealed class ApproximateMatcherTests
{
	[TestMethod]
	public void Find_NullQueryOrText_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => ApproximateMatcher.Find(null!, "text", StringComparison.Ordinal));
		Assert.ThrowsExactly<ArgumentNullException>(() => ApproximateMatcher.Find("query", null!, StringComparison.Ordinal));
	}

	[TestMethod]
	[DataRow(StringComparison.CurrentCulture)]
	[DataRow(StringComparison.CurrentCultureIgnoreCase)]
	[DataRow(StringComparison.InvariantCulture)]
	[DataRow(StringComparison.InvariantCultureIgnoreCase)]
	[DataRow((StringComparison)99)]
	public void Find_ComparisonThatIsNotOrdinal_Throws(StringComparison comparison)
		=> Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ApproximateMatcher.Find("a", "a", comparison));

	[TestMethod]
	public void Find_ExactOccurrenceAtTheStartOfTheText_CostsNothing()
		=> AssertFound(distance: 0, offset: 0, length: 5, ApproximateMatcher.Find("level", "level map", StringComparison.Ordinal));

	[TestMethod]
	public void Find_ExactOccurrenceAfterWhitespace_CostsNothing()
	{
		AssertFound(distance: 0, offset: 6, length: 3, ApproximateMatcher.Find("map", "level map", StringComparison.Ordinal));
		AssertFound(distance: 0, offset: 6, length: 3, ApproximateMatcher.Find("map", "level\tmap", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_ExactOccurrenceInsideAWord_CostsOne()
	{
		AssertFound(distance: 1, offset: 7, length: 2, ApproximateMatcher.Find("ap", "level map", StringComparison.Ordinal));
		AssertFound(distance: 1, offset: 1, length: 2, ApproximateMatcher.Find("ab", "xab", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_TextAfterTheOccurrence_IsFree()
	{
		AssertFound(distance: 0, offset: 0, length: 3, ApproximateMatcher.Find("lev", "level map", StringComparison.Ordinal));
		AssertFound(distance: 0, offset: 0, length: 3, ApproximateMatcher.Find("lev", "levxxxxxxxxxxxxxxxxxxxxxxxx", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_QueryWithATypoThatFuzzyMatcherRejects_StillFindsTheWord()
	{
		Assert.AreEqual(0, new FuzzyMatcher("lexel").Score("level map"));

		AssertFound(distance: 1, offset: 0, length: 5, ApproximateMatcher.Find("lexel", "level map", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_QueryWithAMissingOrAnExtraCharacter_CostsOnePerCharacter()
	{
		AssertFound(distance: 1, offset: 0, length: 3, ApproximateMatcher.Find("levl", "level", StringComparison.Ordinal));
		AssertFound(distance: 1, offset: 0, length: 5, ApproximateMatcher.Find("levvel", "level", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_QueryWithNoResemblance_CostsItsLength()
	{
		ApproximateMatch match = ApproximateMatcher.Find("zzz", "abc def", StringComparison.Ordinal);

		Assert.AreEqual(3, match.Distance);
	}

	[TestMethod]
	public void Find_SeveralEndsAtTheLowestDistance_KeepsTheFirst()
	{
		AssertFound(distance: 0, offset: 0, length: 2, ApproximateMatcher.Find("ab", "ab ab", StringComparison.Ordinal));
		AssertFound(distance: 1, offset: 0, length: 2, ApproximateMatcher.Find("ab", "xb xb", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_SeveralStartsAtTheLowestDistance_KeepsTheLastSoTheRangeIsTheShortest()
	{
		// Starting at the first "a" and deleting the second costs 1, and so does starting inside the word at the second "a".
		ApproximateMatch match = ApproximateMatcher.Find("abc", "aabc", StringComparison.Ordinal);

		AssertFound(distance: 1, offset: 1, length: 3, match);
		Assert.AreEqual("abc", "aabc"[match.Range.Offset..match.Range.EndOffset]);
	}

	[TestMethod]
	public void Find_OccurrenceWithAnInsertedQueryCharacter_StartsAtTheFirstTextCharacterOfTheAlignment()
		=> AssertFound(distance: 1, offset: 0, length: 1, ApproximateMatcher.Find("ab", "b", StringComparison.Ordinal));

	[TestMethod]
	public void Find_EmptyText_InsertsEveryQueryCharacterIntoAnEmptyRange()
		=> AssertFound(distance: 3, offset: 0, length: 0, ApproximateMatcher.Find("abc", string.Empty, StringComparison.Ordinal));

	[TestMethod]
	public void Find_EmptyQuery_IsFoundAtDistanceZeroInAnEmptyRange()
	{
		AssertFound(distance: 0, offset: 0, length: 0, ApproximateMatcher.Find(string.Empty, "level map", StringComparison.Ordinal));
		AssertFound(distance: 0, offset: 0, length: 0, ApproximateMatcher.Find(string.Empty, string.Empty, StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_Ordinal_TreatsACaseDifferenceAsASubstitution()
		=> AssertFound(distance: 1, offset: 6, length: 3, ApproximateMatcher.Find("Map", "level map", StringComparison.Ordinal));

	[TestMethod]
	public void Find_OrdinalIgnoreCase_IgnoresACaseDifferenceInEitherString()
	{
		AssertFound(distance: 0, offset: 6, length: 3, ApproximateMatcher.Find("Map", "level map", StringComparison.OrdinalIgnoreCase));
		AssertFound(distance: 0, offset: 0, length: 5, ApproximateMatcher.Find("level", "LEVEL MAP", StringComparison.OrdinalIgnoreCase));
	}

	[TestMethod]
	public void Find_QueryLongerThanTheStackBuffer_FindsTheSameOccurrence()
	{
		string query = new('a', 600);
		string text = "x " + new string('a', 599) + "b";

		// The first end at the lowest distance leaves the final "b" out and inserts the last query character instead.
		AssertFound(distance: 1, offset: 2, length: 599, ApproximateMatcher.Find(query, text, StringComparison.Ordinal));
	}

	private static void AssertFound(int distance, int offset, int length, ApproximateMatch actual)
	{
		Assert.AreEqual(distance, actual.Distance);
		Assert.AreEqual(new MatchRange(offset, length), actual.Range);
	}
}
