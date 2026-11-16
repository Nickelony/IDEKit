namespace Nickelony.Toolkit.FileSearch.Tests;

/// <summary>Covers the defaults of a query and the reasons it can be unusable.</summary>
[TestClass]
public sealed class FileSearchQueryTests
{
	[TestMethod]
	public void Validate_ALiteralPattern_IsUsable() => Assert.IsNull(new FileSearchQuery("(").Validate());

	[TestMethod]
	public void Validate_AnEmptyPattern_NamesTheEmptyPattern() => Assert.Contains("empty", new FileSearchQuery(string.Empty).Validate()!);

	[TestMethod]
	public void Validate_ARegularExpressionThatDoesNotParse_ReturnsTheParserMessage()
	{
		Assert.IsNotNull(new FileSearchQuery("(") { UseRegex = true }.Validate());
		Assert.IsNull(new FileSearchQuery("(a)") { UseRegex = true }.Validate());
	}

	[TestMethod]
	public void Validate_ALimitBelowOne_IsUnusable()
	{
		Assert.IsNotNull(new FileSearchQuery("x") { MaxMatches = 0 }.Validate());
		Assert.IsNotNull(new FileSearchQuery("x") { MaxMatchedFiles = 0 }.Validate());
		Assert.IsNotNull(new FileSearchQuery("x") { MaxFileBytes = 0 }.Validate());
	}

	[TestMethod]
	public void Globs_ANullList_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new FileSearchQuery("x") { IncludeGlobs = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new FileSearchQuery("x") { ExcludeGlobs = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = new FileSearchOptions { NoBomEncodings = null! });
	}

	[TestMethod]
	public void Defaults_SearchEveryFileExceptTheGitFolderAndTheIgnoredOnes()
	{
		var query = new FileSearchQuery("x");

		Assert.IsEmpty(query.IncludeGlobs);
		Assert.AreSequenceEqual([".git"], [.. query.ExcludeGlobs]);
		Assert.IsTrue(query.HonorGitIgnore);
		Assert.IsFalse(query.MatchCase);
	}
}
