namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// What an operation left at a path that it created: each file with its length and write time, and each folder with its
/// entries, so the undo can tell whether somebody edited or added to it since.
/// </summary>
internal sealed class CreatedItemSnapshot
{
	private readonly string _rootPath;
	private readonly Dictionary<string, (long Length, DateTime WriteTime)> _files = new(StringComparer.Ordinal);
	private readonly Dictionary<string, HashSet<string>> _folders = new(StringComparer.Ordinal);

	private CreatedItemSnapshot(string rootPath) => _rootPath = rootPath;

	/// <summary>Takes the snapshots of the copies among the steps that ran.</summary>
	/// <returns>
	/// The snapshot of each copy by the path of the copy, or <see langword="null"/> when a copy cannot be read back.
	/// </returns>
	internal static Dictionary<string, CreatedItemSnapshot>? CaptureCopies(IWritableFileTreeFileSystem fileSystem, IReadOnlyList<FileOperationStep> steps)
	{
		Dictionary<string, CreatedItemSnapshot> copies = new(StringComparer.Ordinal);

		try
		{
			foreach (FileOperationStep step in steps)
			{
				if (step.Kind != FileOperationStepKind.Copy)
					continue;

				CreatedItemSnapshot snapshot = new(step.TargetPath);
				snapshot.Add(fileSystem, step.TargetPath);
				copies[step.TargetPath] = snapshot;
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return null;
		}

		return copies;
	}

	/// <summary>Takes the snapshot of a created file or folder, without what the entries of the folder hold.</summary>
	/// <returns>The snapshot, or <see langword="null"/> when the item is gone or cannot be read.</returns>
	internal static CreatedItemSnapshot? CaptureItem(IWritableFileTreeFileSystem fileSystem, string path)
	{
		CreatedItemSnapshot snapshot = new(path);

		try
		{
			if (fileSystem.DirectoryExists(path))
				snapshot._folders[path] = ReadEntries(fileSystem, path);
			else if (fileSystem.FileExists(path))
				snapshot.Add(fileSystem, path);
			else
				return null;
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return null;
		}

		return snapshot;
	}

	/// <summary>Finds the first file or folder of the snapshot that differs from what the operation left.</summary>
	/// <returns>The path of the difference, or <see langword="null"/> when the item is as it was left.</returns>
	internal string? FindChange(IWritableFileTreeFileSystem fileSystem)
	{
		try
		{
			foreach ((string path, (long length, DateTime writeTime)) in _files)
			{
				if (!fileSystem.FileExists(path) || fileSystem.GetFileLength(path) != length || fileSystem.GetLastWriteTimeUtc(path) != writeTime)
					return path;
			}

			foreach ((string path, HashSet<string> entries) in _folders)
			{
				if (!fileSystem.DirectoryExists(path))
					return path;

				if (!ReadEntries(fileSystem, path).SetEquals(entries))
					return path;
			}
		}
		catch (Exception exception) when (exception is not OutOfMemoryException)
		{
			return _rootPath;
		}

		return null;
	}

	private static HashSet<string> ReadEntries(IWritableFileTreeFileSystem fileSystem, string path) =>
		new(fileSystem.ReadDirectory(path).Select(entry => entry.FilePath), StringComparer.Ordinal);

	private void Add(IWritableFileTreeFileSystem fileSystem, string path)
	{
		if (!fileSystem.DirectoryExists(path))
		{
			_files[path] = (fileSystem.GetFileLength(path), fileSystem.GetLastWriteTimeUtc(path));
			return;
		}

		HashSet<string> entries = ReadEntries(fileSystem, path);

		foreach (string entry in entries)
			Add(fileSystem, entry);

		_folders[path] = entries;
	}
}
