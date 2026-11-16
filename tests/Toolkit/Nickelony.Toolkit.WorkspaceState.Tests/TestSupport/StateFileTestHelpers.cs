using System.Diagnostics;

namespace Nickelony.Toolkit.WorkspaceState.Tests;

/// <summary>Makes the state files that a test of the read bound needs.</summary>
internal static class StateFileTestHelpers
{
	/// <summary>The length of an oversized file: one byte past the bound.</summary>
	internal const long OversizedByteCount = StateFileReader.MaxStateFileBytes + 1;

	/// <summary>
	/// Creates a file past the bound, and its folder when missing, by extending an empty file without writing
	/// that many bytes.
	/// </summary>
	internal static void CreateOversized(string filePath)
	{
		Directory.CreateDirectory(Path.GetDirectoryName(filePath)!);

		using var stream = new FileStream(path: filePath, mode: FileMode.Create, access: FileAccess.Write, share: FileShare.None);
		stream.SetLength(OversizedByteCount);
	}

	/// <summary>
	/// Creates a link to a folder, or reports the test inconclusive where the process may create
	/// neither a symbolic link nor, on Windows, a junction.
	/// </summary>
	/// <remarks>
	/// A symbolic link needs a privilege on Windows, whereas a junction does not.
	/// </remarks>
	internal static void CreateFolderLinkOrSkip(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
			return;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			if (!OperatingSystem.IsWindows())
				Assert.Inconclusive($"The session may not create a symbolic link: {exception.Message}");
		}

		using var process = Process.Start(
			new ProcessStartInfo("cmd.exe", $"/c mklink /J \"{link}\" \"{target}\"")
			{
				CreateNoWindow = true,
				UseShellExecute = false,
				RedirectStandardOutput = true,
			}
		);

		process?.WaitForExit();

		if (process?.ExitCode != 0 || !Directory.Exists(link))
			Assert.Inconclusive("The session may create neither a symbolic link nor a junction.");
	}

	/// <summary>
	/// Creates a symbolic link to a file, or reports the test inconclusive where the process may not create one.
	/// </summary>
	internal static void CreateFileLinkOrSkip(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			Assert.Inconclusive($"The session may not create a symbolic link: {exception.Message}");
		}
	}
}
