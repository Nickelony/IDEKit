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
	public static bool TryCreateFolderLink(string link, string target) =>
		TryCreateFolderSymbolicLink(link, target) || (OperatingSystem.IsWindows() && TryCreateJunction(link, target));

	/// <summary>Creates a symbolic link to a folder, with no fallback to a junction.</summary>
	/// <param name="link">The path of the link, which must not exist.</param>
	/// <param name="target">The folder that the link names.</param>
	/// <returns>
	/// <see langword="true"/> when the link exists; <see langword="false"/> when the session may not create
	/// a symbolic link.
	/// </returns>
	public static bool TryCreateFolderSymbolicLink(string link, string target)
	{
		try
		{
			Directory.CreateSymbolicLink(link, target);
			return true;
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or PlatformNotSupportedException)
		{
			return false;
		}
	}

	/// <summary>Creates a junction to a folder, which needs no privilege.</summary>
	/// <param name="link">The path of the junction, which must not exist.</param>
	/// <param name="target">The folder that the junction names, which must exist.</param>
	/// <returns><see langword="true"/> when the junction exists; <see langword="false"/> when it could not be created.</returns>
	public static bool TryCreateJunction(string link, string target)
	{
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

	/// <summary>Removes a link of either kind and leaves its target alone.</summary>
	/// <param name="link">The path of the link, which may be missing or dangling.</param>
	/// <remarks>
	/// A test removes its links before its temporary folder goes, so the cleanup never depends on how a recursive delete treats a link.
	/// An entry that is no link stays.
	/// </remarks>
	public static void Remove(string link)
	{
		FileAttributes attributes;

		try
		{
			attributes = File.GetAttributes(link);
		}
		catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
		{
			return;
		}

		if ((attributes & FileAttributes.ReparsePoint) == 0)
			return;

		// A folder link of Windows is removed as a folder, and everything else, a symbolic link of a Unix-like system included, is unlinked.
		if (OperatingSystem.IsWindows() && (attributes & FileAttributes.Directory) != 0)
			Directory.Delete(link);
		else
			File.Delete(link);
	}
}
