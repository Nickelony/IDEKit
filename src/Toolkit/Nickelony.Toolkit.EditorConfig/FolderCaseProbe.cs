using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using Microsoft.Win32.SafeHandles;

namespace Nickelony.Toolkit.EditorConfig;

/// <summary>Tells whether the file system of a folder ignores the case of the names it holds.</summary>
/// <remarks>
/// <para>
/// On Windows the folder says so itself, because a folder can switch to case-sensitive names whatever the volume does, and a
/// read of that flag cannot be fooled by the names in it. Where the flag cannot be read, and on other systems, the answer
/// comes from the <c>.editorconfig</c> file of the folder: a second entry whose name differs from it in case only means that the folder
/// keeps the spellings apart, and a file that is found under the upper case spelling of its name means that it does not.
/// </para>
/// </remarks>
internal static class FolderCaseProbe
{
	private const uint ReadAttributes = 0x80;
	private const uint BackupSemantics = 0x02000000;
	private const int FileCaseSensitiveInfo = 23;
	private const uint CaseSensitiveDirectory = 0x1;

	/// <summary>Tells whether a folder that holds an <c>.editorconfig</c> file ignores the case of names.</summary>
	/// <param name="folderPath">The folder, which holds the file.</param>
	/// <param name="fileName">The name of the file, with its own case.</param>
	internal static bool IgnoresCase(string folderPath, string fileName) =>
		IgnoresCase(folderPath, fileName, static folder => OperatingSystem.IsWindows() ? ReadFlag(folder) : null);

	// The flag is a parameter so a test can answer it where the system would not, and see that it decides before the names of the folder do.
	internal static bool IgnoresCase(string folderPath, string fileName, Func<string, bool?> readFlag)
	{
		if (readFlag(folderPath) is { } isCaseSensitive)
			return !isCaseSensitive;

		return ProbeSpellings(folderPath, fileName);
	}

	// A system that cannot be asked, such as one before the flag existed, leaves the answer to the names in the folder.
	internal static bool ProbeSpellings(string folderPath, string fileName)
	{
		// A name that starts with a dot is hidden on Unix, and a file can be hidden on Windows, and the entries are counted whatever their attributes.
		var options = new EnumerationOptions { MatchCasing = MatchCasing.CaseInsensitive, AttributesToSkip = 0 };

		if (Directory.EnumerateFileSystemEntries(folderPath, fileName, options).Skip(1).Any())
			return false;

		return File.Exists(Path.Combine(folderPath, fileName.ToUpperInvariant()));
	}

	[SupportedOSPlatform("windows")]
	internal static bool? ReadFlag(string folderPath)
	{
		try
		{
			using SafeFileHandle handle = CreateFileW(
				name: ToExtendedPath(folderPath),
				access: ReadAttributes,
				share: FileShare.ReadWrite | FileShare.Delete,
				security: 0,
				mode: FileMode.Open,
				flags: BackupSemantics,
				template: 0
			);

			if (handle.IsInvalid || !GetFileInformationByHandleEx(handle, FileCaseSensitiveInfo, out uint flags, sizeof(uint)))
				return null;

			return (flags & CaseSensitiveDirectory) != 0;
		}
		catch (Exception exception) when (exception is DllNotFoundException or EntryPointNotFoundException)
		{
			return null;
		}
	}

	// A path that names a device or has the prefix already is left as it is. The prefix lets the call take a path of 260 characters or more, which a process without the long path setting is refused otherwise.
	internal static string ToExtendedPath(string folderPath)
	{
		string path = Path.GetFullPath(folderPath);

		if (path.StartsWith(@"\\?\", StringComparison.Ordinal) || path.StartsWith(@"\\.\", StringComparison.Ordinal))
			return path;

		return path.StartsWith(@"\\", StringComparison.Ordinal) ? @"\\?\UNC\" + path[2..] : @"\\?\" + path;
	}

	[DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
	private static extern SafeFileHandle CreateFileW(string name, uint access, FileShare share, nint security, FileMode mode, uint flags, nint template);

	[DllImport("kernel32.dll", SetLastError = true)]
	[return: MarshalAs(UnmanagedType.Bool)]
	private static extern bool GetFileInformationByHandleEx(SafeFileHandle file, int kind, out uint information, uint length);
}
