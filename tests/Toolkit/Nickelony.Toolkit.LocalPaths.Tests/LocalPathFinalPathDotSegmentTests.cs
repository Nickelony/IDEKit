namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers a <c>..</c> that a caller writes after a link: Windows collapses it as text before it reads the disk, and a
/// Unix-like system leaves the place that the link leads to, so each platform answers as its own system opens the path.
/// </summary>
[TestClass]
public sealed class LocalPathFinalPathDotSegmentTests
{
	private static readonly LocalPathComparisonPolicy s_policy = LocalPathComparisonPolicy.ForCurrentPlatform;

	[TestMethod]
	public void TryGetFinalPath_OfAParentSegmentAfterAFolderLink_AnswersAsTheSystemOpensThePath()
	{
		using var folder = new LinkedFolder();

		folder.CreateFile("a.txt");
		folder.CreateFile("deep", "a.txt");
		string link = folder.CreateFolderLink(folder.PathOf("link"), folder.PathOf("deep", "target"));

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(link, "..", "a.txt"), out string finalPath));

		// Windows reads link\..\a.txt as the file next to the link, and a Unix-like system as the file next to the target of the link.
		string expected = OperatingSystem.IsWindows() ? Path.Combine(folder.FinalRoot, "a.txt") : Path.Combine(folder.FinalRoot, "deep", "a.txt");

		Assert.AreEqual(expected, finalPath);
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAParentSegmentAfterALinkThatLeadsOutside_FollowsTheSystem()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		folder.CreateFile("outside", "x", "keep.txt");
		folder.CreateFile("outside", "secret.txt");
		folder.CreateFile("inside", "secret.txt");
		string link = folder.CreateFolderLink(Path.Combine(inside, "link"), folder.PathOf("outside", "x"));

		bool through = LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(link, "..", "secret.txt"), inside, s_policy);

		// Windows collapses the text to inside\secret.txt, which is the file that Win32 opens, so it is inside. A Unix-like system opens
		// outside\secret.txt, because the parent of the link target is the folder outside, so the path leads out.
		Assert.AreEqual(OperatingSystem.IsWindows(), through);
	}
}
