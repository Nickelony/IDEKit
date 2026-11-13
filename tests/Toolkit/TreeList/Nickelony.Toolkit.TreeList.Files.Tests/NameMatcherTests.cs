namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class NameMatcherTests
{
	private const StringComparison Ordinal = StringComparison.Ordinal;

	[TestMethod]
	public void AParentWithAStar_CapturesTheTextThatTheStarMatches()
	{
		NameMatcher pattern = NameMatcher.ParseParent("*.razor");

		Assert.IsTrue(pattern.HasCapture);
		Assert.IsTrue(pattern.TryMatch("Counter.razor", Ordinal, out string? capture));
		Assert.AreEqual("Counter", capture);
	}

	[TestMethod]
	public void TheCapture_NeedsAtLeastOneCharacter()
	{
		NameMatcher pattern = NameMatcher.ParseParent("*.razor");

		Assert.IsFalse(pattern.TryMatch(".razor", Ordinal, out string? capture));
		Assert.IsNull(capture);
	}

	[TestMethod]
	public void TheCapture_TakesTheShortestTextThatLetsThePatternMatch()
	{
		NameMatcher pattern = NameMatcher.ParseChild("${capture}.cs");

		Assert.IsTrue(pattern.TryMatch("a.b.cs", Ordinal, out string? capture));
		Assert.AreEqual("a.b", capture);
	}

	[TestMethod]
	public void AParentWithoutAStar_NamesOneFile()
	{
		NameMatcher pattern = NameMatcher.ParseParent("package.json");

		Assert.IsFalse(pattern.HasCapture);
		Assert.IsTrue(pattern.TryMatch("package.json", Ordinal, out string? capture));
		Assert.IsNull(capture);
		Assert.IsFalse(pattern.TryMatch("package.jsonc", Ordinal, out _));
		Assert.IsFalse(pattern.TryMatch("my-package.json", Ordinal, out _));
	}

	[TestMethod]
	public void AStarOfAChild_MatchesAnyTextIncludingNone()
	{
		NameMatcher pattern = NameMatcher.ParseChild("appsettings.*.json");

		Assert.IsTrue(pattern.HasWildcard);
		Assert.IsTrue(pattern.TryMatch("appsettings.Development.json", Ordinal, out _));
		Assert.IsTrue(pattern.TryMatch("appsettings..json", Ordinal, out _));
		Assert.IsFalse(pattern.TryMatch("appsettings.json", Ordinal, out _));
	}

	[TestMethod]
	public void APatternThatHoldsTheCaptureAndAStar_MatchesBoth()
	{
		NameMatcher pattern = NameMatcher.ParseChild("${capture}.*.js");

		Assert.IsTrue(pattern.TryMatch("app.min.js", Ordinal, out string? capture));
		Assert.AreEqual("app", capture);
	}

	[TestMethod]
	public void TheComparison_DecidesWhetherLetterCaseCounts()
	{
		NameMatcher pattern = NameMatcher.ParseParent("*.razor");

		Assert.IsFalse(pattern.TryMatch("Counter.RAZOR", Ordinal, out _));
		Assert.IsTrue(pattern.TryMatch("Counter.RAZOR", StringComparison.OrdinalIgnoreCase, out string? capture));
		Assert.AreEqual("Counter", capture);
	}

	[TestMethod]
	public void APrefixAndASuffixThatWouldOverlap_DoNotMatchAShortName()
	{
		NameMatcher pattern = NameMatcher.ParseChild("a*a");

		Assert.IsFalse(pattern.TryMatch("a", Ordinal, out _));
		Assert.IsTrue(pattern.TryMatch("aa", Ordinal, out _));
	}

	[TestMethod]
	public void Substitute_WritesTheNameForACapture()
	{
		Assert.AreEqual("Counter.razor.cs", NameMatcher.ParseChild("${capture}.razor.cs").Substitute("Counter"));
		Assert.AreEqual("Counter.razor", NameMatcher.ParseParent("*.razor").Substitute("Counter"));
		Assert.AreEqual("package-lock.json", NameMatcher.ParseChild("package-lock.json").Substitute(null));
	}

	[TestMethod]
	public void Substitute_OfAPatternWithAStar_NamesNoSingleText() => Assert.IsNull(NameMatcher.ParseChild("appsettings.*.json").Substitute(null));

	[TestMethod]
	[DataRow("")]
	[DataRow("*.a*.b")]
	[DataRow("${capture}.cs")]
	public void ParseParent_RefusesWhatIsNoParentPattern(string text) =>
		_ = Assert.ThrowsExactly<ArgumentException>(() => NameMatcher.ParseParent(text));

	[TestMethod]
	[DataRow("")]
	[DataRow("${capture}.${capture}.cs")]
	public void ParseChild_RefusesWhatIsNoChildPattern(string text) =>
		_ = Assert.ThrowsExactly<ArgumentException>(() => NameMatcher.ParseChild(text));
}
