using System.Reflection;

namespace Nickelony.Toolkit.FuzzyMatching.Tests;

/// <summary>
/// Pins the cost model of the approximate match (a free start at a word start, a cost of 1 inside a word, a free end),
/// the returned range with its tie rules, the empty inputs and the two case choices.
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
	public void Find_ComparisonThatIsNotOrdinal_Throws(StringComparison comparison) =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => ApproximateMatcher.Find("a", "a", comparison));

	[TestMethod]
	public void Find_ExactOccurrenceAtTheStartOfTheText_CostsNothing() =>
		AssertFound(distance: 0, offset: 0, length: 5, actual: ApproximateMatcher.Find("level", "level map", StringComparison.Ordinal));

	[TestMethod]
	public void Find_ExactOccurrenceAfterWhitespace_CostsNothing()
	{
		AssertFound(distance: 0, offset: 6, length: 3, actual: ApproximateMatcher.Find("map", "level map", StringComparison.Ordinal));
		AssertFound(distance: 0, offset: 6, length: 3, actual: ApproximateMatcher.Find("map", "level\tmap", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_ExactOccurrenceInsideAWord_CostsOne()
	{
		AssertFound(distance: 1, offset: 7, length: 2, actual: ApproximateMatcher.Find("ap", "level map", StringComparison.Ordinal));
		AssertFound(distance: 1, offset: 1, length: 2, actual: ApproximateMatcher.Find("ab", "xab", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_TextAfterTheOccurrence_IsFree()
	{
		AssertFound(distance: 0, offset: 0, length: 3, actual: ApproximateMatcher.Find("lev", "level map", StringComparison.Ordinal));

		AssertFound(
			distance: 0,
			offset: 0,
			length: 3,
			actual: ApproximateMatcher.Find("lev", "levxxxxxxxxxxxxxxxxxxxxxxxx", StringComparison.Ordinal)
		);
	}

	[TestMethod]
	public void Find_QueryWithATypoThatFuzzyMatcherRejects_StillFindsTheWord()
	{
		Assert.AreEqual(0, new FuzzyMatcher("lexel").Score("level map"));
		AssertFound(distance: 1, offset: 0, length: 5, actual: ApproximateMatcher.Find("lexel", "level map", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_QueryWithAMissingOrAnExtraCharacter_CostsOnePerCharacter()
	{
		AssertFound(distance: 1, offset: 0, length: 3, actual: ApproximateMatcher.Find("levl", "level", StringComparison.Ordinal));
		AssertFound(distance: 1, offset: 0, length: 5, actual: ApproximateMatcher.Find("levvel", "level", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_QueryWithNoResemblance_CostsItsLengthInAnEmptyRange() =>
		AssertFound(distance: 3, offset: 0, length: 0, actual: ApproximateMatcher.Find("zzz", "abc def", StringComparison.Ordinal));

	[TestMethod]
	public void Find_SeveralEndsAtTheLowestDistance_KeepsTheFirst()
	{
		AssertFound(distance: 0, offset: 0, length: 2, actual: ApproximateMatcher.Find("ab", "ab ab", StringComparison.Ordinal));
		AssertFound(distance: 1, offset: 0, length: 2, actual: ApproximateMatcher.Find("ab", "xb xb", StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_SeveralStartsAtTheLowestDistance_KeepsTheLastSoTheRangeIsTheShortest()
	{
		// Starting at the first "a" and deleting the second costs 1, and so does starting inside the word at the second "a".
		ApproximateMatch match = ApproximateMatcher.Find("abc", "aabc", StringComparison.Ordinal);

		AssertFound(distance: 1, offset: 1, length: 3, actual: match);
		Assert.AreEqual("abc", "aabc"[match.Range.Offset..match.Range.EndOffset]);
	}

	[TestMethod]
	public void Find_OccurrenceWithAnInsertedQueryCharacter_StartsAtTheFirstTextCharacterOfTheAlignment() =>
		AssertFound(distance: 1, offset: 0, length: 1, actual: ApproximateMatcher.Find("ab", "b", StringComparison.Ordinal));

	[TestMethod]
	public void Find_EmptyText_InsertsEveryQueryCharacterIntoAnEmptyRange() =>
		AssertFound(distance: 3, offset: 0, length: 0, actual: ApproximateMatcher.Find("abc", string.Empty, StringComparison.Ordinal));

	[TestMethod]
	public void Find_EmptyQuery_IsFoundAtDistanceZeroInAnEmptyRange()
	{
		AssertFound(distance: 0, offset: 0, length: 0, actual: ApproximateMatcher.Find(string.Empty, "level map", StringComparison.Ordinal));
		AssertFound(distance: 0, offset: 0, length: 0, actual: ApproximateMatcher.Find(string.Empty, string.Empty, StringComparison.Ordinal));
	}

	[TestMethod]
	public void Find_Ordinal_TreatsACaseDifferenceAsASubstitution() =>
		AssertFound(distance: 1, offset: 6, length: 3, actual: ApproximateMatcher.Find("Map", "level map", StringComparison.Ordinal));

	[TestMethod]
	public void Find_OrdinalIgnoreCase_IgnoresACaseDifferenceInEitherString()
	{
		AssertFound(distance: 0, offset: 6, length: 3, actual: ApproximateMatcher.Find("Map", "level map", StringComparison.OrdinalIgnoreCase));
		AssertFound(distance: 0, offset: 0, length: 5, actual: ApproximateMatcher.Find("level", "LEVEL MAP", StringComparison.OrdinalIgnoreCase));
	}

	[TestMethod]
	[DataRow("\U000003C2", "\U000003C3")] // final sigma and sigma
	[DataRow("\U000003C3", "\U000003A3")] // sigma and capital sigma
	[DataRow("\U000003C2", "\U000003A3")] // final sigma and capital sigma
	[DataRow("\U000000E9", "\U000000C9")] // e acute and capital E acute
	public void Find_OrdinalIgnoreCase_UnitsThatShareAnUpperCaseAreEqual(string query, string text)
	{
		Assert.IsTrue(string.Equals(query, text, StringComparison.OrdinalIgnoreCase));
		AssertFound(distance: 0, offset: 0, length: 1, actual: ApproximateMatcher.Find(query, text, StringComparison.OrdinalIgnoreCase));
	}

	[TestMethod]
	[DataRow("\U0000017F", "s")] // long s
	[DataRow("\U0000017F", "S")]
	[DataRow("\U0000212A", "k")] // Kelvin sign
	[DataRow("\U0000212A", "K")]
	[DataRow("\U00000131", "i")] // dotless i
	[DataRow("\U00000131", "I")]
	public void Find_OrdinalIgnoreCase_UnitsThatStringEqualsKeepsApartAreOneEditAway(string query, string text)
	{
		Assert.IsFalse(string.Equals(query, text, StringComparison.OrdinalIgnoreCase));
		Assert.AreEqual(1, ApproximateMatcher.Find(query, text, StringComparison.OrdinalIgnoreCase).Distance);
	}

	[TestMethod]
	public void Find_OrdinalIgnoreCase_CharacterOutsideTheBasicMultilingualPlane_MatchesOnlyInItsExactCase()
	{
		const string small = "\U00010428"; // Deseret small long i
		const string capital = "\U00010400"; // Deseret capital long i

		Assert.IsTrue(string.Equals(small, capital, StringComparison.OrdinalIgnoreCase));

		AssertFound(distance: 0, offset: 0, length: 2, actual: ApproximateMatcher.Find(small, small, StringComparison.OrdinalIgnoreCase));
		Assert.AreEqual(1, ApproximateMatcher.Find(small, capital, StringComparison.OrdinalIgnoreCase).Distance);
	}

	[TestMethod]
	public void Find_QueryThatEndsWithAHighSurrogate_ReturnsARangeThatEndsBetweenTheHalvesOfAPair()
	{
		const string text = "a\U0001F600";

		ApproximateMatch match = ApproximateMatcher.Find("a\uD83D", text, StringComparison.Ordinal);

		AssertFound(distance: 0, offset: 0, length: 2, actual: match);

		Assert.IsTrue(char.IsHighSurrogate(text[match.Range.EndOffset - 1]));
		Assert.IsTrue(char.IsLowSurrogate(text[match.Range.EndOffset]));
	}

	[TestMethod]
	public void Find_QueryTooLongForItsRowsToFitInAnArray_ThrowsArgumentOutOfRangeException()
	{
		// A query of this length needs a string of about a gigabyte, so the test calls the computation of the row size that Find runs first.
		MethodInfo method = typeof(ApproximateMatcher).GetMethod("GetRowsLength", BindingFlags.NonPublic | BindingFlags.Static)!;

		TargetInvocationException exception = Assert.ThrowsExactly<TargetInvocationException>(() =>
			method.Invoke(null, [Array.MaxLength / 4, "query"])
		);

		Assert.IsInstanceOfType<ArgumentOutOfRangeException>(exception.InnerException);
		Assert.AreEqual("query", ((ArgumentOutOfRangeException)exception.InnerException!).ParamName);

		Assert.AreEqual(Array.MaxLength / 4 * 4, method.Invoke(null, [(Array.MaxLength / 4) - 1, "query"]));
	}

	[TestMethod]
	public void Find_QueryLongerThanTheStackBuffer_FindsTheSameOccurrence()
	{
		string query = new('a', 600);
		string text = "x " + new string('a', 599) + "b";

		// The first end at the lowest distance leaves the final "b" out and inserts the last query character instead.
		AssertFound(distance: 1, offset: 2, length: 599, actual: ApproximateMatcher.Find(query, text, StringComparison.Ordinal));
	}

	private static void AssertFound(int distance, int offset, int length, ApproximateMatch actual)
	{
		Assert.AreEqual(distance, actual.Distance);
		Assert.AreEqual(new MatchRange(offset, length), actual.Range);
	}
}
