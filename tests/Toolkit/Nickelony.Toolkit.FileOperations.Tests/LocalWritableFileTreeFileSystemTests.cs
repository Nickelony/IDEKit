namespace Nickelony.Toolkit.FileOperations.Tests;

[TestClass]
public sealed class LocalWritableFileTreeFileSystemTests
{
	private readonly LocalWritableFileTreeFileSystem _fileSystem = LocalWritableFileTreeFileSystem.Instance;

	[TestMethod]
	public void CreateDirectoryAndFile_CreateEmptyItems()
	{
		using TemporaryFolder directory = new("localfs-");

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
		using TemporaryFolder directory = new("localfs-");
		string file = Path.Combine(directory.Path, "a.txt");

		DateTime written = DateTime.UnixEpoch.AddDays(10000);

		File.WriteAllText(file, "x");
		File.SetLastWriteTimeUtc(file, written);

		Assert.AreEqual(written, _fileSystem.GetLastWriteTimeUtc(file));
	}

	// Two moves meet at one free path again and again, and only one of them can have it.
	[TestMethod]
	public async Task Move_ToAPathThatAnotherMoveFillsMeanwhile_LosesNoFile()
	{
		using TemporaryFolder directory = new("localfs-");

		for (int round = 0; round < 1000; round++)
		{
			string folder = Path.Combine(directory.Path, $"{round}");
			string[] sources = [Path.Combine(folder, "a.txt"), Path.Combine(folder, "b.txt")];
			_ = Directory.CreateDirectory(folder);

			foreach (string source in sources)
				File.WriteAllText(source, source);

			using Barrier start = new(sources.Length);
			await Task.WhenAll(sources.Select(source => Task.Run(() => Move(source, start))));

			Assert.HasCount(sources.Length, Directory.GetFiles(folder), $"Round {round} lost a file.");
		}

		void Move(string source, Barrier start)
		{
			start.SignalAndWait();

			try
			{
				_fileSystem.Move(source, Path.Combine(Path.GetDirectoryName(source)!, "c.txt"), overwrite: false);
			}
			catch (IOException)
			{
				// The other move came first.
			}
		}
	}

	[TestMethod]
	public void Move_MovesAFileAndAFolderWithItsContent()
	{
		using TemporaryFolder directory = new("localfs-");
		string folder = Path.Combine(directory.Path, "src");
		_ = Directory.CreateDirectory(folder);
		File.WriteAllText(Path.Combine(folder, "a.txt"), "x");
		string target = Path.Combine(directory.Path, "moved");

		_fileSystem.Move(folder, target, overwrite: false);

		Assert.IsFalse(Directory.Exists(folder));
		Assert.AreEqual("x", File.ReadAllText(Path.Combine(target, "a.txt")));
	}

	[TestMethod]
	public void Move_OfAFolderOverAnotherFolder_ReplacesItAndLeavesNothingBehind()
	{
		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "new.txt"), "new");
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		_fileSystem.Move(source, target, overwrite: true);

		Assert.AreSequenceEqual(["new.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray());
		Assert.AreSequenceEqual(["target"], Directory.GetDirectories(directory.Path).Select(Path.GetFileName).ToArray());
	}

	[TestMethod]
	public void Move_OfAFolderOverAnotherFolderThatFails_KeepsTheFolderThatWasToBeReplaced()
	{
		using TemporaryFolder directory = new("localfs-");

		string target = Path.Combine(directory.Path, "target");
		string inner = Path.Combine(target, "inner");

		_ = Directory.CreateDirectory(inner);
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		// The source lies inside the folder it would replace, so it is gone once that folder is set aside and the move fails.
		Assert.ThrowsExactly<DirectoryNotFoundException>(() => _fileSystem.Move(inner, target, overwrite: true));

		Assert.AreEqual("old", File.ReadAllText(Path.Combine(target, "old.txt")));
		Assert.IsTrue(Directory.Exists(inner));

		Assert.AreSequenceEqual(["target"], Directory.GetDirectories(directory.Path).Select(Path.GetFileName).ToArray());
	}

	[TestMethod]
	public void Move_OfAFolderToAnotherVolume_CopiesItAndDeletesTheOriginal()
	{
		LocalWritableFileTreeFileSystem crossVolume = new((_, _) => true);

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(Path.Combine(source, "inner"));

		File.WriteAllText(Path.Combine(source, "inner", "a.txt"), "x");

		crossVolume.Move(source, target, overwrite: false);

		Assert.IsFalse(Directory.Exists(source));
		Assert.AreEqual("x", File.ReadAllText(Path.Combine(target, "inner", "a.txt")));
	}

	[TestMethod]
	public void Move_OfAFolderToAnotherVolumeOverAFolder_ReplacesItAndLeavesNothingBehind()
	{
		LocalWritableFileTreeFileSystem crossVolume = new((_, _) => true);

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "new.txt"), "new");
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		crossVolume.Move(source, target, overwrite: true);

		Assert.AreSequenceEqual(["new.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray());
		Assert.AreSequenceEqual(["target"], Directory.GetDirectories(directory.Path).Select(Path.GetFileName).ToArray());
	}

	[TestMethod]
	public void Move_OfAFolderToAnotherVolumeWhoseCopyFails_KeepsTheOriginalAndLeavesNoPartialCopy()
	{
		LocalWritableFileTreeFileSystem crossVolume = new((_, _) => true);

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(source, "a.txt"), "x");
		File.WriteAllText(target, "a file holds the name");

		Assert.ThrowsExactly<IOException>(() => crossVolume.Move(source, target, overwrite: false));

		Assert.AreEqual("x", File.ReadAllText(Path.Combine(source, "a.txt")));
		Assert.AreEqual("a file holds the name", File.ReadAllText(target));
	}

	[TestMethod]
	public void AreOnDifferentVolumes_TellsTwoPathsApartByTheirRoot()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Roots such as drive letters exist on Windows only.");

		Assert.IsTrue(LocalWritableFileTreeFileSystem.AreOnDifferentVolumes(@"C:\a\b", @"D:\a\b"));
		Assert.IsFalse(LocalWritableFileTreeFileSystem.AreOnDifferentVolumes(@"C:\a\b", @"c:\x\y"));
		Assert.IsTrue(LocalWritableFileTreeFileSystem.AreOnDifferentVolumes(@"C:\a", @"\\server\share\a"));
	}

	[TestMethod]
	public void Copy_CopiesAFolderRecursivelyAndKeepsTheSource()
	{
		using TemporaryFolder directory = new("localfs-");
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
		using TemporaryFolder directory = new("localfs-");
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
		using TemporaryFolder directory = new("localfs-");
		string file = Path.Combine(directory.Path, "a.txt");
		File.WriteAllText(file, "x");

		Assert.ThrowsExactly<IOException>(() => _fileSystem.Delete(file, onlyIfEmpty: true));
		_fileSystem.Delete(file, onlyIfEmpty: false);

		Assert.IsFalse(File.Exists(file));
	}

	[TestMethod]
	public void Delete_OfAFolderWithAReadOnlyFile_RemovesTheWholeFolder()
	{
		using TemporaryFolder directory = new("localfs-");
		string folder = Path.Combine(directory.Path, "d");
		_ = Directory.CreateDirectory(Path.Combine(folder, "sub"));

		File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
		ReadOnlyTestHelpers.Create(Path.Combine(folder, "sub", "ro.txt"), "ro");
		File.WriteAllText(Path.Combine(folder, "z.txt"), "z");

		try
		{
			_fileSystem.Delete(folder, onlyIfEmpty: false);
			Assert.IsFalse(Directory.Exists(folder));
		}
		finally
		{
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public void Delete_OfAReadOnlyFile_RemovesIt()
	{
		using TemporaryFolder directory = new("localfs-");
		string file = Path.Combine(directory.Path, "ro.txt");

		ReadOnlyTestHelpers.Create(file, "ro");

		try
		{
			_fileSystem.Delete(file, onlyIfEmpty: false);
			Assert.IsFalse(File.Exists(file));
		}
		finally
		{
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public void Move_OfAFolderWithAReadOnlyFileToAnotherVolume_RemovesTheOriginalAndKeepsTheCopy()
	{
		LocalWritableFileTreeFileSystem crossVolume = new((_, _) => true);

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		ReadOnlyTestHelpers.Create(Path.Combine(source, "ro.txt"), "ro");

		try
		{
			crossVolume.Move(source, target, overwrite: false);

			Assert.IsFalse(Directory.Exists(source));
			Assert.AreEqual("ro", File.ReadAllText(Path.Combine(target, "ro.txt")));
		}
		finally
		{
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public void Move_OfAFolderToAnotherVolumeWhoseOriginalCannotBeRemoved_KeepsTheCopyAndSaysWhereItIs()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows refuses to delete a file that another handle holds open.");

		LocalWritableFileTreeFileSystem crossVolume = new((_, _) => true);

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(source, "held.txt"), "held");

		// The share mode lets the copy read the file and refuses the delete of it.
		using (new FileStream(path: Path.Combine(source, "held.txt"), mode: FileMode.Open, access: FileAccess.Read, share: FileShare.Read))
		{
			IOException failure = Assert.Throws<IOException>(() => crossVolume.Move(source, target, overwrite: false));
			Assert.Contains(target, failure.Message);
		}

		Assert.AreEqual("held", File.ReadAllText(Path.Combine(target, "held.txt")));
		Assert.AreEqual("a", File.ReadAllText(Path.Combine(target, "a.txt")));
	}

	[TestMethod]
	public void Copy_OfAFolderThatFailsHalfway_RemovesTheCopyItStarted()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows refuses to read a file that another handle holds exclusively.");

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "copy");

		_ = Directory.CreateDirectory(Path.Combine(source, "sub"));

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(source, "z.txt"), "z");
		File.WriteAllText(Path.Combine(source, "sub", "c.txt"), "c");

		using (new FileStream(path: Path.Combine(source, "z.txt"), mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None))
			_ = Assert.ThrowsExactly<IOException>(() => _fileSystem.Copy(source, target, overwrite: false));

		Assert.IsFalse(Directory.Exists(target));
		Assert.IsTrue(File.Exists(Path.Combine(source, "z.txt")));
	}

	[TestMethod]
	public void Copy_OfAFolderOverAFolderThatFails_KeepsTheFolderThatWasToBeReplaced()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows refuses to read a file that another handle holds exclusively.");

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(source, "z.txt"), "z");
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		using (new FileStream(path: Path.Combine(source, "z.txt"), mode: FileMode.Open, access: FileAccess.ReadWrite, share: FileShare.None))
			_ = Assert.ThrowsExactly<IOException>(() => _fileSystem.Copy(source, target, overwrite: true));

		Assert.AreSequenceEqual(["old.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray());
		Assert.AreSequenceEqual(["src", "target"], Directory.GetDirectories(directory.Path).Select(Path.GetFileName).Order().ToArray());
	}

	[TestMethod]
	public void Copy_OfAFolderWithOverwrite_ReplacesTheFolderLikeAMoveDoes()
	{
		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "new.txt"), "new");
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		_fileSystem.Copy(source, target, overwrite: true);

		Assert.AreSequenceEqual(["new.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray());
		Assert.AreSequenceEqual(["src", "target"], Directory.GetDirectories(directory.Path).Select(Path.GetFileName).Order().ToArray());
		Assert.IsTrue(File.Exists(Path.Combine(source, "new.txt")));
	}

	[TestMethod]
	public void Copy_OfAFolderOverAFolderWithoutOverwrite_ThrowsAndKeepsTheFolder()
	{
		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "new.txt"), "new");
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		_ = Assert.ThrowsExactly<IOException>(() => _fileSystem.Copy(source, target, overwrite: false));

		Assert.AreSequenceEqual(["old.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray());
	}

	[TestMethod]
	public void Copy_OfAFolderWithALink_SkipsTheLinkAsTheListingDoes()
	{
		using TemporaryFolder directory = new("localfs-");

		string outside = Path.Combine(directory.Path, "outside");
		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "copy");

		_ = Directory.CreateDirectory(outside);
		_ = Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(outside, "big.bin"), "big");
		File.WriteAllText(Path.Combine(source, "a.txt"), "a");

		if (!TestLinks.TryCreateFolderLink(Path.Combine(source, "lib"), outside))
			Assert.Inconclusive("The session cannot create a link.");

		_fileSystem.Copy(source, target, overwrite: false);

		Assert.AreSequenceEqual(["a.txt"], Directory.GetFileSystemEntries(target).Select(Path.GetFileName).ToArray());
	}

	[TestMethod]
	public void ReadDirectory_ListsTheEntriesLikeTheReadOnlySystem()
	{
		using TemporaryFolder directory = new("localfs-");
		File.WriteAllText(Path.Combine(directory.Path, "a.txt"), "x");
		_ = Directory.CreateDirectory(Path.Combine(directory.Path, "sub"));

		string[] names = [.. _fileSystem.ReadDirectory(directory.Path).Select(entry => entry.Name).Order()];

		Assert.AreSequenceEqual(["a.txt", "sub"], names);
		Assert.AreEqual(FileAttributes.Directory, _fileSystem.GetAttributes(Path.Combine(directory.Path, "sub")) & FileAttributes.Directory);
	}
}
