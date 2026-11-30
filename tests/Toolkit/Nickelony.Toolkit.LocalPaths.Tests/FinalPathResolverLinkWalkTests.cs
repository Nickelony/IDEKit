namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the walk that resolves a path on Linux and macOS over real links, on every platform where the session may create
/// them, so the link targets that the framework reads are exercised on Windows too although Windows asks the file system.
/// </summary>
[TestClass]
public sealed class FinalPathResolverLinkWalkTests
{
	// The walk keeps the spelling of a path that holds no link, so the root of a fixture is its own expectation.
	private static string WalkRoot(LinkedFolder folder)
	{
		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(folder.Root, out string walkedRoot));
		return walkedRoot;
	}

	[TestMethod]
	public void TryResolveByLinks_OfAnExistingFileAndAMissingTail_ReturnsThePathsUnchanged()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("a", "b.txt");

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(file, out string finalPath));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "a", "b.txt"), finalPath);

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(folder.PathOf("a", "new", "deeper.txt"), out string withTail));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "a", "new", "deeper.txt"), withTail);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkToAFileWithAnAbsoluteTarget_ReturnsTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFile("target.txt");
		string link = folder.CreateFileLink(folder.PathOf("link.txt"), target);

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(link, out string finalPath));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "target.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALinkWhoseTargetIsRelativeToTheFolderOfTheLink_ReturnsTheTarget()
	{
		using var folder = new LinkedFolder();

		folder.CreateFile("a", "real.txt");
		folder.CreateFolder("b");

		// The target names the folder that holds the link and goes up from it, as a link made with a relative target does.
		string link = folder.CreateFileLink(folder.PathOf("b", "link.txt"), Path.Combine("..", "a", "real.txt"));

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(link, out string finalPath));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "a", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAFileBelowALinkToAFolderInTheMiddleOfThePath_FollowsThatLink()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "sub", "real.txt");
		string link = folder.CreateFolderLink(folder.PathOf("link"), target);

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(Path.Combine(link, "sub", "real.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "target", "sub", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAMissingFileBelowALinkToAFolder_AppendsItToTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string link = folder.CreateFolderLink(folder.PathOf("link"), target);

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(Path.Combine(link, "sub", "later.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "target", "sub", "later.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfAChainOfLinks_ReturnsTheFinalTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFile("real.txt");
		string second = folder.CreateFileLink(folder.PathOf("second.txt"), target);
		string first = folder.CreateFileLink(folder.PathOf("first.txt"), second);

		Assert.IsTrue(FinalPathResolver.TryResolveByLinks(first, out string finalPath));
		Assert.AreEqual(Path.Combine(WalkRoot(folder), "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfADanglingLink_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string link = folder.CreateFileLink(folder.PathOf("dangling.txt"), folder.PathOf("missing.txt"));

		Assert.IsFalse(FinalPathResolver.TryResolveByLinks(link, out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);
	}

	[TestMethod]
	public void TryResolveByLinks_OfALoopOfLinks_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string first = folder.PathOf("first.txt");
		string second = folder.PathOf("second.txt");

		folder.CreateFileLink(first, second);
		folder.CreateFileLink(second, first);

		Assert.IsFalse(FinalPathResolver.TryResolveByLinks(first, out _));
	}
}
