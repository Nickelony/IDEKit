using System.IO.Enumeration;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>Reads the local disk for a walk and a file list.</summary>
/// <remarks>
/// A folder lists its hidden and system entries and leaves out every entry that carries the reparse-point attribute, such as a symbolic link
/// or a junction. On Windows the attribute can also mark a cloud-sync placeholder or a deduplicated file, which the skip also excludes.
/// </remarks>
public sealed class LocalFileTreeFileSystem : IFileTreeFileSystem
{
	private static readonly EnumerationOptions s_options = new()
	{
		IgnoreInaccessible = true,
		ReturnSpecialDirectories = false,
		AttributesToSkip = FileAttributes.ReparsePoint,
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
				static (ref FileSystemEntry entry) => new FileTreeEntry(entry.ToFullPath(), entry.FileName.ToString(), entry.IsDirectory),
				s_options
			),
		];
	}

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path) => File.GetAttributes(path);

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
