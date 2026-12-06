using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// Enumerates the files below a folder of a root folder, skipping the folders and files that a path glob
/// filter excludes.
/// </summary>
/// <remarks>
/// <para>
/// The walk includes hidden and system files and skips every entry that links elsewhere, such as a symbolic
/// link or a junction, so it cannot leave the root or loop. <see cref="LocalFileTreeFileSystem"/> says what counts
/// as a link.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A folder that cannot be read, or that vanishes during the walk, contributes no files and does not stop the walk.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each folder is read whole and its files are returned before its subfolders are walked, so one folder's files come
/// out together.
/// </description>
/// </item>
/// <item>
/// <description>
/// The filter's comparison decides whether an entry lies below the root, so the walk agrees with its caller.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry outside the root is skipped, because the filter cannot place it and the root bounds the list.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class FileTreeWalker
{
	/// <summary>Enumerates the files below a folder of the local disk.</summary>
	/// <param name="folderPath">The folder to list.</param>
	/// <param name="rootFolderPath">The root folder that the filter measures paths from.</param>
	/// <param name="pathFilter">Decides which files and folders stay out of the list.</param>
	/// <param name="cancellationToken">A token that stops the enumeration.</param>
	/// <returns>
	/// The full paths of the files, folder by folder, enumerated lazily on the thread that consumes them.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPath"/>, <paramref name="rootFolderPath"/> or <paramref name="pathFilter"/> is
	/// <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// This form applies no <c>.gitignore</c> and no entry filter; the longer form takes both.
	/// </remarks>
	public static IEnumerable<string> EnumerateFiles(string folderPath, string rootFolderPath, PathGlobFilter pathFilter, CancellationToken cancellationToken) =>
		EnumerateFiles(folderPath, rootFolderPath, pathFilter, fileSystem: LocalFileTreeFileSystem.Instance, gitIgnore: null, entryFilter: null, cancellationToken);

	/// <summary>
	/// Enumerates the files below a folder of a file system, leaving out what the globs, the <c>.gitignore</c> files
	/// and the entry filter exclude.
	/// </summary>
	/// <param name="folderPath">The folder to list.</param>
	/// <param name="rootFolderPath">The root folder that the filter measures paths from.</param>
	/// <param name="pathFilter">Decides which files and folders stay out of the list.</param>
	/// <param name="fileSystem">Reads the folders.</param>
	/// <param name="gitIgnore">
	/// Excludes the entries that the <c>.gitignore</c> files of the root name, or <see langword="null"/> to read none.
	/// </param>
	/// <param name="entryFilter">
	/// Lists only the files that it shows at full strength and enters only the folders that it shows,
	/// or <see langword="null"/> to judge no entry.
	/// </param>
	/// <param name="cancellationToken">A token that stops the enumeration.</param>
	/// <returns>
	/// The full paths of the files, folder by folder, enumerated lazily on the thread that consumes them.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPath"/>, <paramref name="rootFolderPath"/>,
	/// <paramref name="pathFilter"/> or <paramref name="fileSystem"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A folder that a glob, the <c>.gitignore</c> files or the entry filter exclude is not entered, so a walk
	/// of a large ignored folder reads none of it.
	/// </remarks>
	public static IEnumerable<string> EnumerateFiles(
		string folderPath,
		string rootFolderPath,
		PathGlobFilter pathFilter,
		IFileTreeFileSystem fileSystem,
		GitIgnoreFilter? gitIgnore,
		FileTreeEntryFilter? entryFilter,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(folderPath);
		ArgumentNullException.ThrowIfNull(rootFolderPath);
		ArgumentNullException.ThrowIfNull(pathFilter);
		ArgumentNullException.ThrowIfNull(fileSystem);

		return EnumerateFilesCore(folderPath, rootFolderPath, pathFilter, fileSystem, gitIgnore, entryFilter, cancellationToken);
	}

	private static IEnumerable<string> EnumerateFilesCore(
		string folderPath,
		string rootFolderPath,
		PathGlobFilter pathFilter,
		IFileTreeFileSystem fileSystem,
		GitIgnoreFilter? gitIgnore,
		FileTreeEntryFilter? entryFilter,
		CancellationToken cancellationToken
	)
	{
		Stack<string> folders = new();

		folders.Push(folderPath);

		while (folders.Count > 0)
		{
			cancellationToken.ThrowIfCancellationRequested();

			foreach (FileTreeEntry entry in ReadEntries(fileSystem, folders.Pop()))
			{
				if (
					!LocalPath.TryGetRelativePathWithSlashes(
						normalizedPath: entry.FilePath,
						normalizedFolder: rootFolderPath,
						pathComparison: pathFilter.PathComparison,
						out string relativePath
					)
				)
				{
					continue;
				}

				if (pathFilter.Matches(relativePath) || gitIgnore?.Excludes(entry.FilePath, entry.IsDirectory) == true)
					continue;

				if (entryFilter?.GetVisibility(entry, relativePath) is FileTreeEntryVisibility.Dimmed or FileTreeEntryVisibility.Hidden)
					continue;

				if (entry.IsDirectory)
					folders.Push(entry.FilePath);
				else
					yield return entry.FilePath;
			}
		}
	}

	private static IReadOnlyList<FileTreeEntry> ReadEntries(IFileTreeFileSystem fileSystem, string folder)
	{
		try
		{
			return fileSystem.ReadDirectory(folder);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A folder that vanished or that the process may not read has no files to list; the next walk or the watcher sees it again.
			return [];
		}
	}
}
