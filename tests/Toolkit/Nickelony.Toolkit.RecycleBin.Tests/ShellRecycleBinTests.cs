using System.Runtime.Versioning;

namespace Nickelony.Toolkit.RecycleBin.Tests;

/// <summary>
/// Covers the recycle bin of Windows: an item leaves its place for the bin and the call returns where it went, a missing
/// item is refused, and the prediction of the drive type names a share and a relative path as not recyclable.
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

	// Removes only the item that a test recycled, and the record that the shell keeps beside it ("$R..." and "$I..."), so the
	// recycle bin of the user is left as it was. It deletes nothing and fails the test when a path is not such an item: a full
	// path whose name starts with the prefix, in a folder named for a SID, in the "$Recycle.Bin" folder. So the bin itself and a
	// SID folder are never deleted.
	private static void DeleteFromBin(string binPath)
	{
		AssertIsBinItem(binPath, "$R");

		string itemName = Path.GetFileName(binPath);
		string recordPath = Path.Combine(Path.GetDirectoryName(binPath) ?? string.Empty, "$I" + itemName[2..]);

		AssertIsBinItem(recordPath, "$I");

		if (Directory.Exists(binPath))
			Directory.Delete(binPath, recursive: true);
		else
			File.Delete(binPath);

		File.Delete(recordPath);
	}

	private static void AssertIsBinItem(string path, string prefix)
	{
		string name = Path.GetFileName(path);
		string? sidFolder = Path.GetDirectoryName(path);
		string? bin = sidFolder is null ? null : Path.GetDirectoryName(sidFolder);

		bool isBinItem =
			Path.IsPathFullyQualified(path)
			&& name.Length > prefix.Length
			&& name.StartsWith(prefix, StringComparison.Ordinal)
			&& sidFolder is not null
			&& Path.GetFileName(sidFolder).StartsWith("S-1-", StringComparison.Ordinal)
			&& bin is not null
			&& string.Equals(Path.GetFileName(bin), "$Recycle.Bin", StringComparison.OrdinalIgnoreCase);

		if (!isBinItem)
			Assert.Fail($"The path '{path}' is not a '{prefix}' item in a SID folder of a recycle bin, so the test does not delete it.");
	}

	[TestMethod]
	public void Recycle_OfAFile_ReturnsThePathInTheBin()
	{
		string folder = NewTemporaryFolder();

		try
		{
			string file = Path.Combine(folder, "returned.txt");
			File.WriteAllText(file, "kept in the bin");

			RecycleResult result = ShellRecycleBin.Recycle(file);

			Assert.AreEqual(RecycleOutcome.Recycled, result.Outcome, result.Failure?.Message);
			Assert.IsNull(result.Failure);
			Assert.IsNotNull(result.RecycledPath);

			string binPath = result.RecycledPath;

			try
			{
				Assert.IsFalse(File.Exists(file));
				Assert.IsTrue(Path.IsPathFullyQualified(binPath), $"The path '{binPath}' is not a full path.");
				Assert.IsTrue(File.Exists(binPath), $"The returned path '{binPath}' is not the recycled file.");
				Assert.AreEqual("kept in the bin", File.ReadAllText(binPath));
				Assert.IsTrue(binPath.Contains("$Recycle.Bin", StringComparison.OrdinalIgnoreCase), $"The path '{binPath}' is not in a recycle bin.");
			}
			finally
			{
				DeleteFromBin(binPath);
			}
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	[TestMethod]
	public async Task RecycleAsync_OfAFolder_ReturnsThePathInTheBin()
	{
		string parent = NewTemporaryFolder();

		try
		{
			string folder = Path.Combine(parent, "returned");
			Directory.CreateDirectory(folder);
			File.WriteAllText(Path.Combine(folder, "a.txt"), "x");

			RecycleResult result = await ShellRecycleBin.RecycleAsync(folder, Token);

			Assert.AreEqual(RecycleOutcome.Recycled, result.Outcome, result.Failure?.Message);
			Assert.IsNotNull(result.RecycledPath);

			string binPath = result.RecycledPath;

			try
			{
				Assert.IsFalse(Directory.Exists(folder));
				Assert.IsTrue(Directory.Exists(binPath), $"The returned path '{binPath}' is not the recycled folder.");
				Assert.IsTrue(File.Exists(Path.Combine(binPath, "a.txt")));
			}
			finally
			{
				DeleteFromBin(binPath);
			}
		}
		finally
		{
			Directory.Delete(parent, recursive: true);
		}
	}

	[TestMethod]
	public void Recycle_OfAFile_RemovesItFromItsFolder()
	{
		string folder = NewTemporaryFolder();

		try
		{
			string file = Path.Combine(folder, "recycled.txt");
			File.WriteAllText(file, "x");

			RecycleResult result = ShellRecycleBin.Recycle(file);

			Assert.AreEqual(RecycleOutcome.Recycled, result.Outcome, result.Failure?.Message);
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

			RecycleResult result = await ShellRecycleBin.RecycleAsync(folder, Token);

			Assert.AreEqual(RecycleOutcome.Recycled, result.Outcome, result.Failure?.Message);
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
	public void Recycle_OfAFileOnAShare_ReturnsRefusedAndKeepsTheFile()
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

			RecycleResult result = ShellRecycleBin.Recycle(share);

			Assert.AreEqual(RecycleOutcome.Refused, result.Outcome);
			Assert.IsInstanceOfType<IOException>(result.Failure);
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
	public async Task RecycleAsync_OfACanceledToken_ReturnsCanceledAndKeepsTheItem()
	{
		string folder = NewTemporaryFolder();

		try
		{
			string file = Path.Combine(folder, "kept.txt");
			File.WriteAllText(file, "x");
			using var canceled = new CancellationTokenSource();
			await canceled.CancelAsync();

			RecycleResult result = await ShellRecycleBin.RecycleAsync(file, canceled.Token);

			Assert.AreEqual(RecycleOutcome.Canceled, result.Outcome);
			Assert.IsNull(result.RecycledPath);
			Assert.IsNull(result.Failure);
			Assert.IsTrue(File.Exists(file));
		}
		finally
		{
			Directory.Delete(folder, recursive: true);
		}
	}

	[TestMethod]
	public async Task RecycleAsync_OfACanceledTokenAndAMissingItem_ReturnsCanceledBeforeLookingAtTheItem()
	{
		string missing = Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N"));
		using var canceled = new CancellationTokenSource();
		await canceled.CancelAsync();

		RecycleResult result = await ShellRecycleBin.RecycleAsync(missing, canceled.Token);

		Assert.AreEqual(RecycleOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task RecycleAsync_OfAMissingItemAndATokenThatIsNotCanceled_StillThrowsFileNotFound()
	{
		string missing = Path.Combine(Path.GetTempPath(), "missing-" + Guid.NewGuid().ToString("N"));

		await Assert.ThrowsAsync<FileNotFoundException>(() => ShellRecycleBin.RecycleAsync(missing, Token));
	}

	[TestMethod]
	public void CanRecycle_OfAPathOnAFixedDrive_IsTrue() => Assert.IsTrue(ShellRecycleBin.CanRecycle(Path.GetTempPath()));

	[TestMethod]
	public void CanRecycle_OfANetworkShare_IsFalse() => Assert.IsFalse(ShellRecycleBin.CanRecycle(@"\\server\share\folder\file.txt"));

	[TestMethod]
	[DataRow(null)]
	[DataRow("")]
	[DataRow("   ")]
	public void CanRecycle_OfANullOrBlankPath_IsFalse(string? path) => Assert.IsFalse(ShellRecycleBin.CanRecycle(path));
}
