using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Reads the final path of an existing part of a path from the Windows file system.</summary>
/// <remarks>
/// The operating system does the resolving: the nearest existing part of the path is opened with no access beyond its attributes, and
/// the final path of the handle is read, so one open follows every kind of link, a junction and a mount point included, and a junction
/// whose reparse data this process cannot read too, which the managed link API reports as no link.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class FinalPathInterop
{
	private const int ErrorFileNotFound = 2;
	private const int ErrorPathNotFound = 3;
	private const uint BackupSemantics = 0x02000000;
	private const uint InvalidFileAttributes = 0xFFFFFFFF;
	private const uint OpenExisting = 3;
	private const uint ShareAll = 7;
	private const uint VolumeNameDos = 0;
	private const uint VolumeNameGuid = 1;

	/// <summary>Resolves a normalized path, and appends the parts of it that do not exist yet to the resolved part.</summary>
	/// <param name="normalizedPath">The normalized path.</param>
	/// <param name="finalPath">
	/// The final path, with no trailing separator unless it is a root, or an empty string when the method returns <see langword="false"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the nearest existing part was opened and read; <see langword="false"/> when a part
	/// cannot be opened, as a dangling link, a loop and a denied access do.
	/// </returns>
	internal static bool TryResolve(string normalizedPath, out string finalPath)
	{
		finalPath = string.Empty;

		// Segments that are not there yet, from the last one to the first one.
		var missingSegments = new List<string>();
		string current = normalizedPath;

		while (true)
		{
			using SafeFileHandle handle = CreateFile(
				ToExtendedLengthPath(current),
				desiredAccess: 0,
				ShareAll,
				securityAttributes: IntPtr.Zero,
				OpenExisting,
				BackupSemantics,
				template: IntPtr.Zero
			);

			if (!handle.IsInvalid)
			{
				if (!TryGetFinalPath(handle, out string resolved))
					return false;

				finalPath = Append(resolved, missingSegments);

				return true;
			}

			int error = Marshal.GetLastWin32Error();

			if (error is not (ErrorFileNotFound or ErrorPathNotFound))
				return false;

			// A name that is there but cannot be followed is a dangling link. A name that is not there is a part to be created later,
			// and nothing below a missing part can be a link.
			if (GetFileAttributes(ToExtendedLengthPath(current)) != InvalidFileAttributes)
				return false;

			string? parent = Path.GetDirectoryName(current);

			if (parent is null)
				return false;

			missingSegments.Add(Path.GetFileName(current));
			current = parent;
		}
	}

	private static bool TryGetFinalPath(SafeFileHandle handle, out string finalPath)
	{
		// A volume that has no drive letter, such as one mounted at a folder, has no DOS name, so the GUID name stands for it.
		return TryGetFinalPath(handle, VolumeNameDos, out finalPath) || TryGetFinalPath(handle, VolumeNameGuid, out finalPath);
	}

	private static bool TryGetFinalPath(SafeFileHandle handle, uint flags, out string finalPath)
	{
		char[] buffer = new char[512];
		int length = GetFinalPathNameByHandle(handle, buffer, buffer.Length, flags);

		if (length >= buffer.Length)
		{
			buffer = new char[length + 1];
			length = GetFinalPathNameByHandle(handle, buffer, buffer.Length, flags);
		}

		if (length <= 0 || length >= buffer.Length)
		{
			finalPath = string.Empty;

			return false;
		}

		finalPath = ToStandardPath(new string(buffer, 0, length));

		return true;
	}

	// The extended-length form lifts the limit of 260 characters of a call that takes no manifest. The path is normalized, so it holds
	// no dot segment and no slash that the form would read literally.
	private static string ToExtendedLengthPath(string path) =>
		path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;

	// The standard spelling of a drive or share path is the one the rest of the package uses. A path on a volume with no drive letter
	// keeps its prefix, because it has no standard spelling.
	private static string ToStandardPath(string path)
	{
		if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
			return @"\\" + path[8..];

		if (path.Length >= 6 && path.StartsWith(@"\\?\", StringComparison.Ordinal) && char.IsAsciiLetter(path[4]) && path[5] == ':')
			return path[4..];

		return path;
	}

	private static string Append(string resolved, List<string> missingSegments)
	{
		string path = resolved;

		for (int i = missingSegments.Count - 1; i >= 0; i--)
			path = Path.Join(path, missingSegments[i]);

		return Path.TrimEndingDirectorySeparator(path);
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFile(
		string fileName,
		uint desiredAccess,
		uint shareMode,
		IntPtr securityAttributes,
		uint creationDisposition,
		uint flagsAndAttributes,
		IntPtr template
	);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern int GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, int pathLength, uint flags);

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern uint GetFileAttributes(string fileName);
}
