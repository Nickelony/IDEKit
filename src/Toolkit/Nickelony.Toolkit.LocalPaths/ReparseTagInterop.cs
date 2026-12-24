using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace Nickelony.Toolkit.LocalPaths;

/// <summary>Reads the reparse tag of an entry of the Windows file system without opening the entry.</summary>
/// <remarks>
/// <para>
/// The tag comes from the directory listing of the folder that holds the entry, as <c>FindFirstFileExW</c> returns it, so it needs
/// neither a handle to the entry nor the right to read its reparse data. A junction whose reparse data a deny entry hides from this
/// process has a tag all the same, which the managed link API cannot say: it answers no link target for it.
/// </para>
/// <para>
/// The lookup names the entry by its last segment as spelled, in the extended-length form, which Win32 reads literally. A full-path
/// call would drop the trailing dots and spaces of that segment and look up another name, and the listing answers for the name it
/// found, so the name of the entry that answered is compared with the one that was asked for.
/// </para>
/// </remarks>
[SupportedOSPlatform("windows")]
internal static class ReparseTagInterop
{
	private const uint FileAttributeReparsePoint = 0x400;
	private const int FindExInfoBasic = 1;
	private const int FindExSearchNameMatch = 0;

	// The layout of WIN32_FIND_DATAW, of which the probe reads three fields: dwFileAttributes at offset 0, dwReserved0, which holds the
	// reparse tag of a reparse point, at offset 36 (the attributes, three file times of eight bytes and the two words of the size), and
	// cFileName at offset 44, after the second reserved word, as a text of up to 260 characters that ends at the first NUL.
	private const int FindDataSize = 592;
	private const int AttributesOffset = 0;
	private const int ReparseTagOffset = 36;
	private const int FileNameOffset = 44;
	private const int FileNameByteCount = 520;

	// No entry has a name with one of these: they are the wildcards of the listing, the mark of a stream and a character that no name may hold.
	private const string NotInAName = "*?<>\"|:";

	private static readonly IntPtr s_invalidHandle = new(-1);

	/// <summary>Determines whether the entry at a path carries the tag of a link.</summary>
	/// <param name="path">The path of the entry, which may be relative, and which the caller read the attributes of just before.</param>
	/// <returns>
	/// <see langword="true"/> when the entry is a reparse point with a name-surrogate tag, or when the listing cannot say what it is,
	/// as it cannot for a device path, a root or a dot segment, a name that no entry has, a name that the listing answers with another
	/// one, and a name that is not there, which the caller found an entry under, so Win32 spelled it another way than the lookup does;
	/// <see langword="false"/> when it is no reparse point or carries another tag.
	/// </returns>
	/// <remarks>The path is trusted as spelled: its last segment is looked up literally, and the caller owns the spelling it passes.</remarks>
	internal static bool IsLink(string path)
	{
		if (IsDeviceForm(path))
			return true;

		string lookupPath;
		string name;

		try
		{
			string trimmed = Path.TrimEndingDirectorySeparator(path);

			name = Path.GetFileName(trimmed);

			// A root and a dot segment name no entry by their own spelling, and a full path would resolve them to another name.
			if (name.Length == 0 || name is "." or "..")
				return true;

			string directory = Path.GetDirectoryName(trimmed) ?? string.Empty;

			// Only the folder is made a full path. The last segment stays as spelled, because the full path would drop its trailing dots
			// and spaces.
			lookupPath = Path.Join(Path.GetFullPath(directory.Length == 0 ? "." : directory), name);
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException or PathTooLongException or IOException)
		{
			return true;
		}

		return Query(lookupPath, name, StringComparison.OrdinalIgnoreCase);
	}

	/// <summary>Determines whether an entry that an enumeration listed a moment ago carries the tag of a link.</summary>
	/// <param name="directory">The folder that holds the entry, as the enumeration spells it.</param>
	/// <param name="name">The name of the entry, as the listing spells it.</param>
	/// <returns>
	/// <see langword="true"/> when the entry is a reparse point with a name-surrogate tag, or when the listing cannot say what it is,
	/// which includes an entry that is not there any more, because the entry was listed a moment ago and so it was removed or renamed;
	/// <see langword="false"/> when it is no reparse point or carries another tag.
	/// </returns>
	internal static bool IsListedLink(string directory, string name)
		=> Query(Path.Join(directory, name), name, StringComparison.Ordinal);

	private static bool Query(string lookupPath, string name, StringComparison comparison)
	{
		if (name.Length == 0 || name.AsSpan().IndexOfAny(NotInAName) >= 0 || IsDeviceForm(lookupPath))
			return true;

		byte[] findData = new byte[FindDataSize];
		IntPtr handle = FindFirstFileEx(ToExtendedLengthPath(lookupPath), FindExInfoBasic, findData, FindExSearchNameMatch, IntPtr.Zero, 0);

		if (handle == s_invalidHandle)
		{
			int error = Marshal.GetLastWin32Error();

			// Every caller found the entry a moment ago, so a name that is not there was spelled another way than Win32 reads it, as a
			// trailing dot or space is, or was removed or renamed. Either way nothing proves the entry safe, so it counts as a link, as
			// does any other failure.
			return true;
		}

		FindClose(handle);

		// The listing answers with the first entry that matches, so a short name, a name of another case in a folder that tells case
		// apart, or a name that the lookup read as a pattern gives the data of another entry, which proves nothing about this one.
		if (!HasFileName(findData, name, comparison))
			return true;

		// The tag is valid only for a reparse point, and an entry that is none now is an ordinary file or folder.
		uint attributes = BitConverter.ToUInt32(findData, AttributesOffset);

		return (attributes & FileAttributeReparsePoint) != 0
			&& FileSystemLinkProbe.IsNameSurrogateTag(BitConverter.ToUInt32(findData, ReparseTagOffset));
	}

	// The name is compared as the UTF-16 it is, so a lone surrogate, which a name may hold, is not replaced by U+FFFD on the way.
	private static bool HasFileName(byte[] findData, string name, StringComparison comparison)
	{
		ReadOnlySpan<char> listed = MemoryMarshal.Cast<byte, char>(findData.AsSpan(FileNameOffset, FileNameByteCount));
		int end = listed.IndexOf((char)0);

		return (end < 0 ? listed : listed[..end]).Equals(name, comparison);
	}

	// A device path (\\.\nul, \\?\GLOBALROOT\Device\...) names a device and no entry of a folder, and the call would open it. The extended
	// forms of a drive, a share and a volume are the spellings of a file and stay.
	private static bool IsDeviceForm(string path)
	{
		if (path.StartsWith(@"\??\", StringComparison.Ordinal))
			return true;

		if (path.Length < 4 || !IsSeparator(path[0]) || !IsSeparator(path[1]) || path[2] is not ('.' or '?') || !IsSeparator(path[3]))
			return false;

		if (path[2] == '.')
			return true;

		ReadOnlySpan<char> rest = path.AsSpan(4);

		bool isDrive = rest.Length >= 2 && char.IsAsciiLetter(rest[0]) && rest[1] == ':';

		return !(isDrive || rest.StartsWith(@"UNC\", StringComparison.OrdinalIgnoreCase) || rest.StartsWith("Volume{", StringComparison.OrdinalIgnoreCase));
	}

	private static bool IsSeparator(char c) => c is '\\' or '/';

	// The extended-length form lifts the limit of 260 characters of a call that takes no manifest, and Win32 reads it literally, so the
	// last segment keeps its trailing dots and spaces. The folder of the path is full, so it holds no dot segment.
	internal static string ToExtendedLengthPath(string path)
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
