using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>
/// Pins the name that a root folder gets in the application data of the user: a fixed value for fixed input, because hosts and runs must agree on it.
/// </summary>
[TestClass]
public sealed class WorkspaceStateHashTests
{
	[TestMethod]
	public void Compute_WhereCaseIsIgnored_IsTheSha256PrefixOfTheUpperCasedPath()
	{
		Assert.AreEqual("c4942530aa22b1e9c7d03f08c5d01de9", WorkspaceStateHash.Compute(@"C:\Work\Level", LocalPathComparisonPolicy.CaseInsensitive));
	}

	[TestMethod]
	public void Compute_WhereCaseMatters_IsTheSha256PrefixOfThePathAsGiven()
	{
		Assert.AreEqual("d1573353f592c31b0076ca88e74859c2", WorkspaceStateHash.Compute(@"C:\Work\Level", LocalPathComparisonPolicy.CaseSensitive));
		Assert.AreEqual("ba58499e4e376a4b3f1a74a733067ef0", WorkspaceStateHash.Compute("/home/user/work", LocalPathComparisonPolicy.CaseSensitive));
	}

	[TestMethod]
	public void Compute_WhereCaseIsIgnored_GivesEverySpellingTheSameName()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.CaseInsensitive;

		Assert.AreEqual(WorkspaceStateHash.Compute(@"C:\Work\Level", policy), WorkspaceStateHash.Compute(@"c:\work\LEVEL", policy));
	}

	[TestMethod]
	public void Compute_WhereCaseMatters_SeparatesTheSpellings()
	{
		LocalPathComparisonPolicy policy = LocalPathComparisonPolicy.CaseSensitive;

		Assert.AreNotEqual(WorkspaceStateHash.Compute(@"C:\Work\Level", policy), WorkspaceStateHash.Compute(@"c:\work\level", policy));
	}

	[TestMethod]
	public void Compute_OfAPathWithNonAsciiCharacters_HashesItsUtf8Bytes()
	{
		string path = "/home/\u00DCser/w\u00F6rk";

		Assert.AreEqual("a7c261798a56d76c71b6f07b44604ae2", WorkspaceStateHash.Compute(path, LocalPathComparisonPolicy.CaseSensitive));
		Assert.AreEqual(
			WorkspaceStateHash.Compute("/HOME/\u00DCSER/W\u00D6RK", LocalPathComparisonPolicy.CaseSensitive),
			WorkspaceStateHash.Compute(path, LocalPathComparisonPolicy.CaseInsensitive)
		);
	}
}
