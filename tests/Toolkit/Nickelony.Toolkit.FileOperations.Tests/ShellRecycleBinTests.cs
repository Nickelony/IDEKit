using System.Runtime.Versioning;

namespace Nickelony.Toolkit.FileOperations.Tests;

/// <summary>
/// Covers the recycle bin of Windows: an item leaves its place for the bin, a missing item is refused, and the
/// prediction of the drive type names a share and a relative path as not recyclable.
/// </summary>
[TestClass]
[OSCondition(OperatingSystems.Windows)]
[SupportedOSPlatform("windows")]
public sealed class ShellRecycleBinTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private static string NewTemporaryFolder()
	{
		string path = Path.Combine(Path.GetTempPath(), "recycle-test-" + Guid.NewGuid().ToString("N"));

		Directory.CreateDirectory(path);

		return path;
	}

	[TestMethod]
	public void Recycle_OfAFile_RemovesItFromItsFolder()
	{
		string folder = NewTemporaryFolder();

		try
		{
			string file = Path.Combine(folder, "recycled.txt");
			File.WriteAllText(file, "x");

			ShellRecycleBin.Recycle(file);

			Assert.IsFalse(File.Exists(file));
			Assert.IsTrue(Directory.Exists(folder), "Only the item goes, not its folder.");
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	[TestMethod]
	public async Task RecycleAsync_OfAFolderWithContent_RemovesTheWholeFolder()
	{
		string parent = NewTemporaryFolder();

		try
		{
			string folder = Path.Combine(parent, "recycled");
			Directory.CreateDirectory(Path.Combine(folder, "inner"));
			File.WriteAllText(Path.Combine(folder, "inner", "a.txt"), "x");

			await ShellRecycleBin.RecycleAsync(folder, Token);

			Assert.IsFalse(Directory.Exists(folder));
		}
		finally
		{
			Directory.Delete(parent, recursive: true);
		}
	}

	[TestMethod]
	public void Recycle_OfAMissingItem_ThrowsFileNotFound()
	{
		string missing = Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N"));

		var exception = Assert.ThrowsExactly<FileNotFoundException>(() => ShellRecycleBin.Recycle(missing));

		Assert.AreEqual(missing, exception.FileName);
	}

	// A share has no recycle bin, so the shell would delete the file for good: the recycle bin refuses and the file stays.
	[TestMethod]
	public void Recycle_OfAFileOnAShare_RefusesAndKeepsTheFile()
	{
		string folder = NewTemporaryFolder();

		try
		{
			string file = Path.Combine(folder, "kept.txt");
			File.WriteAllText(file, "x");

			string root = Path.GetPathRoot(file)!;
			string share = $@"\\localhost\{root[0]}$\{file[root.Length..]}";

			if (!File.Exists(share))
				Assert.Inconclusive($"The administrative share {share} is not reachable from this session.");

			Assert.ThrowsExactly<IOException>(() => ShellRecycleBin.Recycle(share));
			Assert.IsTrue(File.Exists(file), "Nothing is deleted permanently.");
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	[TestMethod]
	public void Recycle_OfABlankPath_Throws() => Assert.ThrowsExactly<ArgumentException>(() => ShellRecycleBin.Recycle(" "));

	[TestMethod]
	public async Task RecycleAsync_OfACanceledToken_DoesNotRecycle()
	{
		string folder = NewTemporaryFolder();

		try
		{
			string file = Path.Combine(folder, "kept.txt");
			File.WriteAllText(file, "x");
			using var canceled = new CancellationTokenSource();
			await canceled.CancelAsync();

			await Assert.ThrowsAsync<TaskCanceledException>(() => ShellRecycleBin.RecycleAsync(file, canceled.Token));

			Assert.IsTrue(File.Exists(file));
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	[TestMethod]
	public void CanRecycle_OfAPathOnAFixedDrive_IsTrue() => Assert.IsTrue(ShellRecycleBin.CanRecycle(Path.GetTempPath()));

	[TestMethod]
	public void CanRecycle_OfANetworkShare_IsFalse() => Assert.IsFalse(ShellRecycleBin.CanRecycle(@"\\server\share\folder\file.txt"));

	[TestMethod]
	public void CanRecycle_OfABlankPath_Throws() => Assert.ThrowsExactly<ArgumentException>(() => ShellRecycleBin.CanRecycle(""));
}
