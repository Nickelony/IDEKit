namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the final path of a path through what a Unix-like system has: a link whose target is relative, which the
/// walk reads from the folder that holds the link, and the realpath spelling of the temporary folder.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Linux | OperatingSystems.OSX)]
public sealed class LocalPathFinalPathUnixTests
{
	private static readonly LocalPathComparisonPolicy s_policy = LocalPathComparisonPolicy.ForCurrentPlatform;

	[TestMethod]
	public void TryGetFinalPath_OfALinkWithARelativeTarget_ReturnsTheTarget()
	{
		using var folder = new LinkedFolder();

		folder.CreateFile("a", "real.txt");
		folder.CreateFolder("b");

		string link = folder.CreateFileLink(folder.PathOf("b", "link.txt"), "../a/real.txt");

		Assert.IsTrue(LocalPath.TryGetFinalPath(link, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "a", "real.txt"), finalPath);
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkWithARelativeTargetThatLeavesTheFolder_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		folder.CreateFile("outside", "secret.txt");

		string link = folder.CreateFolderSymbolicLink(Path.Combine(inside, "up"), "../outside");

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(link, "secret.txt"), inside, s_policy));
	}

	[TestMethod]
	public void TryGetFinalPath_OfTheTemporaryFolder_IsItsOwnFinalPath()
	{
		using var folder = new LinkedFolder();

		// On macOS the temporary folder lies below /var, which is a link to /private/var, so the first answer already holds no link.
		Assert.IsTrue(LocalPath.TryGetFinalPath(folder.FinalRoot, out string again));
		Assert.AreEqual(folder.FinalRoot, again);
	}
}
