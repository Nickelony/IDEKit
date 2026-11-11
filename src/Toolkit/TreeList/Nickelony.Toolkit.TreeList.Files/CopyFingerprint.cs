namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>
/// What a copy brought into existence: each file with its length and write time and each folder with the entries it holds, so the undo of the copy
/// can tell that the user edited or added to it since.
/// </summary>
internal sealed class CopyFingerprint
{
	private readonly string _rootPath;
	private readonly Dictionary<string, (long Length, DateTime WriteTime)> _files = new(StringComparer.Ordinal);
	private readonly Dictionary<string, HashSet<string>> _folders = new(StringComparer.Ordinal);

	private CopyFingerprint(string rootPath) => _rootPath = rootPath;

	/// <summary>Records the fingerprints of the copies among the steps that ran.</summary>
	/// <returns>The fingerprint of each copy by the path of the copy, or <see langword="null"/> when a copy cannot be read back.</returns>
	internal static Dictionary<string, CopyFingerprint>? CaptureCopies(IWritableFileTreeFileSystem fileSystem, IReadOnlyList<FileOperationStep> steps)
	{
		Dictionary<string, CopyFingerprint> copies = new(StringComparer.Ordinal);

		try
		{
			foreach (FileOperationStep step in steps)
			{
				if (step.Kind != FileOperationKind.Copy)
					continue;

				CopyFingerprint fingerprint = new(step.Path);
				fingerprint.Add(fileSystem, step.Path);
				copies[step.Path] = fingerprint;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return null;
		}

		return copies;
	}

	/// <summary>Finds the first file or folder of the copy that differs from what the copy created.</summary>
	/// <returns>The path of the difference, or <see langword="null"/> when the copy is as it was made.</returns>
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

				HashSet<string> current = new(fileSystem.ReadFolder(path).Select(entry => entry.Path), StringComparer.Ordinal);

				if (!current.SetEquals(entries))
					return path;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			return _rootPath;
		}

		return null;
	}

	private void Add(IWritableFileTreeFileSystem fileSystem, string path)
	{
		if (!fileSystem.DirectoryExists(path))
		{
			_files[path] = (fileSystem.GetFileLength(path), fileSystem.GetLastWriteTimeUtc(path));
			return;
		}

		HashSet<string> entries = new(StringComparer.Ordinal);

		foreach (FileTreeEntry entry in fileSystem.ReadFolder(path))
		{
			_ = entries.Add(entry.Path);
			Add(fileSystem, entry.Path);
		}

		_folders[path] = entries;
	}
}
