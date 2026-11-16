namespace Nickelony.Toolkit.FileOperations;

/// <summary>Reads and changes the local disk through <see cref="System.IO"/>.</summary>
/// <remarks>
/// <para>
/// A move of a folder to another volume copies it and then deletes the original. The volumes are told apart by the root
/// of their paths, such as the drive letter, so a mount point inside one tree on Unix counts as the same volume.
/// </para>
/// <para>
/// A delete clears the read-only attribute of a file that refuses
/// it and tries again, as a file manager does, and never follows a link to do so.
/// </para>
/// </remarks>
public sealed class LocalWritableFileTreeFileSystem : IWritableFileTreeFileSystem
{
	private readonly LocalFileTreeFileSystem _reader = LocalFileTreeFileSystem.Instance;
	private readonly Func<string, string, bool> _areOnDifferentVolumes;

	/// <summary>Creates a file system on the local disk.</summary>
	public LocalWritableFileTreeFileSystem()
		: this(AreOnDifferentVolumes) { }

	internal LocalWritableFileTreeFileSystem(Func<string, string, bool> areOnDifferentVolumes) => _areOnDifferentVolumes = areOnDifferentVolumes;

	/// <summary>The one instance, which holds no state.</summary>
	public static LocalWritableFileTreeFileSystem Instance { get; } = new();

	/// <inheritdoc/>
	public IReadOnlyList<FileTreeEntry> ReadFolder(string folderPath) => _reader.ReadFolder(folderPath);

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path) => _reader.GetAttributes(path);

	/// <inheritdoc/>
	public bool DirectoryExists(string path) => Directory.Exists(path);

	/// <inheritdoc/>
	public string GetPathOnDisk(string folderPath, string name) => _reader.GetPathOnDisk(folderPath, name);

	/// <inheritdoc/>
	public string? ReadText(string filePath) => _reader.ReadText(filePath);

	/// <inheritdoc/>
	public bool FileExists(string path) => File.Exists(path);

	/// <inheritdoc/>
	public long GetFileLength(string path) => new FileInfo(path).Length;

	/// <inheritdoc/>
	public DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(path);

	/// <inheritdoc/>
	public void CreateDirectory(string path) => _ = Directory.CreateDirectory(path);

	/// <inheritdoc/>
	public void CreateFile(string path)
	{
		using FileStream stream = new(path, mode: FileMode.CreateNew, access: FileAccess.Write, share: FileShare.None);
	}

	/// <inheritdoc/>
	public void Move(string sourcePath, string destinationPath, bool overwrite)
	{
		if (!Directory.Exists(sourcePath))
		{
			File.Move(sourcePath, destinationPath, overwrite);
			return;
		}

		if (overwrite && Directory.Exists(destinationPath))
			ReplaceFolder(destinationPath, () => MoveFolder(sourcePath, destinationPath));
		else
			MoveFolder(sourcePath, destinationPath);
	}

	/// <inheritdoc/>
	public void Copy(string sourcePath, string destinationPath, bool overwrite)
	{
		if (!Directory.Exists(sourcePath))
		{
			File.Copy(sourcePath, destinationPath, overwrite);
			return;
		}

		if (!overwrite || !Directory.Exists(destinationPath))
			CopyFolder(sourcePath, destinationPath);
		else
			ReplaceFolder(destinationPath, () => CopyFolder(sourcePath, destinationPath));
	}

	/// <inheritdoc/>
	public void Delete(string path, bool onlyIfEmpty)
	{
		if (Directory.Exists(path))
		{
			if (onlyIfEmpty && Directory.EnumerateFileSystemEntries(path).Any())
				throw new IOException($"The folder \"{path}\" is not empty.");

			if (onlyIfEmpty)
				Directory.Delete(path, recursive: false);
			else
				LocalDeletion.DeleteFolder(path);

			return;
		}

		if (onlyIfEmpty && new FileInfo(path).Length > 0)
			throw new IOException($"The file \"{path}\" is not empty.");

		LocalDeletion.DeleteFile(path);
	}

	// Whether two paths start at different roots, such as two drives; a folder cannot be renamed from one to the other.
	internal static bool AreOnDifferentVolumes(string firstPath, string secondPath)
	{
		StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		return !string.Equals(Path.GetPathRoot(Path.GetFullPath(firstPath)), Path.GetPathRoot(Path.GetFullPath(secondPath)), comparison);
	}

	// A folder that is replaced is set aside under a temporary name first and deleted only after the new one is in place, so a failure loses nothing.
	// The placement removes what it started when it fails, because the destination is free while the old folder is aside.
	private static void ReplaceFolder(string destinationPath, Action place)
	{
		string aside = Path.Combine(
			Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(destinationPath)) ?? destinationPath,
			$".{Guid.NewGuid():N}.replaced"
		);

		Directory.Move(destinationPath, aside);

		try
		{
			place();
		}
		catch (Exception failure)
		{
			Restore(aside, destinationPath, failure);
			throw;
		}

		try
		{
			LocalDeletion.DeleteFolder(aside);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The new folder is in place, so a leftover that is locked is only garbage under a hidden name, and reporting a failure would be wrong.
		}
	}

	private static void Restore(string aside, string destinationPath, Exception failure)
	{
		bool restored = false;

		try
		{
			if (!Directory.Exists(destinationPath))
			{
				Directory.Move(aside, destinationPath);
				restored = true;
			}
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Reported below, together with where the content stayed.
		}

		if (!restored)
			throw new IOException($"The folder \"{destinationPath}\" could not be put back; its content is in \"{aside}\".", failure);
	}

	private void MoveFolder(string sourcePath, string destinationPath)
	{
		if (!_areOnDifferentVolumes(sourcePath, destinationPath))
		{
			Directory.Move(sourcePath, destinationPath);
			return;
		}

		CopyFolder(sourcePath, destinationPath);

		try
		{
			LocalDeletion.DeleteFolder(sourcePath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The original can be partly deleted by now, so the copy stays: it is the only whole one.
			throw new IOException(
				$"The folder \"{sourcePath}\" was copied to \"{destinationPath}\", but the original could not be removed: {exception.Message}",
				exception
			);
		}
	}

	// Copies a folder that does not exist yet, and removes what this call started when it fails, so no partial copy stays.
	private void CopyFolder(string sourcePath, string destinationPath)
	{
		if (Directory.Exists(destinationPath) || File.Exists(destinationPath))
			throw new IOException($"\"{destinationPath}\" already exists.");

		try
		{
			CopyFolderContent(sourcePath, destinationPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			RemovePartialCopy(destinationPath);
			throw;
		}
	}

	// A link is skipped as the listing skips it, so the copy holds what the file tree shows.
	private void CopyFolderContent(string sourcePath, string destinationPath)
	{
		_ = Directory.CreateDirectory(destinationPath);

		foreach (FileTreeEntry entry in _reader.ReadFolder(sourcePath))
		{
			string target = Path.Combine(destinationPath, entry.Name);

			if (entry.IsDirectory)
				CopyFolderContent(entry.FilePath, target);
			else
				File.Copy(entry.FilePath, target, overwrite: false);
		}
	}

	private static void RemovePartialCopy(string folderPath)
	{
		try
		{
			if (Directory.Exists(folderPath))
				LocalDeletion.DeleteFolder(folderPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The failure of the copy is the one to report.
		}
	}
}
