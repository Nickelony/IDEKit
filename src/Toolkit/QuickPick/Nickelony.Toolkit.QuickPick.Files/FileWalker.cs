using System.IO.Enumeration;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.QuickPick.Files;

/// <summary>Enumerates the files below a folder of a root folder, skipping the folders and files that the filter excludes.</summary>
/// <remarks>
/// The walk includes hidden and system files, and skips every entry that carries the reparse-point attribute,
/// such as a symbolic link or a junction, so it cannot leave the root or loop. On Windows the attribute can also mark a cloud-sync placeholder
/// or a deduplicated file, which the skip also excludes. A folder that cannot be read, or that vanishes while the walk runs, contributes no files
/// and does not stop the walk. Each folder is read whole before its files are returned, and its subfolders are walked afterwards, so the files
/// of one folder come out together. The comparison of the filter decides whether an entry lies below the root, so the walk agrees with the list
/// that asked for it. An entry that does not lie below the root is skipped, because the filter cannot place it and the root bounds the list.
/// </remarks>
internal static class FileWalker
{
	private static readonly EnumerationOptions s_options = new()
	{
		IgnoreInaccessible = true,
		ReturnSpecialDirectories = false,
		AttributesToSkip = FileAttributes.ReparsePoint,
	};

	/// <summary>Lists the files below a folder.</summary>
	/// <param name="directory">The folder to list.</param>
	/// <param name="root">The root folder that the filter measures paths from.</param>
	/// <param name="filter">Decides which files and folders stay out of the list.</param>
	/// <param name="cancellationToken">A token that stops the enumeration.</param>
	/// <returns>The full paths of the files, folder by folder.</returns>
	internal static IEnumerable<string> List(string directory, string root, FileFilter filter, CancellationToken cancellationToken)
	{
		Stack<string> folders = new();

		folders.Push(directory);

		while (folders.Count > 0)
		{
			cancellationToken.ThrowIfCancellationRequested();

			foreach ((string path, string name, bool isDirectory) in ReadEntries(folders.Pop()))
			{
				if (
					!LocalPath.TryGetRelativePathWithSlashes(
						normalizedPath: path,
						normalizedDirectory: root,
						comparison: filter.PathComparison,
						out string relativePath
					)
				)
				{
					continue;
				}

				if (filter.Excludes(name, relativePath))
					continue;

				if (isDirectory)
					folders.Push(path);
				else
					yield return path;
			}
		}
	}

	private static List<(string Path, string Name, bool IsDirectory)> ReadEntries(string folder)
	{
		try
		{
			return
			[
				.. new FileSystemEnumerable<(string Path, string Name, bool IsDirectory)>(
					folder,
					static (ref FileSystemEntry entry) => (entry.ToFullPath(), entry.FileName.ToString(), entry.IsDirectory),
					s_options
				),
			];
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// A folder that vanished or that the process may not read has no files to list; the next walk or the watcher sees it again.
			return [];
		}
	}
}
