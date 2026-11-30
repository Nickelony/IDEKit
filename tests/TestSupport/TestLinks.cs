using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.Versioning;
using System.Security.Principal;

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

	/// <summary>Denies the current user every right on a link itself, so that the reparse data of a junction cannot be read.</summary>
	/// <param name="link">The path of the link, which must exist.</param>
	/// <returns><see langword="true"/> when the deny entry is in place; <see langword="false"/> when the session cannot set it.</returns>
	/// <remarks>
	/// A caller restores the access with <see cref="RestoreAccess"/> before it removes the link, because the deny entry denies the delete too.
	/// </remarks>
	public static bool TryDenyAccess(string link) => OperatingSystem.IsWindows() && RunIcacls(link, "/deny", "(F)");

	/// <summary>Removes the deny entry that <see cref="TryDenyAccess"/> set, and does nothing when there is none.</summary>
	/// <param name="link">The path of the link.</param>
	public static void RestoreAccess(string link)
	{
		if (OperatingSystem.IsWindows())
			RunIcacls(link, "/remove:d", null);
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

	[SupportedOSPlatform("windows")]
	private static bool RunIcacls(string link, string verb, string? rights)
	{
		string? sid = WindowsIdentity.GetCurrent().User?.Value;

		if (sid is null)
			return false;

		var startInfo = new ProcessStartInfo("icacls.exe")
		{
			CreateNoWindow = true,
			UseShellExecute = false,
			RedirectStandardOutput = true,
		};

		startInfo.ArgumentList.Add(link);
		startInfo.ArgumentList.Add(verb);
		startInfo.ArgumentList.Add(rights is null ? $"*{sid}" : $"*{sid}:{rights}");
		startInfo.ArgumentList.Add("/L");

		try
		{
			using var process = Process.Start(startInfo);

			if (process is null)
				return false;

			_ = process.StandardOutput.ReadToEnd();
			process.WaitForExit();

			return process.ExitCode == 0;
		}
		catch (Win32Exception)
		{
			return false;
		}
	}
}
