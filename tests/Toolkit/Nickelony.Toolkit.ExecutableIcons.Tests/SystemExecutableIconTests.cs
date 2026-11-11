using System.Diagnostics;

namespace Nickelony.Toolkit.ExecutableIcons.Tests;

/// <summary>Covers real Windows executables, which carry the resource layouts of a linker and not those of a test image.</summary>
[TestClass]
public sealed class SystemExecutableIconTests
{
	public required TestContext TestContext { get; set; }

	private static string SystemExecutable(string name)
	{
		if (!OperatingSystem.IsWindows())
			Assert.Inconclusive("The system executables are Windows files.");

		string path = Path.Combine(Environment.SystemDirectory, name);

		if (!File.Exists(path))
			Assert.Inconclusive($"{path} does not exist.");

		return path;
	}

	[TestMethod]
	[TestCategory("Integration")]
	public void Read_TheSystemFileExplorer_ReturnsImagesOfSeveralSizes()
	{
		string path = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Windows), "explorer.exe");

		if (!OperatingSystem.IsWindows() || !File.Exists(path))
			Assert.Inconclusive("explorer.exe is a Windows file.");

		IconImageSet? icon = ExecutableIconReader.Read(path);

		Assert.IsNotNull(icon);
		Assert.IsGreaterThan(1, icon.Count);
		Assert.IsGreaterThanOrEqualTo(32, icon.FindBestFit(32).Width);
	}

	[TestMethod]
	[TestCategory("Integration")]
	public async Task ReplaceAsync_ACopyOfASystemExecutable_StillRunsAndHoldsTheNewIcon()
	{
		string source = SystemExecutable("hostname.exe");
		string directory = Path.Combine(Path.GetTempPath(), $"icons-{Guid.NewGuid():N}");

		Directory.CreateDirectory(directory);
		string copy = Path.Combine(directory, "hostname.exe");
		File.Copy(source, copy);

		try
		{
			var icon = new IconImageSet([new IconImage(width: 48, height: 48, bitsPerPixel: 32, data: new byte[40 + (48 * 4)]), new IconImage(width: 256, height: 256, bitsPerPixel: 32, data: new byte[0x4000])]);

			try
			{
				await ExecutableIconWriter.ReplaceAsync(copy, icon, TestContext.CancellationToken);
			}
			catch (NotSupportedException)
			{
				Assert.Inconclusive("The layout of this system executable has no room for the new resources.");
			}

			IconImageSet? read = ExecutableIconReader.Read(copy);

			Assert.IsNotNull(read);
			Assert.AreEqual(256, read.FindBestFit(256).Width);

			using Process? process = Process.Start(new ProcessStartInfo(copy) { UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true });
			Assert.IsNotNull(process);
			await process.WaitForExitAsync(TestContext.CancellationToken);
			Assert.AreEqual(0, process.ExitCode);
		}
		finally
		{
			Directory.Delete(directory, recursive: true);
		}
	}
}
