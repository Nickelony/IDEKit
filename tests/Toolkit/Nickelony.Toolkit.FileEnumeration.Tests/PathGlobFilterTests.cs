using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>
/// Covers the globs that keep files and folders out of a walk: what a glob with and without a slash matches,
/// and the casing.
/// </summary>
[TestClass]
public sealed class PathGlobFilterTests
{
	private static PathGlobFilter FilterOf(string[] globs, bool ignoreCase = true) => new(globs, new LocalPathComparisonPolicy(ignoreCase));

	[TestMethod]
	public void Constructor_NullGlobs_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new PathGlobFilter(null!, LocalPathComparisonPolicy.CaseSensitive));

	[TestMethod]
	public void Matches_ANullPath_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => FilterOf(["bin"]).Matches(null!));

	[TestMethod]
	public void MatchesPathOrAncestor_ANullPath_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => FilterOf(["bin"]).MatchesPathOrAncestor(null!));

	[TestMethod]
	public void Matches_AGlobWithoutASlash_MatchesTheLastNameOnly()
	{
		PathGlobFilter filter = FilterOf(["*.lua"]);

		Assert.IsTrue(filter.Matches("a.lua"));
		Assert.IsTrue(filter.Matches("src/deep/a.lua"));
		Assert.IsFalse(filter.Matches("a.lua/readme.txt"));
	}

	[TestMethod]
	public void Matches_APathGlob_MatchesTheWholePathAndNotTheFoldersAboveIt()
	{
		PathGlobFilter filter = FilterOf(["src/**/*.cs"]);

		Assert.IsTrue(filter.Matches("src/a.cs"));
		Assert.IsTrue(filter.Matches("src/x/y/a.cs"));
		Assert.IsFalse(filter.Matches("other/a.cs"));
		Assert.IsFalse(filter.Matches("src/x/a.txt"));
	}

	[TestMethod]
	public void Matches_FollowsTheCaseRuleOfTheComparison()
	{
		Assert.IsTrue(FilterOf(["**/*.LUA"], ignoreCase: true).Matches("a/b.lua"));
		Assert.IsFalse(FilterOf(["**/*.LUA"], ignoreCase: false).Matches("a/b.lua"));
	}

	[TestMethod]
	public void MatchesPathOrAncestor_NoGlobs_ExcludesNothing() => Assert.IsFalse(FilterOf([]).MatchesPathOrAncestor("bin/debug/a.dll"));

	[TestMethod]
	public void MatchesPathOrAncestor_AGlobWithoutASlash_MatchesTheNameOfAFolderOrAFileAtAnyDepth()
	{
		PathGlobFilter filter = FilterOf(["bin", "*.tmp"]);

		Assert.IsTrue(filter.MatchesPathOrAncestor("bin"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("bin/a.dll"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/lib/bin/deep/a.dll"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/x.tmp"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("src/binary/a.dll"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("src/a.cs"));
	}

	[TestMethod]
	public void MatchesPathOrAncestor_AGlobWithASlash_MatchesThePathFromTheRootAndEverythingBelowIt()
	{
		PathGlobFilter filter = FilterOf(["docs/build", "src/*/generated"]);

		Assert.IsTrue(filter.MatchesPathOrAncestor("docs/build"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("docs/build/a.html"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/app/generated/a.cs"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("other/docs/build/a.html"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("docs/source/a.md"));
	}

	[TestMethod]
	[DataRow("/bin", "bin", true)]
	[DataRow("/bin", "bin/a.dll", true)]
	[DataRow("/bin", "src/bin", false)]
	[DataRow("/bin", "src/bin/a.dll", false)]
	[DataRow("\\bin", "bin/a.dll", true)]
	[DataRow("\\bin", "src/bin/a.dll", false)]
	[DataRow("  /bin  ", "src/bin/a.dll", false)]
	[DataRow("/*.tmp", "a.tmp", true)]
	[DataRow("/*.tmp", "src/a.tmp", false)]
	[DataRow("/src/obj", "src/obj/a.dll", true)]
	[DataRow("/src/obj", "other/src/obj/a.dll", false)]
	[DataRow("/**/bin", "src/bin/a.dll", true)]
	public void MatchesPathOrAncestor_ALeadingSlash_AnchorsTheGlobAtTheRoot(string glob, string path, bool expected) =>
		Assert.AreEqual(expected, FilterOf([glob]).MatchesPathOrAncestor(path));

	[TestMethod]
	public void MatchesPathOrAncestor_ATrailingSlashAlone_StaysAnyDepth()
	{
		PathGlobFilter filter = FilterOf(["bin/"]);

		Assert.IsTrue(filter.MatchesPathOrAncestor("bin/a.dll"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/bin"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/bin/a.dll"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("src/binary/a.dll"));
	}

	[TestMethod]
	public void Matches_ALeadingSlash_ComparesThePathOfTheEntry()
	{
		PathGlobFilter filter = FilterOf(["/bin"]);

		Assert.IsTrue(filter.Matches("bin"));
		Assert.IsFalse(filter.Matches("src/bin"));
	}

	[TestMethod]
	public void MatchesPathOrAncestor_ALeadingAnyDepthMark_IsTheSameAsTheGlobWithoutIt()
	{
		PathGlobFilter filter = FilterOf(["**/obj", "**/**/.git/"]);

		Assert.IsTrue(filter.MatchesPathOrAncestor("obj/a.cs"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/obj/a.cs"));
		Assert.IsTrue(filter.MatchesPathOrAncestor(".git/config"));
	}

	[TestMethod]
	[DataRow("**/bin/**", "bin", true)]
	[DataRow("**/bin/**", "bin/a.dll", true)]
	[DataRow("**/bin/**", "src/bin", true)]
	[DataRow("**/bin/**", "src/lib/bin/deep/a.dll", true)]
	[DataRow("**/bin/**", "src/binary/a.dll", false)]
	[DataRow("**/bin/**", "src/a.dll", false)]
	[DataRow("src/**/obj", "src/obj", true)]
	[DataRow("src/**/obj", "src/obj/a.dll", true)]
	[DataRow("src/**/obj", "src/x/y/obj/a.dll", true)]
	[DataRow("src/**/obj", "obj/a.dll", false)]
	[DataRow("src/**/obj", "other/src/obj/a.dll", false)]
	[DataRow("**/docs/build", "docs/build/a.html", true)]
	[DataRow("**/docs/build", "site/docs/build/a.html", true)]
	[DataRow("**/docs/build", "docs/builds/a.html", false)]
	[DataRow("**/docs/build", "docs/a.html", false)]
	[DataRow("docs/**", "docs", true)]
	[DataRow("docs/**", "docs/a/b.md", true)]
	[DataRow("docs/**", "other/docs/a.md", false)]
	[DataRow("a/**/b/**/c", "a/b/c", true)]
	[DataRow("a/**/b/**/c", "a/x/b/y/z/c/d", true)]
	[DataRow("a/**/b/**/c", "a/x/c", false)]
	[DataRow("**/**/bin", "x/bin/a", true)]
	[DataRow("**/*.tmp", "a.tmp", true)]
	[DataRow("**/*.tmp", "x/y/a.tmp", true)]
	[DataRow("**/*.tmp", "x/a.tmpl", false)]
	[DataRow("**", "a/b.cs", true)]
	[DataRow("**/", "a.cs", true)]
	public void MatchesPathOrAncestor_TheAnyDepthSegment_MatchesZeroOrMoreSegmentsAnywhereInAGlob(string glob, string path, bool expected) =>
		Assert.AreEqual(expected, FilterOf([glob]).MatchesPathOrAncestor(path));

	[TestMethod]
	public void MatchesPathOrAncestor_AStarInAPathGlob_StaysInsideOneSegment()
	{
		PathGlobFilter filter = FilterOf(["src/*/generated"]);

		Assert.IsTrue(filter.MatchesPathOrAncestor("src/app/generated/a.cs"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("src/app/deep/generated/a.cs"));
		Assert.IsFalse(filter.MatchesPathOrAncestor("src/generated/a.cs"));
	}

	[TestMethod]
	public void MatchesPathOrAncestor_BackslashesInAGlob_ReadAsSlashes() => Assert.IsTrue(FilterOf(["docs\\build"]).MatchesPathOrAncestor("docs/build/a.html"));

	[TestMethod]
	public void MatchesPathOrAncestor_TheCaseFollowsThePolicy()
	{
		Assert.IsTrue(FilterOf(["BIN"], ignoreCase: true).MatchesPathOrAncestor("src/bin/a.dll"));
		Assert.IsFalse(FilterOf(["BIN"], ignoreCase: false).MatchesPathOrAncestor("src/bin/a.dll"));
		Assert.IsTrue(FilterOf(["BIN"], ignoreCase: false).MatchesPathOrAncestor("src/BIN/a.dll"));
	}

	[TestMethod]
	public void Matches_ChecksOnlyTheEntryItself()
	{
		PathGlobFilter filter = FilterOf(["bin"]);

		Assert.IsTrue(filter.Matches("src/bin"));
		Assert.IsFalse(filter.Matches("src/bin/a.dll"));
	}

	[TestMethod]
	public void MatchesPathOrAncestor_ADeepPathBelowAMatchingFolder_MatchesAlthoughTheEntryAloneDoesNot()
	{
		PathGlobFilter filter = FilterOf(["bin", "docs/build"]);

		Assert.IsFalse(filter.Matches("src/bin/a.dll"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("src/bin/a.dll"));
		Assert.IsFalse(filter.Matches("docs/build/site/a.html"));
		Assert.IsTrue(filter.MatchesPathOrAncestor("docs/build/site/a.html"));
	}

	[TestMethod]
	public void Constructor_BlankAndSlashOnlyGlobs_AreIgnored()
	{
		PathGlobFilter filter = FilterOf(["  ", "/", " \\ "]);
		Assert.IsFalse(filter.MatchesPathOrAncestor("a/b.cs"));
	}
}
