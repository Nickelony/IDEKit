using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Reads the reparse tag of an entry of the Windows file system without opening the entry.</summary>
/// <remarks>
/// The tag comes from the directory listing of the folder that holds the entry, as <c>FindFirstFileExW</c> returns it, so it needs
/// neither a handle to the entry nor the right to read its reparse data. A junction whose reparse data a deny entry hides from this
/// process has a tag all the same, which the managed link API cannot say: it answers no link target for it.
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class ReparseTagInterop
{
	private const uint FileAttributeReparsePoint = 0x400;
	private const int ErrorFileNotFound = 2;
	private const int ErrorPathNotFound = 3;
	private const int FindExInfoBasic = 1;
	private const int FindExSearchNameMatch = 0;

	// The layout of WIN32_FIND_DATAW, of which the probe reads two fields: dwFileAttributes at offset 0 and dwReserved0, which holds the
	// reparse tag of a reparse point, at offset 36 (the attributes, three file times of eight bytes and the two words of the size).
	private const int FindDataSize = 592;
	private const int AttributesOffset = 0;
	private const int ReparseTagOffset = 36;

	private static readonly IntPtr s_invalidHandle = new(-1);

	/// <summary>Determines whether the entry at a path carries the tag of a link.</summary>
	/// <param name="path">The path of the entry, which may be relative.</param>
	/// <returns>
	/// <see langword="true"/> when the entry is a reparse point with a name-surrogate tag, or when the listing cannot say what it is;
	/// <see langword="false"/> when it is no reparse point, carries another tag, or is not there.
	/// </returns>
	internal static bool IsLink(string path)
	{
		string fullPath;

		try
		{
			fullPath = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or IOException)
		{
			return true;
		}

		byte[] findData = new byte[FindDataSize];
		IntPtr handle = FindFirstFileEx(ToExtendedLengthPath(fullPath), FindExInfoBasic, findData, FindExSearchNameMatch, IntPtr.Zero, 0);

		if (handle == s_invalidHandle)
		{
			int error = Marshal.GetLastWin32Error();

			// A name that is not there is no link, and any other failure leaves the entry unproven, so it counts as a link.
			return error is not (ErrorFileNotFound or ErrorPathNotFound);
		}

		FindClose(handle);

		// The tag is valid only for a reparse point, and an entry that is none now is an ordinary file or folder.
		uint attributes = BitConverter.ToUInt32(findData, AttributesOffset);

		return (attributes & FileAttributeReparsePoint) != 0
			&& FileSystemLinkProbe.IsNameSurrogateTag(BitConverter.ToUInt32(findData, ReparseTagOffset));
	}

	// The extended-length form lifts the limit of 260 characters of a call that takes no manifest. The path is full, so it holds no dot
	// segment and no slash that the form would read literally.
	private static string ToExtendedLengthPath(string path)
	{
		if (path.StartsWith(@"\\?\", StringComparison.Ordinal))
			return path;

		return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
	}

	[DllImport("kernel32.dll", EntryPoint = "FindFirstFileExW", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern IntPtr FindFirstFileEx(
		string fileName,
		int infoLevel,
		[Out] byte[] findData,
		int searchOp,
		IntPtr searchFilter,
		uint additionalFlags
	);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool FindClose(IntPtr findHandle);
}
