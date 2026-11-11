namespace Nickelony.Toolkit.TreeList.Files.Tests;

[TestClass]
public sealed class LocalWritableFileTreeFileSystemTests
{
	private readonly LocalWritableFileTreeFileSystem _fileSystem = LocalWritableFileTreeFileSystem.Instance;

	[TestMethod]
	public void CreateDirectoryAndFile_CreateEmptyItems()
	{
		using TemporaryDirectory directory = new("localfs-");

		string folder = LocalPath.Normalize(Path.Combine(directory.Path, "sub"));
		string file = LocalPath.Normalize(Path.Combine(folder, "a.txt"));

		_fileSystem.CreateDirectory(folder);
		_fileSystem.CreateFile(file);

		Assert.IsTrue(_fileSystem.DirectoryExists(folder));
		Assert.IsTrue(_fileSystem.FileExists(file));
		Assert.AreEqual(0, _fileSystem.GetFileLength(file));
		Assert.ThrowsExactly<IOException>(() => _fileSystem.CreateFile(file));
	}

	[TestMethod]
	public void GetLastWriteTimeUtc_ReportsTheTimeOfTheLastWriteOfAFile()
	{
		using TemporaryDirectory directory = new("localfs-");
		string file = Path.Combine(directory.Path, "a.txt");

		DateTime written = DateTime.UnixEpoch.AddDays(10000);

		File.WriteAllText(file, "x");
		File.SetLastWriteTimeUtc(file, written);

		Assert.AreEqual(written, _fileSystem.GetLastWriteTimeUtc(file));
	}

	[TestMethod]
	public void Move_MovesAFileAndAFolderWithItsContent()
	{
		using TemporaryDirectory directory = new("localfs-");
		string folder = Path.Combine(directory.Path, "src");
		_ = Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, "a.txt"), "x");
		string target = Path.Combine(directory.Path, "moved");

		_fileSystem.Move(folder, target, overwrite: false);

		Assert.IsFalse(Directory.Exists(folder));
		Assert.AreEqual("x", File.ReadAllText(Path.Combine(target, "a.txt")));
	}

	[TestMethod]
	public void Copy_CopiesAFolderRecursivelyAndKeepsTheSource()
	{
		using TemporaryDirectory directory = new("localfs-");
		string folder = Path.Combine(directory.Path, "src");
		_ = Directory.CreateDirectory(Path.Combine(folder, "inner"));
		File.WriteAllText(Path.Combine(folder, "inner", "a.txt"), "x");
		string copy = Path.Combine(directory.Path, "copy");

		_fileSystem.Copy(folder, copy, overwrite: false);

		Assert.AreEqual("x", File.ReadAllText(Path.Combine(copy, "inner", "a.txt")));
		Assert.IsTrue(File.Exists(Path.Combine(folder, "inner", "a.txt")));
	}

	[TestMethod]
	public void Delete_RemovesAFolderWithItsContent_AndOnlyIfEmptyRefusesANonEmptyOne()
	{
		using TemporaryDirectory directory = new("localfs-");
		string folder = Path.Combine(directory.Path, "src");
		_ = Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, "a.txt"), "x");

		Assert.ThrowsExactly<IOException>(() => _fileSystem.Delete(folder, onlyIfEmpty: true));
		_fileSystem.Delete(folder, onlyIfEmpty: false);

		Assert.IsFalse(Directory.Exists(folder));
	}

	[TestMethod]
	public void Delete_OnlyIfEmpty_RefusesAFileWithContent()
	{
		using TemporaryDirectory directory = new("localfs-");
		string file = Path.Combine(directory.Path, "a.txt");
		File.WriteAllText(file, "x");

		Assert.ThrowsExactly<IOException>(() => _fileSystem.Delete(file, onlyIfEmpty: true));
		_fileSystem.Delete(file, onlyIfEmpty: false);

		Assert.IsFalse(File.Exists(file));
	}

	[TestMethod]
	public void ReadFolder_ListsTheEntriesLikeTheReadOnlySystem()
	{
		using TemporaryDirectory directory = new("localfs-");
		File.WriteAllText(Path.Combine(directory.Path, "a.txt"), "x");
		_ = Directory.CreateDirectory(Path.Combine(directory.Path, "sub"));

		string[] names = [.. _fileSystem.ReadFolder(directory.Path).Select(entry => entry.Name).Order()];

		CollectionAssert.AreEqual(new[] { "a.txt", "sub" }, names);
		Assert.AreEqual(FileAttributes.Directory, _fileSystem.GetAttributes(Path.Combine(directory.Path, "sub")) & FileAttributes.Directory);
	}
}
