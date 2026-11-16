using System.ComponentModel;
using System.Diagnostics;
using System.IO;

namespace Nickelony.Testing;

/// <summary>
/// Creates one unique directory under the system temporary path and deletes it recursively on <see cref="Dispose"/>,
/// so every file-based test shares one fixture policy instead of hand-rolling it.
/// </summary>
/// <param name="prefix">The directory name prefix, which keeps related fixtures grouped.</param>
/// <remarks>
/// This is the single temporary-directory fixture shared by the package families; each test project that needs
/// one links this file instead of declaring its own copy.
/// </remarks>
internal sealed class TemporaryDirectory(string prefix = "test-") : IDisposable
{
	public string Path { get; } = CreateDirectory(prefix);

	/// <summary>
	/// Creates a directory in which two names that differ only in case are two entries, or ends the test
	/// as inconclusive when the file system cannot hold them apart.
	/// </summary>
	/// <param name="prefix">The directory name prefix, which keeps related fixtures grouped.</param>
	/// <remarks>
	/// On Windows, <c>fsutil</c> marks the empty directory case-sensitive and the folders created below it inherit
	/// the mark.
	/// </remarks>
	public static TemporaryDirectory CreateCaseSensitive(string prefix = "test-")
	{
		var directory = new TemporaryDirectory(prefix);

		try
		{
			if (OperatingSystem.IsWindows())
				MarkCaseSensitive(directory.Path);

			if (!HoldsCaseVariantsApart(directory.Path))
				Assert.Inconclusive("This file system does not hold apart two names that differ only in case.");
		}
		catch
		{
			directory.Dispose();
			throw;
		}

		return directory;
	}

	/// <summary>Returns the absolute path of <paramref name="fileName"/> inside the directory.</summary>
	/// <param name="fileName">The file name, without a directory part.</param>
	public string GetFilePath(string fileName) => System.IO.Path.Combine(Path, fileName);

	/// <summary>Deletes the directory and everything inside it.</summary>
	public void Dispose() => DeleteBestEffort(Path);

	/// <summary>
	/// Deletes <paramref name="directoryPath"/> recursively when it exists, swallowing the file-system exceptions
	/// a best-effort teardown should not surface.
	/// </summary>
	/// <remarks>
	/// A lingering file handle, a locked directory, or an antivirus scan can briefly block the recursive delete;
	/// cleanup must not fail a test that already ran. The operating system reaps the leftover.
	/// </remarks>
	public static void DeleteBestEffort(string directoryPath)
	{
		try
		{
			if (Directory.Exists(directoryPath))
				Directory.Delete(directoryPath, recursive: true);
		}
		catch (IOException)
		{
			// Best-effort cleanup only; the operating system reaps the temporary directory.
		}
		catch (UnauthorizedAccessException)
		{
			// Best-effort cleanup only; the operating system reaps the temporary directory.
		}
	}

	private static void MarkCaseSensitive(string emptyDirectory)
	{
		var startInfo = new ProcessStartInfo("fsutil.exe") { CreateNoWindow = true, UseShellExecute = false };

		foreach (string argument in new[] { "file", "setCaseSensitiveInfo", emptyDirectory, "enable" })
			startInfo.ArgumentList.Add(argument);

		try
		{
			using var process = Process.Start(startInfo);

			if (process is not null && !process.WaitForExit(15000))
				process.Kill(entireProcessTree: true);
		}
		catch (Win32Exception)
		{
			// Without fsutil the directory stays case-insensitive, which the probe of the caller reports.
		}
	}

	private static bool HoldsCaseVariantsApart(string directoryPath)
	{
		string lower = System.IO.Path.Combine(directoryPath, "probe.txt");
		string upper = System.IO.Path.Combine(directoryPath, "PROBE.TXT");

		try
		{
			File.WriteAllText(lower, string.Empty);
			File.WriteAllText(upper, string.Empty);

			return Directory.GetFiles(directoryPath).Length == 2;
		}
		finally
		{
			File.Delete(lower);
			File.Delete(upper);
		}
	}

	private static string CreateDirectory(string prefix)
	{
		string path = System.IO.Path.Combine(System.IO.Path.GetTempPath(), prefix + Guid.NewGuid().ToString("N"));

		Directory.CreateDirectory(path);
		return path;
	}
}
