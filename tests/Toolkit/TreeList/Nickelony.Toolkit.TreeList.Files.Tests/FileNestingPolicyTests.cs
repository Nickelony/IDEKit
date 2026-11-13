namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class FileNestingPolicyTests
{
	private static readonly FileNestingPolicy s_default = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseInsensitive);

	private static Dictionary<string, string> Parents(FileNestingPolicy policy, params string[] names) => new(policy.GetParents(names));

	private static Dictionary<string, string> Parents(params string[] names) => Parents(s_default, names);

	[TestMethod]
	public void GetParents_NestsTheFilesOfAComponentUnderIt()
	{
		Dictionary<string, string> parents = Parents("Counter.razor", "Counter.razor.cs", "Counter.razor.css", "Index.razor");

		Assert.HasCount(2, parents);
		Assert.AreEqual("Counter.razor", parents["Counter.razor.cs"]);
		Assert.AreEqual("Counter.razor", parents["Counter.razor.css"]);
	}

	[TestMethod]
	public void GetParents_LeavesAFileAloneWhenItsParentIsMissing() => Assert.IsEmpty(Parents("Counter.razor.cs", "Index.razor"));

	[TestMethod]
	public void GetParents_NestsAFileNamedWithoutACaptureUnderAFileNamedWithoutOne()
	{
		Dictionary<string, string> parents = Parents("package.json", "package-lock.json", "yarn.lock", "readme.md");

		Assert.HasCount(2, parents);
		Assert.AreEqual("package.json", parents["package-lock.json"]);
		Assert.AreEqual("package.json", parents["yarn.lock"]);
	}

	[TestMethod]
	public void GetParents_NestsTheFilesOfAnEnvironmentUnderTheSettingsFile()
	{
		Dictionary<string, string> parents = Parents("appsettings.json", "appsettings.Development.json", "appsettings.Production.json", "web.config");

		Assert.HasCount(2, parents);
		Assert.AreEqual("appsettings.json", parents["appsettings.Development.json"]);
		Assert.AreEqual("appsettings.json", parents["appsettings.Production.json"]);
	}

	[TestMethod]
	public void GetParents_NeverNestsAFileUnderItself() => Assert.IsEmpty(Parents("appsettings.json"));

	[TestMethod]
	public void GetParents_PutsAWholeChainUnderItsTopFile()
	{
		Dictionary<string, string> parents = Parents("Foo.tt", "Foo.cs", "Foo.designer.cs");

		Assert.HasCount(2, parents);
		Assert.AreEqual("Foo.tt", parents["Foo.cs"]);
		Assert.AreEqual("Foo.tt", parents["Foo.designer.cs"]);
	}

	[TestMethod]
	public void GetParents_PrefersTheParentThatIsNestedUnderNothing()
	{
		Dictionary<string, string> parents = Parents("Foo.cs", "Foo.resx", "Foo.designer.cs");

		Assert.AreEqual("Foo.cs", parents["Foo.resx"]);
		Assert.AreEqual("Foo.cs", parents["Foo.designer.cs"]);
	}

	[TestMethod]
	public void GetParents_PutsAFileWithTwoParentsUnderTheEarlierRule()
	{
		FileNestingPolicy policy = new([new("*.a", ["${capture}.x"]), new("*.b", ["${capture}.x"])]);
		Assert.AreEqual("f.a", Parents(policy, "f.b", "f.x", "f.a")["f.x"]);
	}

	[TestMethod]
	public void GetParents_OfParentsThatGoRoundInACircle_NestsNone()
	{
		FileNestingPolicy policy = new([new("*.a", ["${capture}.b"]), new("*.b", ["${capture}.a"])]);
		Assert.IsEmpty(Parents(policy, "f.a", "f.b"));
	}

	[TestMethod]
	public void GetParents_WithACaseInsensitiveComparison_IgnoresCase_AndKeepsTheSpellingOfTheNames()
	{
		Dictionary<string, string> parents = Parents("COUNTER.RAZOR", "counter.razor.cs");

		Assert.HasCount(1, parents);
		Assert.AreEqual("COUNTER.RAZOR", parents["counter.razor.cs"]);
	}

	[TestMethod]
	public void GetParents_WithACaseSensitiveComparison_NestsOnlyTheSameCase()
	{
		FileNestingPolicy policy = new(FileNestingPolicy.DefaultRules, LocalPathComparisonPolicy.CaseSensitive);

		Assert.IsEmpty(Parents(policy, "COUNTER.RAZOR", "Counter.razor.cs"));
		Assert.HasCount(1, Parents(policy, "Counter.razor", "Counter.razor.cs"));
	}

	[TestMethod]
	public void GetParents_NeedsAtLeastOneCharacterBeforeTheExtensionOfTheParent() => Assert.IsEmpty(Parents(".razor", ".razor.cs"));

	[TestMethod]
	public void GetParents_OfAListWithTheSameNameTwice_ReadsItOnce() =>
		Assert.HasCount(1, Parents("Counter.razor", "Counter.razor.cs", "Counter.razor.cs"));

	[TestMethod]
	public void GetParents_OfNoNames_IsEmpty() => Assert.IsEmpty(Parents());

	[TestMethod]
	public void GetParentCandidates_NamesTheFilesInTheOrderOfTheRules()
	{
		FileNestingPolicy policy = new([new("*.b", ["${capture}.x"]), new("*.a", ["${capture}.x", "${capture}.y"])]);

		CollectionAssert.AreEqual(new[] { "f.b", "f.a" }, policy.GetParentCandidates("f.x").ToArray());
		CollectionAssert.AreEqual(new[] { "f.a" }, policy.GetParentCandidates("f.y").ToArray());

		Assert.IsEmpty(policy.GetParentCandidates("f.z"));
	}

	[TestMethod]
	public void GetFollowingNames_RenamesTheFilesOfAComponent()
	{
		IReadOnlyDictionary<string, string> following = s_default.GetFollowingNames(
			["Counter.razor", "Counter.razor.cs", "Counter.razor.css", "Index.razor"],
			"Counter.razor",
			"Clicker.razor"
		);

		Assert.HasCount(2, following);
		Assert.AreEqual("Clicker.razor.cs", following["Counter.razor.cs"]);
		Assert.AreEqual("Clicker.razor.css", following["Counter.razor.css"]);
	}

	[TestMethod]
	public void GetFollowingNames_FollowsTheChainOfAFile()
	{
		IReadOnlyDictionary<string, string> following = s_default.GetFollowingNames(["Foo.tt", "Foo.cs", "Foo.designer.cs"], "Foo.tt", "Bar.tt");

		Assert.HasCount(2, following);
		Assert.AreEqual("Bar.cs", following["Foo.cs"]);
		Assert.AreEqual("Bar.designer.cs", following["Foo.designer.cs"]);
	}

	[TestMethod]
	public void GetFollowingNames_LeavesAFileThatItsRuleNamesWithoutTheCapture() =>
		Assert.IsEmpty(s_default.GetFollowingNames(["package.json", "package-lock.json"], "package.json", "manifest.json"));

	[TestMethod]
	public void GetFollowingNames_LeavesAFileWhenTheNewNameNoLongerMatchesTheRule() =>
		Assert.IsEmpty(s_default.GetFollowingNames(["Counter.razor", "Counter.razor.cs"], "Counter.razor", "Counter.html"));

	[TestMethod]
	public void GetFollowingNames_FollowsAChangeOfCase()
	{
		IReadOnlyDictionary<string, string> following = s_default.GetFollowingNames(["Counter.razor", "Counter.razor.cs"], "Counter.razor", "counter.razor");
		Assert.AreEqual("counter.razor.cs", following["Counter.razor.cs"]);
	}

	[TestMethod]
	public void GetFollowingNames_OmitsAFileThatIsNotThere() =>
		Assert.IsEmpty(s_default.GetFollowingNames(["Counter.razor"], "Counter.razor", "Clicker.razor"));

	[TestMethod]
	public void GetFollowingNames_ReadsEachFileOnceWhenTwoRulesNameIt()
	{
		IReadOnlyDictionary<string, string> following = s_default.GetFollowingNames(["Foo.cs", "Foo.resx", "Foo.designer.cs"], "Foo.cs", "Bar.cs");

		Assert.AreEqual("Bar.resx", following["Foo.resx"]);
		Assert.AreEqual("Bar.designer.cs", following["Foo.designer.cs"]);
	}

	[TestMethod]
	public void Default_HoldsTheRulesOfDefaultRules()
	{
		CollectionAssert.AreEqual(FileNestingPolicy.DefaultRules.ToArray(), FileNestingPolicy.Default.Rules.ToArray());
		Assert.IsNotEmpty(FileNestingPolicy.Default.Rules);
	}

	[TestMethod]
	public void Constructor_KeepsTheRulesAndTheComparison()
	{
		FileNestingRule rule = new("*.a", ["${capture}.b"]);
		FileNestingPolicy policy = new([rule], LocalPathComparisonPolicy.CaseSensitive);

		CollectionAssert.AreEqual(new[] { rule }, policy.Rules.ToArray());

		Assert.AreEqual(LocalPathComparisonPolicy.CaseSensitive, policy.Comparison);
	}

	[TestMethod]
	public void Constructor_ReadsALazySequenceOnce()
	{
		int reads = 0;

		IEnumerable<FileNestingRule> Rules()
		{
			reads++;
			yield return new FileNestingRule("*.a", ["${capture}.b"]);
		}

		_ = new FileNestingPolicy(Rules());

		Assert.AreEqual(1, reads);
	}

	[TestMethod]
	public void Constructor_OfNullRules_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new FileNestingPolicy(null!));

	[TestMethod]
	[DataRow("*.a", new string[0], DisplayName = "no children")]
	[DataRow("", new[] { "x" }, DisplayName = "an empty parent")]
	[DataRow("*.a*.b", new[] { "${capture}.x" }, DisplayName = "two stars in the parent")]
	[DataRow("${capture}.a", new[] { "${capture}.x" }, DisplayName = "the capture in the parent")]
	[DataRow("*.a", new[] { "" }, DisplayName = "an empty child")]
	[DataRow("*.a", new[] { "${capture}.${capture}.x" }, DisplayName = "the capture twice in a child")]
	[DataRow("*.a", new[] { "plain.x" }, DisplayName = "a child without the capture under a parent with a star")]
	[DataRow("plain.a", new[] { "${capture}.x" }, DisplayName = "a child with the capture under a parent without a star")]
	public void Constructor_RefusesARuleThatCannotNest(string parent, string[] children) =>
		_ = Assert.ThrowsExactly<ArgumentException>(() => new FileNestingPolicy([new FileNestingRule(parent, children)]));

	[TestMethod]
	public void GetParents_OfNullNames_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => s_default.GetParents(null!));

	[TestMethod]
	public void GetFollowingNames_OfNullArguments_Throws()
	{
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => s_default.GetFollowingNames(null!, "a", "b"));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => s_default.GetFollowingNames([], null!, "b"));
		_ = Assert.ThrowsExactly<ArgumentNullException>(() => s_default.GetFollowingNames([], "a", null!));
	}
}
