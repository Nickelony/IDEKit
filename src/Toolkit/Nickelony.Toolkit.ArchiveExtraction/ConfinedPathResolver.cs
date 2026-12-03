using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.ArchiveExtraction;

/// <summary>Resolves the path of an archive entry inside a target folder and refuses every path that would leave it.</summary>
/// <remarks>
/// An entry is written below the target folder whatever its name says, which is the defense against an archive whose
/// entries climb out of the folder (a zip slip). Containment is decided by <see cref="LocalPath"/>, so a sibling that
/// shares the name prefix of the folder is outside it.
/// </remarks>
public static class ConfinedPathResolver
{
	/// <summary>Combines a target folder with the archive-relative path of an entry and checks that the result stays inside the folder.</summary>
	/// <param name="rootFolderPath">The folder that everything must stay inside.</param>
	/// <param name="relativePath">The archive-relative path of an entry, with <c>/</c> as the separator, and <c>\</c> as well on Windows only.</param>
	/// <param name="pathComparison">How the folder and the path are compared, or <see langword="null"/> for the current platform.</param>
	/// <returns>The full path of the entry, which is the folder itself or below it.</returns>
	/// <exception cref="ArgumentException"><paramref name="rootFolderPath"/> or <paramref name="relativePath"/> is <see langword="null"/>, or blank.</exception>
	/// <exception cref="InvalidDataException">
	/// The path is rooted (<c>/abs</c>, and on Windows also <c>\abs</c>, <c>C:rel</c>, <c>C:\abs</c> or <c>\\server\share\x</c>),
	/// names a stream of a file on Windows (<c>file.txt:stream</c>), or climbs out of the target folder.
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
		ArgumentException.ThrowIfNullOrWhiteSpace(relativePath);

		string target = LocalPath.Normalize(rootFolderPath);

		if (Path.IsPathRooted(relativePath))
			throw new InvalidDataException($"The archive entry '{relativePath}' has a rooted path and would be extracted outside of '{target}'.");

		if (OperatingSystem.IsWindows() && relativePath.Contains(':', StringComparison.Ordinal))
			throw new InvalidDataException($"The archive entry '{relativePath}' has a colon in its path, which names an alternate data stream on Windows and is not a part of a file name.");

		string fullPath = LocalPath.Normalize(Path.Combine(target, relativePath));

		if (!LocalPath.IsFolderOrDescendant(fullPath, target, pathComparison ?? LocalPathComparisonPolicy.ForCurrentPlatform))
			throw new InvalidDataException($"The archive entry '{relativePath}' would be extracted outside of '{target}'.");

		return fullPath;
	}
}
