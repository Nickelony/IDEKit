using Nickelony.Toolkit.FileEnumeration;

namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>Enumerates the files below a folder of a root folder.</summary>
/// <param name="folderPath">The folder to enumerate, which is the root or a folder below it.</param>
/// <param name="rootFolderPath">The root folder that the filter and the relative paths are measured from.</param>
/// <param name="filter">Decides which files and folders stay out of the list.</param>
/// <param name="gitIgnore">
/// Excludes what the <c>.gitignore</c> files of the root name, or <see langword="null"/> to read none.
/// </param>
/// <param name="entryFilter">
/// Lists only the files it shows and enters only the folders it shows, or <see langword="null"/> to judge no entry.
/// </param>
/// <param name="cancellationToken">A token that stops the enumeration.</param>
/// <remarks>
/// This is the seam that substitutes the file system for the tracker of the file list, so a test controls the thread
/// and the pace of the walk. The enumeration is lazy and runs on the thread that consumes it.
/// </remarks>
internal delegate IEnumerable<string> FileEnumerator(
	string folderPath,
	string rootFolderPath,
	PathGlobFilter filter,
	GitIgnoreFilter? gitIgnore,
	FileTreeEntryFilter? entryFilter,
	CancellationToken cancellationToken
);
