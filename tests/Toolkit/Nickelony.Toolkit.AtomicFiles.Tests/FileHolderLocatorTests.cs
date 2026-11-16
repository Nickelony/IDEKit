using System.Diagnostics;

namespace Nickelony.Toolkit.AtomicFiles.Tests;

/// <summary>
/// Verifies that the locator names the processes that hold a file or a folder on Windows and answers nothing elsewhere.
/// </summary>
[TestClass]
public sealed class FileHolderLocatorTests
{
	public required TestContext TestContext { get; set; }

	[TestMethod]
	public void Find_OfABlankPath_Throws() => Assert.ThrowsExactly<ArgumentException>(() => FileHolderLocator.Find(" "));

	[TestMethod]
	public void Find_OfAPathThatDoesNotExist_ReturnsNoHolder()
	{
		using var temp = new TemporaryDirectory();
		Assert.IsEmpty(FileHolderLocator.Find(temp.GetFilePath("missing.txt")));
	}

	[TestMethod]
	public void Find_OnAPlatformWithoutTheLocator_ReturnsNoHolder()
	{
		if (OperatingSystem.IsWindows())
			Assert.Inconclusive("The locator answers on Windows.");

		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("held.txt");
		File.WriteAllText(path, "x");
		using var held = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		Assert.IsEmpty(FileHolderLocator.Find(path));
	}

	[TestMethod]
	public void Find_OfAFileThisProcessHolds_NamesThisProcess()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The locator answers on Windows.");

		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("held.txt");
		File.WriteAllText(path, "x");
		using var held = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		IReadOnlyList<FileHolder> holders = FileHolderLocator.Find(path);

		Assert.IsTrue(holders.Any(holder => holder.ProcessId == Environment.ProcessId), string.Join(", ", holders));
		Assert.IsTrue(holders.All(holder => holder.Name.Length > 0));
	}

	[TestMethod]
	public void Find_OfAFolderWithAHeldFileInside_NamesTheHolderOfTheFile()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The locator answers on Windows.");

		using var temp = new TemporaryDirectory();
		Directory.CreateDirectory(Path.Combine(temp.Path, "project", "engine"));
		string path = Path.Combine(path1: temp.Path, path2: "project", path3: "engine", path4: "engine.dll");
		File.WriteAllText(path, "x");
		using var held = new FileStream(path, mode: FileMode.Open, access: FileAccess.Read, share: FileShare.None);

		IReadOnlyList<FileHolder> holders = FileHolderLocator.Find(Path.Combine(temp.Path, "project"));

		Assert.IsTrue(holders.Any(holder => holder.ProcessId == Environment.ProcessId), string.Join(", ", holders));
	}

	[TestMethod]
	public async Task Find_OfAFileAChildProcessHolds_NamesAProcessOtherThanThisOne()
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The locator answers on Windows.");

		using var temp = new TemporaryDirectory();
		string path = temp.GetFilePath("held.txt");

		// The child redirects its output to the file, so cmd.exe and the ping it starts hold the file open for the length of the run.
		using Process child = Process.Start(
			new ProcessStartInfo("cmd.exe", $"/c ping -n 30 127.0.0.1 > \"{path}\"") { CreateNoWindow = true, UseShellExecute = false }
		)!;

		try
		{
			IReadOnlyList<FileHolder> holders = [];

			await TestPolling.UntilAsync(
				() =>
				{
					holders = FileHolderLocator.Find(path);
					return holders.Any(holder => holder.ProcessId != Environment.ProcessId);
				},

				TimeSpan.FromSeconds(10)
			);

			Assert.IsTrue(holders.Any(holder => holder.ProcessId != Environment.ProcessId), string.Join(", ", holders));
		}
		finally
		{
			child.Kill(entireProcessTree: true);
			child.WaitForExit();
		}
	}

	[TestMethod]
	public void MaxFilesAsked_IsTwoHundred() => Assert.AreEqual(200, FileHolderLocator.MaxFilesAsked);
}
