namespace Nickelony.Toolkit.FileEnumeration.Tests;

/// <summary>Covers what the local disk answers to the contract that a walk and a file list read.</summary>
[TestClass]
public sealed class LocalFileTreeFileSystemTests
{
	[TestMethod]
	public void ReadFolder_ListsTheFilesAndFoldersOfOneLevel()
	{
		using var host = new FolderTestHost();

		string file = host.Write("a.txt");

		host.Write("sub/b.txt");

		IReadOnlyList<FileTreeEntry> entries = LocalFileTreeFileSystem.Instance.ReadFolder(host.Root);

		Assert.AreSequenceEqual(
			[new FileTreeEntry(file, "a.txt", IsDirectory: false), new FileTreeEntry(host.PathOf("sub"), "sub", IsDirectory: true)],
			entries.OrderBy(entry => entry.Name, StringComparer.Ordinal)
		);
	}

	[TestMethod]
	public void ReadFolder_AFolderThatDoesNotExist_Throws()
	{
		using var host = new FolderTestHost();
		Assert.ThrowsExactly<DirectoryNotFoundException>(() => LocalFileTreeFileSystem.Instance.ReadFolder(host.PathOf("missing")));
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
