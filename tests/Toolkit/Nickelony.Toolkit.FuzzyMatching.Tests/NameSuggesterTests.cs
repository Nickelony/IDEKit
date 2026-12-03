namespace Nickelony.Toolkit.FuzzyMatching.Tests;

/// <summary>
/// Pins the default bound, the single nearest name and its ties, the ranked list, the empty inputs, a bound of zero,
/// the two case choices and the argument checks of the nearest-name suggester.
/// </summary>
[TestClass]
public sealed class NameSuggesterTests
{
	private static readonly string[] s_switches = ["--verbose", "--version", "--quiet", "--output", "--help"];

	[TestMethod]
	[DataRow(0, 0)]
	[DataRow(1, 0)]
	[DataRow(2, 1)]
	[DataRow(3, 1)]
	[DataRow(4, 2)]
	[DataRow(7, 2)]
	[DataRow(8, 3)]
	[DataRow(200, 3)]
	public void GetDefaultMaxDistance_FollowsTheLengthOfTheInput(int inputLength, int expected) =>
		Assert.AreEqual(expected, NameSuggester.GetDefaultMaxDistance(inputLength));

	[TestMethod]
	public void GetDefaultMaxDistance_NegativeLength_Throws() =>
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NameSuggester.GetDefaultMaxDistance(-1));

	[TestMethod]
	public void TryFindNearest_OneNameIsNearest_ReturnsItAsListed()
	{
		Assert.IsTrue(NameSuggester.TryFindNearest("--verbos", s_switches, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("--verbose", nearest);
	}

	[TestMethod]
	public void TryFindNearest_SwappedNeighbors_CostOneEdit()
	{
		Assert.IsTrue(NameSuggester.TryFindNearest("--qiuet", s_switches, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("--quiet", nearest);
	}

	[TestMethod]
	public void TryFindNearest_TwoNamesShareTheLowestDistance_ReturnsFalse()
	{
		string[] names = ["color", "colos", "dolon"];

		Assert.IsFalse(NameSuggester.TryFindNearest("colon", names, StringComparison.Ordinal, out string? nearest));
		Assert.IsNull(nearest);
	}

	[TestMethod]
	public void TryFindNearest_ANearerNameAfterATie_ReplacesTheTie()
	{
		string[] names = ["cat", "cut", "cot"];

		Assert.IsFalse(NameSuggester.TryFindNearest("cet", names, StringComparison.Ordinal, out _));

		string[] withNearer = ["cat", "cut", "cet"];

		Assert.IsTrue(NameSuggester.TryFindNearest("cet", withNearer, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("cet", nearest);
	}

	[TestMethod]
	public void TryFindNearest_ANearerNameBeforeLaterOnes_StaysTheOnlyNearest()
	{
		string[] names = ["--verbose", "--version", "--verbose"];

		Assert.IsTrue(NameSuggester.TryFindNearest("--verbos", names, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("--verbose", nearest);
	}

	[TestMethod]
	public void TryFindNearest_NothingWithinTheBound_ReturnsFalse()
	{
		Assert.IsFalse(NameSuggester.TryFindNearest("--frobnicate", s_switches, StringComparison.Ordinal, out string? nearest));
		Assert.IsNull(nearest);
	}

	[TestMethod]
	public void TryFindNearest_NameThatIsSpelledRight_IsTheNearest()
	{
		Assert.IsTrue(NameSuggester.TryFindNearest("--help", s_switches, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("--help", nearest);
	}

	[TestMethod]
	public void TryFindNearest_NameListedTwice_CountsOnce()
	{
		string[] names = ["--verbose", "--verbose", "--version"];

		Assert.IsTrue(NameSuggester.TryFindNearest("--verbos", names, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("--verbose", nearest);
	}

	[TestMethod]
	public void TryFindNearest_EmptyInputOrNoCandidates_ReturnsFalse()
	{
		Assert.IsFalse(NameSuggester.TryFindNearest("", s_switches, StringComparison.Ordinal, out string? nearest));
		Assert.IsNull(nearest);

		Assert.IsFalse(NameSuggester.TryFindNearest("", [""], StringComparison.Ordinal, out _));
		Assert.IsFalse(NameSuggester.TryFindNearest("--verbos", [], StringComparison.Ordinal, out _));
	}

	[TestMethod]
	public void TryFindNearest_MaxDistanceZero_AcceptsOnlyTheSameName()
	{
		Assert.IsFalse(NameSuggester.TryFindNearest("--verbos", s_switches, StringComparison.Ordinal, out _, maxDistance: 0));
		Assert.IsTrue(NameSuggester.TryFindNearest("--quiet", s_switches, StringComparison.Ordinal, out string? nearest, maxDistance: 0));
		Assert.AreEqual("--quiet", nearest);
	}

	[TestMethod]
	public void TryFindNearest_MaxDistanceLargerThanTheDefault_ReachesFurther()
	{
		string[] names = ["settings", "zzzzzzz"];

		Assert.IsFalse(NameSuggester.TryFindNearest("set", names, StringComparison.Ordinal, out _));
		Assert.IsFalse(NameSuggester.TryFindNearest("set", names, StringComparison.Ordinal, out _, maxDistance: 4));
		Assert.IsTrue(NameSuggester.TryFindNearest("set", names, StringComparison.Ordinal, out string? nearest, maxDistance: 5));
		Assert.AreEqual("settings", nearest);
	}

	[TestMethod]
	public void TryFindNearest_OneCharacterInput_MatchesOnlyAnEqualName()
	{
		string[] names = ["b", "ab"];

		Assert.IsFalse(NameSuggester.TryFindNearest("a", names, StringComparison.Ordinal, out _));
		Assert.IsTrue(NameSuggester.TryFindNearest("b", names, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("b", nearest);
	}

	[TestMethod]
	public void TryFindNearest_Ordinal_KeepsCaseApart()
	{
		string[] names = ["Verbose"];

		Assert.IsFalse(NameSuggester.TryFindNearest("verbose", names, StringComparison.Ordinal, out _, maxDistance: 0));
		Assert.IsTrue(NameSuggester.TryFindNearest("verbose", names, StringComparison.Ordinal, out string? nearest, maxDistance: 1));
		Assert.AreEqual("Verbose", nearest);
	}

	[TestMethod]
	public void TryFindNearest_OrdinalIgnoreCase_IgnoresCaseAndReturnsTheNameAsListed()
	{
		string[] names = ["VerboseMode", "Version"];

		Assert.IsTrue(NameSuggester.TryFindNearest("verbosemode", names, StringComparison.OrdinalIgnoreCase, out string? nearest, maxDistance: 0));
		Assert.AreEqual("VerboseMode", nearest);
	}

	[TestMethod]
	public void TryFindNearest_OrdinalIgnoreCase_NamesThatDifferOnlyInCaseAreOneNameAndTheFirstSpellingWins()
	{
		Assert.IsTrue(NameSuggester.TryFindNearest("foo", ["Foo", "FOO"], StringComparison.OrdinalIgnoreCase, out string? nearest));
		Assert.AreEqual("Foo", nearest);

		Assert.IsTrue(NameSuggester.TryFindNearest("foo", ["FOO", "Foo"], StringComparison.OrdinalIgnoreCase, out nearest));
		Assert.AreEqual("FOO", nearest);
	}

	[TestMethod]
	public void TryFindNearest_Ordinal_NamesThatDifferOnlyInCaseStayApartAndTie()
	{
		Assert.IsFalse(NameSuggester.TryFindNearest("foo", ["Foo", "fOo"], StringComparison.Ordinal, out _));
	}

	[TestMethod]
	public void TryFindNearest_OrdinalIgnoreCase_FoldsUnicodeUnits()
	{
		// Sigma, final sigma and capital sigma share one upper case, so the three spellings are the same name.
		string[] names = ["\U000003C3\U000003BF\U000003C6\U000003BF\U000003C2"];

		Assert.IsTrue(
			NameSuggester.TryFindNearest(
				"\U000003A3\U0000039F\U000003A6\U0000039F\U000003A3",
				names,
				StringComparison.OrdinalIgnoreCase,
				out string? nearest,
				maxDistance: 0
			)
		);

		Assert.AreEqual(names[0], nearest);
		Assert.IsFalse(NameSuggester.TryFindNearest("\U000003A3\U0000039F\U000003A6\U0000039F\U000003A3", names, StringComparison.Ordinal, out _, maxDistance: 0));
	}

	[TestMethod]
	public void TryFindNearest_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => NameSuggester.TryFindNearest(null!, s_switches, StringComparison.Ordinal, out _));
		Assert.ThrowsExactly<ArgumentNullException>(() => NameSuggester.TryFindNearest("a", null!, StringComparison.Ordinal, out _));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NameSuggester.TryFindNearest("a", [], StringComparison.CurrentCulture, out _));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NameSuggester.TryFindNearest("a", [], StringComparison.Ordinal, out _, maxDistance: -1));
	}

	[TestMethod]
	public void Suggest_ListsTheNamesWithinTheBoundNearestFirst()
	{
		string[] names = ["--version", "--verbose", "--vervose", "--quiet"];

		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("--verbos", names, StringComparison.Ordinal);

		CollectionAssert.AreEqual(
			new[] { new NameSuggestion("--verbose", 1), new NameSuggestion("--vervose", 2), new NameSuggestion("--version", 3) },
			suggestions.ToArray()
		);
	}

	[TestMethod]
	public void Suggest_TheExampleOfTheReadme_ListsTheVersionSwitchBeforeTheVerboseSwitch()
	{
		string[] known = ["--verbose", "--version", "--quiet"];

		IReadOnlyList<NameSuggestion> options = NameSuggester.Suggest("--verson", known, StringComparison.Ordinal);

		CollectionAssert.AreEqual(new[] { new NameSuggestion("--version", 1), new NameSuggestion("--verbose", 3) }, options.ToArray());
		Assert.IsTrue(NameSuggester.TryFindNearest("--verson", known, StringComparison.Ordinal, out string? nearest));
		Assert.AreEqual("--version", nearest);
	}

	[TestMethod]
	public void Suggest_NamesAtTheSameDistance_KeepTheOrderOfTheCandidates()
	{
		string[] names = ["dolor", "color", "colon"];

		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("colr", names, StringComparison.Ordinal);

		CollectionAssert.AreEqual(
			new[] { new NameSuggestion("color", 1), new NameSuggestion("dolor", 2), new NameSuggestion("colon", 2) },
			suggestions.ToArray()
		);
	}

	[TestMethod]
	public void Suggest_MoreNamesThanMaxSuggestions_CutsTheFarthest()
	{
		string[] names = ["abcd", "abce", "abcf", "abcg", "abxx"];

		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("abcd", names, StringComparison.Ordinal, maxSuggestions: 2);

		CollectionAssert.AreEqual(new[] { new NameSuggestion("abcd", 0), new NameSuggestion("abce", 1) }, suggestions.ToArray());
		Assert.AreEqual(3, NameSuggester.Suggest("abcd", names, StringComparison.Ordinal).Count, "The default count is three.");
	}

	[TestMethod]
	public void Suggest_NothingWithinTheBound_ReturnsAnEmptyList()
	{
		Assert.AreEqual(0, NameSuggester.Suggest("--frobnicate", s_switches, StringComparison.Ordinal).Count);
		Assert.AreEqual(0, NameSuggester.Suggest("--verbos", [], StringComparison.Ordinal).Count);
	}

	[TestMethod]
	public void Suggest_EmptyInput_ReturnsAnEmptyListEvenForAnEmptyName() =>
		Assert.AreEqual(0, NameSuggester.Suggest("", ["", "a"], StringComparison.Ordinal, maxDistance: 5).Count);

	[TestMethod]
	public void Suggest_MaxDistanceZero_ListsOnlyTheSameName()
	{
		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("--help", s_switches, StringComparison.Ordinal, maxDistance: 0);

		CollectionAssert.AreEqual(new[] { new NameSuggestion("--help", 0) }, suggestions.ToArray());
		Assert.AreEqual(0, NameSuggester.Suggest("--hlep", s_switches, StringComparison.Ordinal, maxDistance: 0).Count);
	}

	[TestMethod]
	public void Suggest_NameListedTwice_AppearsOnce()
	{
		string[] names = ["--verbose", "--verbose"];

		Assert.AreEqual(1, NameSuggester.Suggest("--verbos", names, StringComparison.Ordinal).Count);
	}

	[TestMethod]
	public void Suggest_OrdinalIgnoreCase_ListsNamesThatDifferOnlyInCaseOnceByTheirFirstSpelling()
	{
		string[] names = ["Verbose", "VERBOSE", "Version"];

		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("verbose", names, StringComparison.OrdinalIgnoreCase);

		CollectionAssert.AreEqual(new[] { new NameSuggestion("Verbose", 0) }, suggestions.ToArray());
	}

	[TestMethod]
	public void Suggest_OrdinalIgnoreCase_ThreeSpellingsOfOneNameTakeOneSlot()
	{
		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("fo", ["Foo", "foo", "FOO"], StringComparison.OrdinalIgnoreCase);

		CollectionAssert.AreEqual(new[] { new NameSuggestion("Foo", 1) }, suggestions.ToArray());
	}

	[TestMethod]
	public void Suggest_Ordinal_NamesThatDifferOnlyInCaseStayApart()
	{
		IReadOnlyList<NameSuggestion> suggestions = NameSuggester.Suggest("Foo", ["Foo", "foo", "FOO"], StringComparison.Ordinal, maxDistance: 1);

		CollectionAssert.AreEqual(new[] { new NameSuggestion("Foo", 0), new NameSuggestion("foo", 1) }, suggestions.ToArray());
	}

	[TestMethod]
	public void Suggest_InvalidArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => NameSuggester.Suggest(null!, s_switches, StringComparison.Ordinal));
		Assert.ThrowsExactly<ArgumentNullException>(() => NameSuggester.Suggest("a", null!, StringComparison.Ordinal));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NameSuggester.Suggest("a", [], StringComparison.InvariantCulture));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NameSuggester.Suggest("a", [], StringComparison.Ordinal, maxDistance: -1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => NameSuggester.Suggest("a", [], StringComparison.Ordinal, maxSuggestions: 0));
	}
}
