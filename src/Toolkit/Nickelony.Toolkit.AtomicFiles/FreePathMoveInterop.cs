using System.Runtime.InteropServices;

namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Moves a file to a free path with the one call of a Unix-like system that never replaces a file there.</summary>
/// <remarks>
/// <see cref="File.Move(string, string, bool)"/> looks at the destination there and then renames, which replaces a file that
/// another program put there in between.
/// </remarks>
internal static class FreePathMoveInterop
{
	// "The current folder", which the paths are relative to when they are not full.
	private const int LinuxCurrentFolder = -100;

	private const uint LinuxNoReplace = 1;
	private const uint MacNoReplace = 4;

	/// <summary>
	/// Moves a file within its volume, unless the system, or the file system of the path, does not offer the call.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the file is at its destination; otherwise, <see langword="false"/> with nothing moved,
	/// such as for a destination that exists.
	/// </returns>
	internal static bool TryMove(string sourcePath, string destinationPath)
	{
		try
		{
			return OperatingSystem.IsLinux()
					? RenameOnLinux(LinuxCurrentFolder, sourcePath, LinuxCurrentFolder, destinationPath, LinuxNoReplace) == 0
				: OperatingSystem.IsMacOS() && RenameOnMac(sourcePath, destinationPath, MacNoReplace) == 0;
		}
		catch (EntryPointNotFoundException)
		{
			// The C library of the system is older than the call.
			return false;
		}
	}

	[DllImport("libc", EntryPoint = "renameat2")]
	private static extern int RenameOnLinux(
		int sourceFolder,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string sourcePath,
		int destinationFolder,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string destinationPath,
		uint flags
	);

	[DllImport("libc", EntryPoint = "renamex_np")]
	private static extern int RenameOnMac(
		[MarshalAs(UnmanagedType.LPUTF8Str)] string sourcePath,
		[MarshalAs(UnmanagedType.LPUTF8Str)] string destinationPath,
		uint flags
	);
}
