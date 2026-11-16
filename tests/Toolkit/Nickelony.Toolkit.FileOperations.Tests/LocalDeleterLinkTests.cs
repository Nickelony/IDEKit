namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Deletes folders that hold a link on the real disk. A junction needs no privilege on Windows, so these tests run
/// wherever the session can create a junction or a symbolic link, and report themselves inconclusive otherwise.
/// </summary>
[TestClass]
public sealed class LocalDeleterLinkTests
{
	private readonly LocalWritableFileTreeFileSystem _fileSystem = LocalWritableFileTreeFileSystem.Instance;

	private static string CreateOutsideFolder(string root)
	{
		string outside = Path.Combine(root, "outside");

		_ = Directory.CreateDirectory(outside);
		ReadOnlyTestHelpers.Create(Path.Combine(outside, "precious.txt"), "precious");

		return outside;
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
	public void Delete_OfAFolderThatHoldsALink_RemovesTheWholeFolderAndKeepsTheTarget()
	{
		using TemporaryDirectory directory = new("localdel-");

		string outside = CreateOutsideFolder(directory.Path);
		string folder = Path.Combine(directory.Path, "d");
		string link = Path.Combine(folder, "sub", "ext");

		_ = Directory.CreateDirectory(Path.Combine(folder, "sub"));

		File.WriteAllText(Path.Combine(folder, "a.txt"), "a");
		File.WriteAllText(Path.Combine(folder, "sub", "z.txt"), "z");

		CreateLink(link, outside);

		try
		{
			_fileSystem.Delete(folder, onlyIfEmpty: false);

			Assert.IsFalse(Directory.Exists(folder));
			Assert.AreEqual("precious", File.ReadAllText(Path.Combine(outside, "precious.txt")));
			Assert.IsTrue(File.GetAttributes(Path.Combine(outside, "precious.txt")).HasFlag(FileAttributes.ReadOnly));
		}
		finally
		{
			RemoveLinkIfPresent(link);
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public void Delete_OfAFolderThatHoldsALinkAndAReadOnlyFile_RemovesTheWholeFolderAndKeepsTheTarget()
	{
		using TemporaryDirectory directory = new("localdel-");

		string outside = CreateOutsideFolder(directory.Path);
		string folder = Path.Combine(directory.Path, "d");
		string link = Path.Combine(folder, "ext");

		_ = Directory.CreateDirectory(folder);

		ReadOnlyTestHelpers.Create(Path.Combine(folder, "ro.txt"), "ro");
		CreateLink(link, outside);

		try
		{
			_fileSystem.Delete(folder, onlyIfEmpty: false);

			Assert.IsFalse(Directory.Exists(folder));
			Assert.IsTrue(File.GetAttributes(Path.Combine(outside, "precious.txt")).HasFlag(FileAttributes.ReadOnly));
		}
		finally
		{
			RemoveLinkIfPresent(link);
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public void Delete_OfAFolderThatHoldsAReadOnlyLink_RemovesTheWholeFolderAndKeepsTheTarget()
	{
		using TemporaryDirectory directory = new("localdel-");

		string outside = CreateOutsideFolder(directory.Path);
		string folder = Path.Combine(directory.Path, "d");
		string link = Path.Combine(folder, "ext");

		_ = Directory.CreateDirectory(folder);

		File.WriteAllText(Path.Combine(folder, "a.txt"), "a");

		CreateLink(link, outside);
		File.SetAttributes(link, File.GetAttributes(link) | FileAttributes.ReadOnly);

		try
		{
			_fileSystem.Delete(folder, onlyIfEmpty: false);

			Assert.IsFalse(Directory.Exists(folder));
			Assert.AreEqual("precious", File.ReadAllText(Path.Combine(outside, "precious.txt")));
		}
		finally
		{
			if (Directory.Exists(link))
				File.SetAttributes(link, File.GetAttributes(link) & ~FileAttributes.ReadOnly);

			RemoveLinkIfPresent(link);
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public void Delete_OfALinkItself_RemovesTheLinkAndNeverTouchesTheTarget()
	{
		using TemporaryDirectory directory = new("localdel-");

		string outside = CreateOutsideFolder(directory.Path);
		string link = Path.Combine(directory.Path, "ext");

		CreateLink(link, outside);
		File.SetAttributes(link, File.GetAttributes(link) | FileAttributes.ReadOnly);

		try
		{
			_fileSystem.Delete(link, onlyIfEmpty: false);

			Assert.IsFalse(Directory.Exists(link));
			Assert.IsTrue(File.Exists(Path.Combine(outside, "precious.txt")));
			Assert.IsTrue(File.GetAttributes(Path.Combine(outside, "precious.txt")).HasFlag(FileAttributes.ReadOnly));
		}
		finally
		{
			if (Directory.Exists(link))
				File.SetAttributes(link, File.GetAttributes(link) & ~FileAttributes.ReadOnly);

			RemoveLinkIfPresent(link);
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}

	[TestMethod]
	public async Task DeletePermanentlyAsync_OfAFolderThatHoldsALink_CompletesAndRemovesTheFolder()
	{
		using TemporaryDirectory directory = new("localdel-");

		string outside = CreateOutsideFolder(directory.Path);
		string folder = LocalPath.Normalize(Path.Combine(directory.Path, "d"));
		string link = Path.Combine(folder, "sub", "ext");

		_ = Directory.CreateDirectory(Path.Combine(folder, "sub"));

		File.WriteAllText(Path.Combine(folder, "sub", "z.txt"), "z");

		CreateLink(link, outside);

		FileOperationService service = new(_fileSystem);

		try
		{
			FileOperationResult result = await service.DeletePermanentlyAsync([folder], CancellationToken.None);

			Assert.AreEqual(FileOperationOutcome.Completed, result.Outcome);
			Assert.IsFalse(Directory.Exists(folder));
			Assert.IsTrue(File.Exists(Path.Combine(outside, "precious.txt")));
		}
		finally
		{
			RemoveLinkIfPresent(link);
			ReadOnlyTestHelpers.ClearBelow(directory.Path);
		}
	}
}
