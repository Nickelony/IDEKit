using System.IO.Enumeration;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>Reads the local disk for a walk and a file list.</summary>
/// <remarks>
/// A folder lists its hidden and system entries and leaves out every link: an entry with a link target,
/// such as a symbolic link or a junction. On Windows the reparse-point attribute also marks a cloud-sync
/// placeholder and a deduplicated file, which have no link target and are listed like any other entry, in a process
/// whatever its placeholder compatibility mode. <see cref="GetAttributes"/> reports the attribute only for a link.
/// Listing and reading attributes download nothing from a cloud provider.
/// </remarks>
public sealed class LocalFileTreeFileSystem : IFileTreeFileSystem
{
	private static readonly EnumerationOptions s_options = new()
	{
		IgnoreInaccessible = true,
		ReturnSpecialDirectories = false,
		// No attribute is skipped: the include predicate of ReadFolder leaves out the links, and a placeholder stays in.
		AttributesToSkip = 0,
	};

	private LocalFileTreeFileSystem() { }

	/// <summary>The one instance, which holds no state.</summary>
	public static LocalFileTreeFileSystem Instance { get; } = new();

	/// <inheritdoc/>
	public IReadOnlyList<FileTreeEntry> ReadFolder(string folderPath)
	{
		ArgumentNullException.ThrowIfNull(folderPath);

		return
		[
			.. new FileSystemEnumerable<FileTreeEntry>(
				folderPath,

				static (ref FileSystemEntry entry) =>
					new FileTreeEntry(entry.ToFullPath(), entry.FileName.ToString(), entry.IsDirectory)
					{
						Attributes = entry.Attributes & ~FileAttributes.ReparsePoint,
					},

				s_options
			)
			{
				ShouldIncludePredicate = static (ref FileSystemEntry entry) => !FileSystemLinkProbe.IsLink(ref entry),
			},
		];
	}

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path)
	{
		FileAttributes attributes = File.GetAttributes(path);

		// The attribute of an entry that is no link, such as a placeholder, is not reported, so a caller that tests it finds the links only.
		return FileSystemLinkProbe.IsLink(path, attributes) ? attributes : attributes & ~FileAttributes.ReparsePoint;
	}

	/// <inheritdoc/>
	public bool DirectoryExists(string path) => Directory.Exists(path);

	/// <inheritdoc/>
	public string GetPathOnDisk(string folderPath, string name) => LocalPathResolver.Uncached.ResolveEntry(folderPath, name);

	/// <inheritdoc/>
	public string? ReadText(string filePath)
	{
		ArgumentNullException.ThrowIfNull(filePath);

		if (!File.Exists(filePath))
			return null;

		try
		{
			return File.ReadAllText(filePath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}
	}
}
