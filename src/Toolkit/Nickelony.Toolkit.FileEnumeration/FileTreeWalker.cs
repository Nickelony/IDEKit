using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// Enumerates the files below a folder of a root folder, skipping the folders and files that a path glob
/// filter excludes.
/// </summary>
/// <remarks>
/// <para>
/// The walk includes hidden and system files, and skips every entry that links elsewhere, such as a symbolic link
/// or a junction, so it cannot leave the root or loop. <see cref="LocalFileTreeFileSystem"/> describes what it counts
/// as a link.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// A folder that cannot be read, or that vanishes while the walk runs, contributes no files and does not stop the walk.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each folder is read whole before its files are returned, and its subfolders are walked afterwards, so the files
/// of one folder come out together.
/// </description>
/// </item>
/// <item>
/// <description>
/// The comparison of the filter decides whether an entry lies below the root, so the walk agrees with the caller
/// that built the filter.
/// </description>
/// </item>
/// <item>
/// <description>
/// An entry that does not lie below the root is skipped, because the filter cannot place it and the root bounds
/// the list.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class FileTreeWalker
{
	/// <summary>Lists the files below a folder of the local disk.</summary>
	/// <param name="folderPath">The folder to list.</param>
	/// <param name="root">The root folder that the filter measures paths from.</param>
	/// <param name="filter">Decides which files and folders stay out of the list.</param>
	/// <param name="cancellationToken">A token that stops the enumeration.</param>
	/// <returns>
	/// The full paths of the files, folder by folder, enumerated lazily on the thread that consumes them.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="folderPath"/>, <paramref name="root"/> or <paramref name="filter"/> is <see langword="null"/>.
	/// </exception>
	public static IEnumerable<string> List(string folderPath, string root, PathGlobFilter filter, CancellationToken cancellationToken) =>
		List(folderPath, root, filter, fileSystem: LocalFileTreeFileSystem.Instance, gitIgnore: null, entryFilter: null, cancellationToken);

	/// <summary>
	/// Lists the files below a folder of a file system, leaving out what the globs, the <c>.gitignore</c> files
	/// and the entry filter exclude.
	/// </summary>
	/// <param name="folderPath">The folder to list.</param>
	/// <param name="root">The root folder that the filter measures paths from.</param>
	/// <param name="filter">Decides which files and folders stay out of the list.</param>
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
	/// <paramref name="folderPath"/>, <paramref name="root"/>,
	/// <paramref name="filter"/> or <paramref name="fileSystem"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A folder that a glob, the <c>.gitignore</c> files or the entry filter exclude is not entered, so a walk
	/// of a large ignored folder reads none of it.
	/// </remarks>
	public static IEnumerable<string> List(
		string folderPath,
		string root,
		PathGlobFilter filter,
		IFileTreeFileSystem fileSystem,
		GitIgnoreFilter? gitIgnore,
		FileTreeEntryFilter? entryFilter,
		CancellationToken cancellationToken
	)
	{
		ArgumentNullException.ThrowIfNull(folderPath);
		ArgumentNullException.ThrowIfNull(root);
		ArgumentNullException.ThrowIfNull(filter);
		ArgumentNullException.ThrowIfNull(fileSystem);

		return ListCore(folderPath, root, filter, fileSystem, gitIgnore, entryFilter, cancellationToken);
	}

	private static IEnumerable<string> ListCore(
		string folderPath,
		string root,
		PathGlobFilter filter,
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
						normalizedFolder: root,
						comparison: filter.PathComparison,
						out string relativePath
					)
				)
				{
					continue;
				}

				if (filter.Excludes(entry.Name, relativePath) || gitIgnore?.Excludes(entry.FilePath, entry.IsDirectory) == true)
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
