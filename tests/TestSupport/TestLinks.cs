using System.Diagnostics;

namespace Nickelony.Testing;

/// <summary>
/// Creates the symbolic links and junctions that the tests of a walk need, or tells the test that the session
/// may create none.
/// </summary>
/// <remarks>
/// A symbolic link needs a privilege on Windows, whereas a junction to a folder does not, so a folder link falls
/// back to a junction there.
/// </remarks>
internal static class TestLinks
{
	/// <summary>Creates a link to a folder.</summary>
	/// <param name="link">The path of the link, which must not exist.</param>
	/// <param name="target">The folder that the link names.</param>
	/// <returns>
	/// <see langword="true"/> when the link exists; <see langword="false"/> when the session may create
	/// neither a symbolic link nor a junction.
	/// </returns>
	public static bool TryCreateFolderLink(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			if (!OperatingSystem.IsWindows())
				return false;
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

		return process?.ExitCode == 0 && Directory.Exists(link);
	}

	/// <summary>Creates a symbolic link to a file.</summary>
	/// <param name="link">The path of the link, which must not exist.</param>
	/// <param name="target">The file that the link names.</param>
	/// <returns>
	/// <see langword="true"/> when the link exists; <see langword="false"/> when the session may not create
	/// a symbolic link.
	/// </returns>
	public static bool TryCreateFileLink(string link, string target)
	{
		try
		{
			File.CreateSymbolicLink(link, target);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			return false;
		}
	}
}
