namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// What a file or a folder held when it was copied, so that a delete of the copy, or of the original after a move, takes
/// only what the other one has as well.
/// </summary>
/// <remarks>
/// The state of a file is read before the file is copied. Read afterwards, the text that another program wrote into the
/// copy meanwhile would count as copied. A file with another length or write time counts as well while it has the content
/// of its counterpart, such as one whose edit was taken back.
/// </remarks>
/// <param name="sourcePath">The item that was copied.</param>
internal sealed class CopiedContent(string sourcePath)
{
	// The paths start at the copied item, which has the empty one itself.
	private readonly Dictionary<string, FileState> _files = new(StringComparer.Ordinal);
	private readonly HashSet<string> _folders = new(StringComparer.Ordinal);

	/// <summary>The item that was copied.</summary>
	internal string SourcePath { get; } = sourcePath;

	/// <summary>Reads what an item holds, right before it is copied.</summary>
	internal static CopiedContent Capture(IWritableFileTreeFileSystem fileSystem, string sourcePath)
	{
		CopiedContent content = new(sourcePath);
		content.AddAll(fileSystem, sourcePath, relativePath: string.Empty);

		return content;
	}

	/// <summary>Adds one file or folder, right before it is copied.</summary>
	/// <param name="fileSystem">The file system that holds the item.</param>
	/// <param name="path">The item.</param>
	/// <param name="relativePath">The path of the item from the copied one.</param>
	/// <param name="isFolder">Whether the item is a folder.</param>
	internal void Add(IWritableFileTreeFileSystem fileSystem, string path, string relativePath, bool isFolder)
	{
		if (isFolder)
			_ = _folders.Add(relativePath);
		else
			_files[relativePath] = FileState.Read(fileSystem, path);
	}

	/// <summary>Finds the first file or folder of an item that would be lost with it.</summary>
	/// <param name="fileSystem">The file system that holds both items.</param>
	/// <param name="path">The copy or the original.</param>
	/// <param name="counterpart">The other one of the two.</param>
	/// <returns>The path of the file or folder, or <see langword="null"/> when the counterpart has all of them.</returns>
	internal string? FindForeign(IWritableFileTreeFileSystem fileSystem, string path, string counterpart) =>
		FindForeign(fileSystem, path, counterpart, relativePath: string.Empty);

	/// <summary>Deletes an item except what would be lost with it, and looks at each file directly before its delete.</summary>
	/// <param name="fileSystem">The file system that holds both items.</param>
	/// <param name="path">The copy or the original.</param>
	/// <param name="counterpart">The other one of the two.</param>
	/// <returns>
	/// The path of the first file or folder that stays, with the folders above it, or <see langword="null"/> when the item is
	/// gone.
	/// </returns>
	internal string? Delete(IWritableFileTreeFileSystem fileSystem, string path, string counterpart) =>
		Delete(fileSystem, path, counterpart, relativePath: string.Empty);

	private void AddAll(IWritableFileTreeFileSystem fileSystem, string path, string relativePath)
	{
		bool isFolder = fileSystem.DirectoryExists(path);
		Add(fileSystem, path, relativePath, isFolder);

		if (!isFolder)
			return;

		foreach (FileTreeEntry entry in fileSystem.ReadDirectory(path))
			AddAll(fileSystem, entry.FilePath, Path.Join(relativePath, entry.Name));
	}

	private string? FindForeign(IWritableFileTreeFileSystem fileSystem, string path, string counterpart, string relativePath)
	{
		if (!fileSystem.DirectoryExists(path))
			return IsForeignFile(fileSystem, path, counterpart, relativePath) ? path : null;

		if (!_folders.Contains(relativePath) && !fileSystem.DirectoryExists(counterpart))
			return path;

		IReadOnlyList<FileTreeEntry> entries = fileSystem.ReadDirectory(path);

		// An entry that no listing shows, such as a link, was not copied either.
		if (fileSystem.ReadEntryPaths(path).Except(entries.Select(entry => entry.FilePath), StringComparer.Ordinal).FirstOrDefault() is { } unlisted)
			return unlisted;

		foreach (FileTreeEntry entry in entries)
		{
			if (FindForeign(fileSystem, entry.FilePath, Path.Join(counterpart, entry.Name), Path.Join(relativePath, entry.Name)) is { } foreign)
				return foreign;
		}

		return null;
	}

	private string? Delete(IWritableFileTreeFileSystem fileSystem, string path, string counterpart, string relativePath)
	{
		if (!fileSystem.DirectoryExists(path))
		{
			if (IsForeignFile(fileSystem, path, counterpart, relativePath))
				return path;

			if (fileSystem.FileExists(path))
				fileSystem.Delete(path, onlyIfEmpty: false);

			return null;
		}

		string? left = null;

		foreach (FileTreeEntry entry in fileSystem.ReadDirectory(path))
			left = Delete(fileSystem, entry.FilePath, Path.Join(counterpart, entry.Name), Path.Join(relativePath, entry.Name)) ?? left;

		left ??= fileSystem.ReadEntryPaths(path).FirstOrDefault();

		if (left is null)
			fileSystem.Delete(path, onlyIfEmpty: true);

		return left;
	}

	private bool IsForeignFile(IWritableFileTreeFileSystem fileSystem, string path, string counterpart, string relativePath)
	{
		if (!fileSystem.FileExists(path))
			return false;

		FileState state = FileState.Read(fileSystem, path);

		if (_files.TryGetValue(relativePath, out FileState copied) && copied == state)
			return false;

		// The comparison takes a while, so the file has to be the same one after it.
		return !fileSystem.FileExists(counterpart)
			|| fileSystem.GetFileLength(counterpart) != state.Length
			|| !fileSystem.HasSameContent(path, counterpart)
			|| FileState.Read(fileSystem, path) != state;
	}

	private readonly record struct FileState(long Length, DateTime WriteTime)
	{
		internal static FileState Read(IWritableFileTreeFileSystem fileSystem, string path) =>
			new(fileSystem.GetFileLength(path), fileSystem.GetLastWriteTimeUtc(path));
	}
}
