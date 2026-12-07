using System.Text.RegularExpressions;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.ArchiveExtraction;

/// <summary>Resolves the path of an archive entry inside a root folder and refuses every path that would leave it.</summary>
/// <remarks>
/// An entry is written below the root folder whatever its name says, which is the defense against an archive whose
/// entries climb out of the folder (a zip slip). Containment is decided by <see cref="LocalPath"/>, so a sibling that
/// shares the name prefix of the folder is outside it.
/// </remarks>
public static partial class ConfinedPathResolver
{
	/// <summary>Combines a root folder with the archive-relative path of an entry and checks that the result stays inside the folder.</summary>
	/// <param name="rootFolderPath">The folder that everything must stay inside.</param>
	/// <param name="relativePath">The archive-relative path of an entry, with <c>/</c> as the separator, and <c>\</c> as well on Windows only.</param>
	/// <param name="pathComparison">How the folder and the path are compared, or <see langword="null"/> for the current platform.</param>
	/// <returns>The full path of the entry, which is the folder itself or below it.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="rootFolderPath"/> or <paramref name="relativePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="rootFolderPath"/> is blank.</exception>
	/// <exception cref="InvalidDataException">
	/// The path of the entry is refused, because it is
	/// <list type="bullet">
	/// <item><description>empty or blank;</description></item>
	/// <item>
	/// <description>
	/// rooted (<c>/abs</c>, and on Windows also <c>\abs</c>, <c>C:rel</c>, <c>C:\abs</c> or <c>\\server\share\x</c>);
	/// </description>
	/// </item>
	/// <item><description>a stream of a file on Windows (<c>file.txt:stream</c>);</description></item>
	/// <item>
	/// <description>
	/// a name that no path can hold: on Windows a segment that is a device name (<c>CON</c>, <c>PRN</c>, <c>AUX</c>,
	/// <c>NUL</c>, <c>COM0</c> to <c>COM9</c>, <c>LPT0</c> to <c>LPT9</c>, their superscript forms, <c>CONIN$</c> or
	/// <c>CONOUT$</c>, in any case, alone, with spaces after it or with an extension), or a character that a path cannot
	/// contain;
	/// </description>
	/// </item>
	/// <item><description>outside the root folder, because it climbs out of it.</description></item>
	/// </list>
	/// </exception>
	/// <remarks>
	/// No rooted path is accepted, also one that would land inside the folder, because a rooted path replaces the folder in a
	/// combination and <c>\abs</c> and <c>C:rel</c> mean something inside a folder that is the root of a drive. On Windows a colon
	/// is refused because it makes an alternate data stream of the file before it, which a listing of the folder does not show;
	/// on Linux and macOS a colon is an ordinary character of a name and is accepted. The containment check applies on every
	/// system.
	/// A backslash separates names on Windows only; on Linux and macOS it is an ordinary character of a name.
	/// </remarks>
	public static string Resolve(string rootFolderPath, string relativePath, LocalPathComparisonPolicy? pathComparison = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(rootFolderPath);
		ArgumentNullException.ThrowIfNull(relativePath);

		string target = LocalPath.Normalize(rootFolderPath);

		// The name of an entry is archive data and not an argument of the caller, so every refusal of it is an invalid archive.
		if (string.IsNullOrWhiteSpace(relativePath))
			throw new InvalidDataException($"The archive entry '{relativePath}' has an empty path.");

		if (Path.IsPathRooted(relativePath))
			throw new InvalidDataException($"The archive entry '{relativePath}' has a rooted path and would be extracted outside of '{target}'.");

		if (OperatingSystem.IsWindows() && relativePath.Contains(':', StringComparison.Ordinal))
			throw new InvalidDataException($"The archive entry '{relativePath}' has a colon in its path, which names an alternate data stream on Windows and is not a part of a file name.");

		if (OperatingSystem.IsWindows() && FindDeviceSegment(relativePath) is { } deviceSegment)
			throw new InvalidDataException($"The archive entry '{relativePath}' has the name '{deviceSegment}', which Windows reserves for a device.");

		string fullPath;

		try
		{
			fullPath = LocalPath.Normalize(Path.Combine(target, relativePath));
		}
		catch (Exception exception) when (exception is ArgumentException or NotSupportedException)
		{
			throw new InvalidDataException($"The archive entry '{relativePath}' has a name that no path can hold: {exception.Message}", exception);
		}

		if (!LocalPath.IsFolderOrDescendant(fullPath, target, pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform))
			throw new InvalidDataException($"The archive entry '{relativePath}' would be extracted outside of '{target}'.");

		return fullPath;
	}

	// Windows before 11 opens a device for such a segment in any folder and with any extension, and Windows 11 writes a file that Explorer
	// cannot open or delete; GetFullPath accepts both forms, so the segments are checked by name. The pattern is the rule of FileNamePolicy in
	// Nickelony.Toolkit.FileOperations, which this package does not reference; a test in Nickelony.Toolkit.WorkspaceState.Tests pins the three
	// copies of it to the same answers.
	private static string? FindDeviceSegment(string relativePath)
	{
		foreach (string segment in relativePath.Split(['/', '\\'], StringSplitOptions.RemoveEmptyEntries))
		{
			if (ReservedDeviceName().IsMatch(segment))
				return segment;
		}

		return null;
	}

	[GeneratedRegex(
		@"^(CON|PRN|AUX|NUL|COM[0-9\u00B9\u00B2\u00B3]|LPT[0-9\u00B9\u00B2\u00B3]|CONIN\$|CONOUT\$)\s*(\..*)?$",
		RegexOptions.IgnoreCase | RegexOptions.CultureInvariant
	)]
	private static partial Regex ReservedDeviceName();
}
