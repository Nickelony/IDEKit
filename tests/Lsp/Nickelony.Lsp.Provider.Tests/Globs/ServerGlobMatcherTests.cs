namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers the glob grammar of a server: alternatives, the case rule, and the patterns that accept every path.
/// </summary>
[TestClass]
public sealed class ServerGlobMatcherTests
{
	private static ServerGlobMatcher Glob(string pattern, bool ignoreCase = false) => new(pattern, new LocalPathComparisonPolicy(ignoreCase));

	[TestMethod]
	public void Matches_NestedAlternatives_ExpandEachCombination()
	{
		ServerGlobMatcher glob = Glob("src/{a,b/{c,d}}/*.lua");

		Assert.IsTrue(glob.Matches("src/a/x.lua"));
		Assert.IsTrue(glob.Matches("src/b/c/x.lua"));
		Assert.IsTrue(glob.Matches("src/b/d/x.lua"));
		Assert.IsFalse(glob.Matches("src/b/e/x.lua"));
	}

	[TestMethod]
	public void Matches_FollowsTheCaseRuleItWasGiven()
	{
		Assert.IsTrue(Glob("**/*.LUA", ignoreCase: true).Matches("a/b.lua"));
		Assert.IsFalse(Glob("**/*.LUA", ignoreCase: false).Matches("a/b.lua"));
	}

	[TestMethod]
	public void Matches_APatternWithACharacterRange_AcceptsEveryCandidate() => Assert.IsTrue(Glob("**/file.[0-9]").Matches("anything/at/all.txt"));

	[TestMethod]
	public void Matches_APatternWithMoreAlternativesThanTheBound_AcceptsEveryCandidate()
	{
		ServerGlobMatcher glob = Glob("{a,b}{a,b}{a,b}{a,b}{a,b}{a,b}{a,b}/x.lua");
		Assert.IsTrue(glob.Matches("unrelated/path.txt"));
	}

	[TestMethod]
	public void MatchesAny_AcceptsWhenOneCandidateMatches()
	{
		ServerGlobMatcher glob = Glob("**/*.lua");

		Assert.IsTrue(glob.MatchesAny(["x.txt", "y/z.lua"]));
		Assert.IsFalse(glob.MatchesAny(["x.txt", "y/z.md"]));
	}

	[TestMethod]
	public void CandidatesOf_ListsThePathRelativeToEveryHoldingRootAndTheAbsolutePath()
	{
		string path = Path.Combine(TestPaths.Root, "Scripts", "a.lua");

		string[] candidates = ServerGlobMatcher.CandidatesOf(path, [TestPaths.Root, TestPaths.SecondaryRoot], TestPaths.IdentityPolicy.Comparer);

		Assert.AreEqual("Scripts/a.lua", candidates[0]);
		Assert.HasCount(2, candidates);
		Assert.DoesNotStartWith("/", candidates[^1]);
		Assert.EndsWith("Scripts/a.lua", candidates[^1]);
	}
}
