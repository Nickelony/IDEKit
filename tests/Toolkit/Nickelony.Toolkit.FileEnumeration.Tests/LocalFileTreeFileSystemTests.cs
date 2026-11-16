namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>Covers what the local disk answers to the contract that a walk and a file list read.</summary>
[TestClass]
public sealed class LocalFileTreeFileSystemTests
{
	[TestMethod]
	public void ReadDirectory_ListsTheFilesAndFoldersOfOneLevel()
	{
		using var host = new FolderTestHost();

		string file = host.Write("a.txt");

		host.Write("sub/b.txt");

		IReadOnlyList<FileTreeEntry> entries = LocalFileTreeFileSystem.Instance.ReadDirectory(host.Root);

		FileTreeEntry[] ordered = [.. entries.OrderBy(entry => entry.Name, StringComparer.Ordinal)];

		Assert.HasCount(2, ordered);
		Assert.AreEqual((file, "a.txt", false), (ordered[0].FilePath, ordered[0].Name, ordered[0].IsDirectory));
		Assert.AreEqual((host.PathOf("sub"), "sub", true), (ordered[1].FilePath, ordered[1].Name, ordered[1].IsDirectory));
	}

	[TestMethod]
	public void ReadDirectory_ReportsTheAttributesOfEachEntry_AndNeverTheReparsePoint()
	{
		using var host = new FolderTestHost();

		// A name that starts with a dot is hidden on Unix, and a Windows entry needs the attribute.
		string hiddenName = OperatingSystem.IsWindows() ? "secret.txt" : ".secret.txt";
		string hidden = host.Write(hiddenName);

		host.Write("plain.txt");
		host.Write("sub/b.txt");

		if (OperatingSystem.IsWindows())
			File.SetAttributes(hidden, FileAttributes.Hidden);

		var attributes = LocalFileTreeFileSystem
			.Instance.ReadDirectory(host.Root)
			.ToDictionary(entry => entry.Name, entry => entry.Attributes, StringComparer.Ordinal);

		Assert.IsTrue(attributes[hiddenName].HasFlag(FileAttributes.Hidden));
		Assert.IsFalse(attributes["plain.txt"].HasFlag(FileAttributes.Hidden));
		Assert.IsTrue(attributes["sub"].HasFlag(FileAttributes.Directory));
		Assert.IsTrue(attributes.Values.All(value => !value.HasFlag(FileAttributes.ReparsePoint)));
	}

	[TestMethod]
	public void ReadDirectory_AFolderThatDoesNotExist_Throws()
	{
		using var host = new FolderTestHost();
		Assert.ThrowsExactly<DirectoryNotFoundException>(() => LocalFileTreeFileSystem.Instance.ReadDirectory(host.PathOf("missing")));
	}

	[TestMethod]
	public void GetAttributes_MarksAFolderAndAMissingPathThrows()
	{
		using var host = new FolderTestHost();

		string file = host.Write("sub/a.txt");

		Assert.IsTrue(LocalFileTreeFileSystem.Instance.GetAttributes(host.PathOf("sub")).HasFlag(FileAttributes.Directory));
		Assert.IsFalse(LocalFileTreeFileSystem.Instance.GetAttributes(file).HasFlag(FileAttributes.Directory));

		Assert.ThrowsExactly<FileNotFoundException>(() => LocalFileTreeFileSystem.Instance.GetAttributes(host.PathOf("sub/missing.txt")));
	}

	[TestMethod]
	public void ReadDirectory_LeavesOutTheLinksAndKeepsTheFilesTheyNameAndTheFolders()
	{
		using var host = new FolderTestHost();

		string file = host.Write("a.txt");
		string target = host.Write("real/b.txt");

		if (!TestLinks.TryCreateFolderLink(host.PathOf("folder-link"), Path.GetDirectoryName(target)!))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		// A link to a file needs a privilege that a session may lack, and the list then has nothing to leave out.
		_ = TestLinks.TryCreateFileLink(host.PathOf("file-link.txt"), file);

		Assert.AreSequenceEqual(
			["a.txt", "real"],
			LocalFileTreeFileSystem.Instance.ReadDirectory(host.Root).Select(entry => entry.Name).Order(StringComparer.Ordinal)
		);
	}

	[TestMethod]
	public void GetAttributes_ReportsTheReparsePointOfALinkAndOfNothingElse()
	{
		using var host = new FolderTestHost();

		string file = host.Write("a.txt");
		string target = host.Write("real/b.txt");

		if (!TestLinks.TryCreateFolderLink(host.PathOf("folder-link"), Path.GetDirectoryName(target)!))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");

		Assert.IsTrue(LocalFileTreeFileSystem.Instance.GetAttributes(host.PathOf("folder-link")).HasFlag(FileAttributes.ReparsePoint));
		Assert.IsFalse(LocalFileTreeFileSystem.Instance.GetAttributes(host.PathOf("real")).HasFlag(FileAttributes.ReparsePoint));
		Assert.IsFalse(LocalFileTreeFileSystem.Instance.GetAttributes(file).HasFlag(FileAttributes.ReparsePoint));
	}

	[TestMethod]
	public void DirectoryExists_TellsAFolderFromAFileAndAMissingPath()
	{
		using var host = new FolderTestHost();

		string file = host.Write("sub/a.txt");

		Assert.IsTrue(LocalFileTreeFileSystem.Instance.DirectoryExists(host.PathOf("sub")));
		Assert.IsFalse(LocalFileTreeFileSystem.Instance.DirectoryExists(file));
		Assert.IsFalse(LocalFileTreeFileSystem.Instance.DirectoryExists(host.PathOf("missing")));
	}

	[TestMethod]
	public void ReadText_ReadsAFileAndAnswersNullForAMissingOne()
	{
		using var host = new FolderTestHost();

		string file = host.Write("a.txt", "hello");

		Assert.AreEqual("hello", LocalFileTreeFileSystem.Instance.ReadText(file));
		Assert.IsNull(LocalFileTreeFileSystem.Instance.ReadText(host.PathOf("missing.txt")));
	}

	[TestMethod]
	public void GetPathOnDisk_AnExactName_IsTheFullPathOfTheEntry()
	{
		using var host = new FolderTestHost();

		host.Write("File.TXT");

		Assert.AreEqual(host.PathOf("File.TXT"), LocalFileTreeFileSystem.Instance.GetPathOnDisk(host.Root, "File.TXT"));
	}
}
