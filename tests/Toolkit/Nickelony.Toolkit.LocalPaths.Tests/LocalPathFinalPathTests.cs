namespace Nickelony.Toolkit.LocalPaths.Tests;

/// <summary>
/// Covers the final path of a path on the real disk, through the symbolic links that a session may create on every
/// platform: a link to a file and to a folder, a chain, a link that leads outside, a part that does not exist yet and
/// a link that cannot be followed.
/// </summary>
[TestClass]
public sealed class LocalPathFinalPathTests
{
	private static readonly LocalPathComparisonPolicy s_policy = LocalPathComparisonPolicy.ForCurrentPlatform;

	[TestMethod]
	public void TryGetFinalPath_OfAnExistingFile_ReturnsItsOwnPath()
	{
		using var folder = new LinkedFolder();

		string file = folder.CreateFile("a.txt");

		Assert.IsTrue(LocalPath.TryGetFinalPath(file, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "a.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAPathWhoseTailDoesNotExist_AppendsTheTailToTheExistingPart()
	{
		using var folder = new LinkedFolder();

		string existing = folder.CreateFolder("existing");

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(existing, "new", "deeper", "file.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "existing", "new", "deeper", "file.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAPathWithATrailingAlternateSeparator_ReturnsTheNormalizedPath()
	{
		using var folder = new LinkedFolder();

		folder.CreateFolder("a");

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(folder.Root, "a") + Path.AltDirectorySeparatorChar, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "a"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfASymbolicLinkToAFile_ReturnsTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFile("target", "real.txt");
		string link = folder.CreateFileLink(folder.PathOf("link.txt"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(link, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAFileBelowALinkToAFolder_ReturnsThePathInTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "sub", "real.txt");
		string link = folder.CreateFolderLink(folder.PathOf("link"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(link, "sub", "real.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "sub", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAFileThatDoesNotExistYetBelowALinkToAFolder_ReturnsThePathInTheTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string link = folder.CreateFolderLink(folder.PathOf("link"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(link, "sub", "created-later.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "sub", "created-later.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAChainOfFileLinks_ReturnsTheFinalTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFile("real.txt");
		string second = folder.CreateFileLink(folder.PathOf("second.txt"), target);
		string first = folder.CreateFileLink(folder.PathOf("first.txt"), second);

		Assert.IsTrue(LocalPath.TryGetFinalPath(first, out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAChainOfFolderLinks_ReturnsThePathInTheFinalTarget()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		folder.CreateFile("target", "real.txt");
		string second = folder.CreateFolderLink(folder.PathOf("second"), target);
		string first = folder.CreateFolderLink(folder.PathOf("first"), second);

		Assert.IsTrue(LocalPath.TryGetFinalPath(Path.Combine(first, "real.txt"), out string finalPath));
		Assert.AreEqual(Path.Combine(folder.FinalRoot, "target", "real.txt"), finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfADanglingFileLink_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string link = folder.CreateFileLink(folder.PathOf("dangling.txt"), folder.PathOf("missing.txt"));

		Assert.IsFalse(LocalPath.TryGetFinalPath(link, out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAPathBelowADanglingFolderLink_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string link = folder.CreateFolderSymbolicLink(folder.PathOf("dangling"), folder.PathOf("missing"));

		Assert.IsFalse(LocalPath.TryGetFinalPath(link, out _));
		Assert.IsFalse(LocalPath.TryGetFinalPath(Path.Combine(link, "file.txt"), out _));
	}

	[TestMethod]
	public void TryGetFinalPath_OfALinkWhoseTargetWasDeleted_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string target = folder.CreateFolder("target");
		string link = folder.CreateFolderLink(folder.PathOf("link"), target);

		Assert.IsTrue(LocalPath.TryGetFinalPath(link, out _));

		Directory.Delete(target);

		Assert.IsFalse(LocalPath.TryGetFinalPath(link, out _));
		Assert.IsFalse(LocalPath.TryGetFinalPath(Path.Combine(link, "file.txt"), out _));
	}

	[TestMethod]
	public void TryGetFinalPath_OfALoopOfLinks_ReturnsFalse()
	{
		using var folder = new LinkedFolder();

		string first = folder.PathOf("first.txt");
		string second = folder.PathOf("second.txt");

		folder.CreateFileLink(first, second);
		folder.CreateFileLink(second, first);

		Assert.IsFalse(LocalPath.TryGetFinalPath(first, out _));
	}

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("relative.txt")]
	[DataRow("../relative.txt")]
	public void TryGetFinalPath_OfAPathThatIsNotFullyQualified_ReturnsFalse(string? path)
	{
		Assert.IsFalse(LocalPath.TryGetFinalPath(path, out string finalPath));
		Assert.AreEqual(string.Empty, finalPath);
	}

	[TestMethod]
	public void TryGetFinalPath_OfAVolumeRoot_ReturnsTheRoot()
	{
		string root = Path.GetPathRoot(Path.GetTempPath())!;

		Assert.IsTrue(LocalPath.TryGetFinalPath(root, out string finalPath));
		Assert.AreEqual(Path.GetPathRoot(finalPath), finalPath);
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAFileInsideTheFolder_IsTrue()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string file = folder.CreateFile("inside", "sub", "a.txt");

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(file, inside, s_policy));
		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(inside, inside, s_policy));
		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(inside, "not", "there.txt"), inside, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfASiblingThatSharesTheNamePrefix_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string sibling = folder.CreateFile("inside2", "a.txt");

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(sibling, inside, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAFileLinkInsideThatLeadsOutside_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string secret = folder.CreateFile("outside", "secret.txt");
		string link = folder.CreateFileLink(Path.Combine(inside, "innocent.txt"), secret);

		Assert.IsTrue(LocalPath.IsFolderOrDescendant(link, inside, s_policy), "The text of the path says it is inside.");
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(link, inside, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAFolderLinkInsideThatLeadsOutside_IsFalseForEveryPathBelowIt()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string outside = folder.CreateFolder("outside");
		folder.CreateFile("outside", "secret.txt");
		string link = folder.CreateFolderLink(Path.Combine(inside, "linked"), outside);

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(link, "secret.txt"), inside, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(link, "not-yet.txt"), inside, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(link, inside, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkInsideThatStaysInside_IsTrue()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string real = folder.CreateFolder("inside", "real");
		folder.CreateFile("inside", "real", "a.txt");
		string link = folder.CreateFolderLink(Path.Combine(inside, "alias"), real);

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(link, "a.txt"), inside, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_WhenTheFolderIsItselfALink_HoldsItsFilesAndNothingElse()
	{
		using var folder = new LinkedFolder();

		string real = folder.CreateFolder("real");
		folder.CreateFile("real", "a.txt");
		folder.CreateFile("other", "b.txt");
		string alias = folder.CreateFolderLink(folder.PathOf("alias"), real);

		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(alias, "a.txt"), alias, s_policy));
		Assert.IsTrue(
			LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(real, "a.txt"), alias, s_policy),
			"The real folder is the link target."
		);
		Assert.IsTrue(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(alias, "a.txt"), real, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(folder.PathOf("other", "b.txt"), alias, s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfALinkThatCannotBeFollowed_IsFalse()
	{
		using var folder = new LinkedFolder();

		string inside = folder.CreateFolder("inside");
		string dangling = folder.CreateFileLink(Path.Combine(inside, "dangling.txt"), folder.PathOf("missing.txt"));

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(dangling, inside, s_policy));
		Assert.IsFalse(
			LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(inside, "file.txt"), dangling, s_policy),
			"A folder that cannot be resolved holds nothing."
		);
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfAPathOrFolderThatIsRelative_IsFalse()
	{
		using var folder = new LinkedFolder();

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks("relative.txt", folder.Root, s_policy));
		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(folder.Root, "a.txt"), "relative", s_policy));
	}

	[TestMethod]
	public void IsFolderOrDescendantThroughLinks_OfANullPathOrFolder_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.IsFolderOrDescendantThroughLinks(null!, "folder", s_policy));
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalPath.IsFolderOrDescendantThroughLinks("path", null!, s_policy));
	}

	[TestMethod]
	[DataRow("")]
	[DataRow("   ")]
	[DataRow("relative")]
	public void IsFolderOrDescendantThroughLinks_OfABlankOrRelativeFolder_IsFalse(string folder)
	{
		using var linked = new LinkedFolder();

		Assert.IsFalse(LocalPath.IsFolderOrDescendantThroughLinks(Path.Combine(linked.Root, "a.txt"), folder, s_policy));
	}
}
