using System.Runtime.Versioning;
using System.Security.AccessControl;
using System.Security.Principal;

namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Moves and copies folders on the real disk where a link, a folder that cannot be listed or a file
/// that another program holds changes what the operation does. The tests that need a link run wherever the session
/// can create a junction or a symbolic link, and the others run on Windows, where the disk refuses what they set up.
/// </summary>
[TestClass]
public sealed class LocalWritableFileTreeFileSystemFolderTests
{
	private readonly LocalWritableFileTreeFileSystem _fileSystem = LocalWritableFileTreeFileSystem.Instance;
	private readonly LocalWritableFileTreeFileSystem _crossVolume = new((_, _) => true);

	private static LocalWritableFileTreeFileSystem CreateCrossVolume(Action<string> afterFileCopy) =>
		new((_, _) => true, testHooks: new LocalWritableFileTreeFileSystemTestHooks { AfterFileCopy = afterFileCopy });

	private static void CreateFiles(string folder)
	{
		_ = Directory.CreateDirectory(folder);

		File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
		File.WriteAllText(Path.Combine(folder, "b.txt"), "b");
	}

	private static void CreateLink(string link, string target)
	{
		if (!TestLinks.TryCreateFolderLink(link, target))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");
	}

	// A link is removed by itself, so a failed test leaves no tree that a recursive cleanup could follow.
	private static void RemoveLinkIfPresent(string link)
	{
		if (Directory.Exists(link) && new DirectoryInfo(link).LinkTarget is not null)
			Directory.Delete(link, recursive: false);
	}

	[TestMethod]
	public void Move_OfAFolderThatHoldsALinkToAnotherVolume_IsRefusedAndChangesNothing()
	{
		using TemporaryFolder directory = new("localfs-");

		string outside = Path.Combine(directory.Path, "outside");
		string source = Path.Combine(directory.Path, "src");
		string link = Path.Combine(source, "sub", "ext");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(outside);
		_ = Directory.CreateDirectory(Path.Combine(source, "sub"));

		File.WriteAllText(Path.Combine(outside, "big.bin"), "big");
		File.WriteAllText(Path.Combine(source, "a.txt"), "a");

		CreateLink(link, outside);

		try
		{
			IOException failure = Assert.ThrowsExactly<IOException>(() => _crossVolume.Move(source, target, overwrite: false));

			Assert.Contains(link, failure.Message);
			Assert.IsFalse(Directory.Exists(target));
			Assert.IsTrue(File.Exists(Path.Combine(source, "a.txt")));
			Assert.IsTrue(new DirectoryInfo(link).LinkTarget is not null);
			Assert.IsTrue(File.Exists(Path.Combine(outside, "big.bin")));
		}
		finally
		{
			RemoveLinkIfPresent(link);
		}
	}

	[TestMethod]
	public void Move_OfAFolderThatHoldsALinkToAnotherVolume_ReportsTheFailureInTheWordsOfTheMessages()
	{
		using TemporaryFolder directory = new("localfs-");

		string outside = Path.Combine(directory.Path, "outside");
		string source = Path.Combine(directory.Path, "src");
		string link = Path.Combine(source, "ext");

		_ = Directory.CreateDirectory(outside);
		_ = Directory.CreateDirectory(source);

		CreateLink(link, outside);

		try
		{
			var fileSystem = new LocalWritableFileTreeFileSystem((_, _) => true, FileOperationMessages.Default with { FolderHoldsLinkFormat = "{0} enthaelt {1}" });

			IOException failure = Assert.ThrowsExactly<IOException>(() => fileSystem.Move(source, Path.Combine(directory.Path, "target"), overwrite: false));

			Assert.AreEqual($"{source} enthaelt {link}", failure.Message);
		}
		finally
		{
			RemoveLinkIfPresent(link);
		}
	}

	[TestMethod]
	public void Move_OfAFolderThatHoldsALinkToAnotherVolumeOverAFolder_KeepsTheFolderThatWasToBeReplaced()
	{
		using TemporaryFolder directory = new("localfs-");

		string outside = Path.Combine(directory.Path, "outside");
		string source = Path.Combine(directory.Path, "src");
		string link = Path.Combine(source, "ext");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(outside);
		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		CreateLink(link, outside);

		try
		{
			_ = Assert.ThrowsExactly<IOException>(() => _crossVolume.Move(source, target, overwrite: true));

			Assert.AreSequenceEqual(["old.txt"], Directory.GetFiles(target).Select(Path.GetFileName).ToArray());

			Assert.AreSequenceEqual(
				["outside", "src", "target"],
				Directory.GetDirectories(directory.Path).Select(Path.GetFileName).Order().ToArray()
			);
		}
		finally
		{
			RemoveLinkIfPresent(link);
		}
	}

	[TestMethod]
	public void Move_OfAFolderThatHoldsALinkOnTheSameVolume_KeepsTheLink()
	{
		using TemporaryFolder directory = new("localfs-");

		string outside = Path.Combine(directory.Path, "outside");
		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(outside);
		_ = Directory.CreateDirectory(source);

		File.WriteAllText(Path.Combine(outside, "big.bin"), "big");

		CreateLink(Path.Combine(source, "ext"), outside);

		try
		{
			_fileSystem.Move(source, target, overwrite: false);

			Assert.IsTrue(new DirectoryInfo(Path.Combine(target, "ext")).LinkTarget is not null);
			Assert.IsTrue(File.Exists(Path.Combine(outside, "big.bin")));
		}
		finally
		{
			RemoveLinkIfPresent(Path.Combine(target, "ext"));
		}
	}

	[TestMethod]
	public void Move_OfAFolderThatHoldsNoLinkToAnotherVolume_CopiesAndRemovesTheOriginal()
	{
		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(Path.Combine(source, "sub"));

		File.WriteAllText(Path.Combine(source, "sub", "a.txt"), "a");

		_crossVolume.Move(source, target, overwrite: false);

		Assert.IsFalse(Directory.Exists(source));
		Assert.AreEqual("a", File.ReadAllText(Path.Combine(target, "sub", "a.txt")));
	}

	[TestMethod]
	public void Move_OfAFolderToAnotherVolumeWhoseFileIsWrittenAfterItWasCopied_KeepsTheNewerFileAndSaysSo()
	{
		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");
		string? written = null;

		CreateFiles(source);

		LocalWritableFileTreeFileSystem fileSystem = CreateCrossVolume(afterFileCopy: copied =>
		{
			if (written is null)
				File.WriteAllText(written = copied, "the text of another program");
		});

		IOException failure = Assert.Throws<IOException>(() => fileSystem.Move(source, target, overwrite: false));

		Assert.Contains(source, failure.Message);
		Assert.Contains(target, failure.Message);
		Assert.AreEqual("the text of another program", File.ReadAllText(written!));
		Assert.AreSequenceEqual([written], Directory.GetFiles(source));
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Directory.GetFiles(target).Select(Path.GetFileName).Order().ToArray());
	}

	[TestMethod]
	public void Move_OfAFolderToAnotherVolumeWhoseCopyFindsAFileOfAnotherProgram_KeepsThatFileAndTheOriginal()
	{
		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");
		string? taken = null;

		CreateFiles(source);

		LocalWritableFileTreeFileSystem fileSystem = CreateCrossVolume(afterFileCopy: copied =>
		{
			taken ??= Path.Combine(target, Path.GetFileName(copied) == "a.txt" ? "b.txt" : "a.txt");
			File.WriteAllText(taken, "the text of another program");
		});

		_ = Assert.Throws<IOException>(() => fileSystem.Move(source, target, overwrite: false));

		Assert.AreSequenceEqual([taken], Directory.GetFiles(target));
		Assert.AreEqual("the text of another program", File.ReadAllText(taken!));
		Assert.AreSequenceEqual(["a.txt", "b.txt"], Directory.GetFiles(source).Select(Path.GetFileName).Order().ToArray());
	}

	[TestMethod]
	[DataRow(true, false)]
	[DataRow(false, false)]
	[DataRow(false, true)]
	public void Replace_OfAFolderByItselfThroughALink_FailsAndKeepsTheContent(bool isCopy, bool isAcrossVolumes)
	{
		using TemporaryFolder directory = new("localfs-");

		string folder = Path.Combine(directory.Path, "data", "lib");
		string link = Path.Combine(directory.Path, "project");
		string other = Path.Combine(link, "lib");
		LocalWritableFileTreeFileSystem fileSystem = isAcrossVolumes ? _crossVolume : _fileSystem;

		CreateFiles(folder);
		CreateLink(link, Path.Combine(directory.Path, "data"));

		try
		{
			IOException failure = Assert.ThrowsExactly<IOException>(() =>
			{
				if (isCopy)
					fileSystem.Copy(folder, other, overwrite: true);
				else
					fileSystem.Move(folder, other, overwrite: true);
			});

			Assert.Contains("already exists", failure.Message);
			Assert.AreEqual("a", File.ReadAllText(Path.Combine(folder, "a.txt")));
			Assert.AreEqual("b", File.ReadAllText(Path.Combine(folder, "b.txt")));
			Assert.HasCount(1, Directory.GetFileSystemEntries(Path.Combine(directory.Path, "data")));
		}
		finally
		{
			RemoveLinkIfPresent(link);
		}
	}

	[TestMethod]
	public void HasSameContent_TellsTheContentOfFilesOfAnyLengthApart()
	{
		using TemporaryFolder directory = new("localfs-");

		byte[] bytes = new byte[200_000];
		string first = Write("first", bytes);

		Assert.IsTrue(_fileSystem.HasSameContent(first, Write("same", bytes)));
		Assert.IsFalse(_fileSystem.HasSameContent(first, Write("shorter", bytes[1..])));

		bytes[^1] = 1;
		Assert.IsFalse(_fileSystem.HasSameContent(first, Write("other", bytes)));
		Assert.IsTrue(_fileSystem.HasSameContent(Write("empty", []), Write("empty too", [])));

		string Write(string name, byte[] content)
		{
			string path = Path.Combine(directory.Path, name);
			File.WriteAllBytes(path, content);

			return path;
		}
	}

	[TestMethod]
	public void Move_OfAFolderOverAFolderToAnotherVolumeWhoseOriginalCannotBeRemoved_KeepsTheCopyAndSaysSo()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("Only Windows refuses to delete a file that another handle holds open.");

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string target = Path.Combine(directory.Path, "target");

		_ = Directory.CreateDirectory(source);
		_ = Directory.CreateDirectory(target);

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(source, "held.txt"), "held");
		File.WriteAllText(Path.Combine(target, "old.txt"), "old");

		// The share mode lets the copy read the file and refuses the delete of it.
		using (new FileStream(path: Path.Combine(source, "held.txt"), mode: FileMode.Open, access: FileAccess.Read, share: FileShare.Read))
		{
			IOException failure = Assert.Throws<IOException>(() => _crossVolume.Move(source, target, overwrite: true));

			Assert.Contains(source, failure.Message);
			Assert.Contains(target, failure.Message);
			Assert.DoesNotContain("put back", failure.Message);
		}

		Assert.AreSequenceEqual(["a.txt", "held.txt"], Directory.GetFiles(target).Select(Path.GetFileName).Order().ToArray());
		Assert.AreSequenceEqual(["src", "target"], Directory.GetDirectories(directory.Path).Select(Path.GetFileName).Order().ToArray());
	}

	[TestMethod]
	[SupportedOSPlatform("windows")]
	public void Copy_OfAFolderWithAFolderThatCannotBeListed_FailsAndLeavesNoCopy()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The test denies the listing of a folder with an access control entry, which only Windows has.");

		using TemporaryFolder directory = new("localfs-");

		string source = Path.Combine(directory.Path, "src");
		string secret = Path.Combine(source, "secret");
		string target = Path.Combine(directory.Path, "copy");

		_ = Directory.CreateDirectory(secret);

		File.WriteAllText(Path.Combine(source, "a.txt"), "a");
		File.WriteAllText(Path.Combine(secret, "hidden.txt"), "hidden");

		FileSystemAccessRule deny = DenyListing(secret);

		try
		{
			_ = Assert.ThrowsExactly<UnauthorizedAccessException>(() => _fileSystem.Copy(source, target, overwrite: false));
			Assert.IsFalse(Directory.Exists(target));
		}
		finally
		{
			AllowListing(secret, deny);
		}
	}

	[SupportedOSPlatform("windows")]
	private static FileSystemAccessRule DenyListing(string folder)
	{
		var rule = new FileSystemAccessRule(WindowsIdentity.GetCurrent().User!, FileSystemRights.ListDirectory, AccessControlType.Deny);
		var info = new DirectoryInfo(folder);

		DirectorySecurity security = info.GetAccessControl();

		security.AddAccessRule(rule);
		info.SetAccessControl(security);

		return rule;
	}

	[SupportedOSPlatform("windows")]
	private static void AllowListing(string folder, FileSystemAccessRule deny)
	{
		var info = new DirectoryInfo(folder);

		DirectorySecurity security = info.GetAccessControl();

		_ = security.RemoveAccessRule(deny);
		info.SetAccessControl(security);
	}
}
