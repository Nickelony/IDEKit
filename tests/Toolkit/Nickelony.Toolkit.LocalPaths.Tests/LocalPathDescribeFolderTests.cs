namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>Covers how a folder is described by its path below the root folder that holds it.</summary>
[TestClass]
public sealed class LocalPathDescribeFolderTests
{
	private static readonly string s_base = Path.Combine(Path.GetTempPath(), "DescribeFolderTests");
	private static readonly string s_work = Path.Combine(s_base, "work");
	private static readonly string s_lib = Path.Combine(s_base, "lib");

	private static readonly LocalPathComparisonPolicy s_pathComparison = LocalPathComparisonPolicy.CaseInsensitive;

	[TestMethod]
	public void DescribeFolder_AFolderBelowTheOnlyRoot_IsItsPathBelowTheRootWithSlashes() =>
		Assert.AreEqual("src/deep", LocalPath.DescribeFolder([s_work], Path.Combine(s_work, "src", "deep"), s_pathComparison));

	[TestMethod]
	public void DescribeFolder_TheOnlyRootItself_HasNoDescription() => Assert.IsNull(LocalPath.DescribeFolder([s_work], s_work, s_pathComparison));

	[TestMethod]
	public void DescribeFolder_SeveralRoots_PutTheNameOfTheRootInFront()
	{
		string[] roots = [s_work, s_lib];

		Assert.AreEqual("lib/src", LocalPath.DescribeFolder(roots, Path.Combine(s_lib, "src"), s_pathComparison));
		Assert.AreEqual("work", LocalPath.DescribeFolder(roots, s_work, s_pathComparison));
	}

	[TestMethod]
	public void DescribeFolder_AFolderNoRootHolds_IsItsOwnPath()
	{
		string elsewhere = Path.Combine(s_base, "elsewhere", "src");

		Assert.AreEqual(elsewhere, LocalPath.DescribeFolder([s_work], elsewhere, s_pathComparison));
		Assert.AreEqual(elsewhere, LocalPath.DescribeFolder([], elsewhere, s_pathComparison));
	}

	[TestMethod]
	public void DescribeFolder_ASiblingThatSharesTheNamePrefix_IsNotBelowTheRoot()
	{
		string sibling = s_work + "-extra";
		Assert.AreEqual(sibling, LocalPath.DescribeFolder([s_work], sibling, s_pathComparison));
	}

	[TestMethod]
	public void DescribeFolder_TheCaseFollowsThePolicy()
	{
		string upper = Path.Combine(s_work.ToUpperInvariant(), "src");

		Assert.AreEqual("src", LocalPath.DescribeFolder([s_work], upper, LocalPathComparisonPolicy.CaseInsensitive));
		Assert.AreEqual(upper, LocalPath.DescribeFolder([s_work], upper, LocalPathComparisonPolicy.CaseSensitive));
	}

	[TestMethod]
	public void DescribeFolder_WithAComparer_ReadsEachFolderNameByTheRuleOfItsVolume()
	{
		string volume = Path.Combine(s_work, "cs");

		DocumentUriComparer comparer = new DocumentIdentityPolicy
		{
			DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
			VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseSensitive },
		}.Comparer;

		string[] roots = [Path.Combine(s_work.ToUpperInvariant(), "cs", "Src")];

		// The default rule reads the spelling of the volume root, and the volume tells Src and SRC apart.
		Assert.AreEqual("deep", LocalPath.DescribeFolder(roots, Path.Combine(volume, "Src", "deep"), comparer));
		Assert.IsNull(LocalPath.DescribeFolder(roots, Path.Combine(volume, "Src"), comparer));

		string variant = Path.Combine(volume, "SRC", "deep");

		Assert.AreEqual(variant, LocalPath.DescribeFolder(roots, variant, comparer));
		Assert.AreEqual("SRC/deep", LocalPath.DescribeFolder([s_work], Path.Combine(s_work, "SRC", "deep"), comparer));
	}

	[TestMethod]
	public void DescribeFolder_WithAComparer_NullArguments_Throw()
	{
		DocumentUriComparer comparer = new DocumentIdentityPolicy().Comparer;

		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder([s_work], s_work, (DocumentUriComparer)null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder(null!, s_work, comparer));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder([s_work], null!, comparer));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder([null!], s_work, comparer));
	}

	[TestMethod]
	public void DescribeFolder_NullArguments_Throw()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder(null!, s_work, s_pathComparison));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder([s_work], null!, s_pathComparison));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.DescribeFolder([null!], s_work, s_pathComparison));
	}
}
