namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Reads and changes the local disk through <see cref="System.IO"/>.</summary>
/// <remarks>
/// A move of a folder to another volume copies it and then deletes the original. The volumes are told apart by the root
/// of their paths, such as the drive letter, so a mount point inside one tree on Unix counts as the same volume.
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
			MoveFolderOverFolder(sourcePath, destinationPath);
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

		_ = Directory.CreateDirectory(destinationPath);

		foreach (string file in Directory.GetFiles(sourcePath))
			File.Copy(file, Path.Combine(destinationPath, Path.GetFileName(file)), overwrite);

		foreach (string folder in Directory.GetDirectories(sourcePath))
			Copy(folder, Path.Combine(destinationPath, Path.GetFileName(folder)), overwrite);
	}

	/// <inheritdoc/>
	public void Delete(string path, bool onlyIfEmpty)
	{
		if (Directory.Exists(path))
		{
			if (onlyIfEmpty && Directory.EnumerateFileSystemEntries(path).Any())
				throw new IOException($"The folder \"{path}\" is not empty.");

			Directory.Delete(path, recursive: !onlyIfEmpty);
			return;
		}

		if (onlyIfEmpty && new FileInfo(path).Length > 0)
			throw new IOException($"The file \"{path}\" is not empty.");

		File.Delete(path);
	}

	// Whether two paths start at different roots, such as two drives; a folder cannot be renamed from one to the other.
	internal static bool AreOnDifferentVolumes(string firstPath, string secondPath)
	{
		StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		return !string.Equals(Path.GetPathRoot(Path.GetFullPath(firstPath)), Path.GetPathRoot(Path.GetFullPath(secondPath)), comparison);
	}

	// A folder that is replaced is set aside under a temporary name first and deleted only after the move succeeded, so a failed move loses nothing.
	private void MoveFolderOverFolder(string sourcePath, string destinationPath)
	{
		string aside = Path.Combine(
			Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(destinationPath)) ?? destinationPath,
			$".{Guid.NewGuid():N}.replaced"
		);

		Directory.Move(destinationPath, aside);

		try
		{
			MoveFolder(sourcePath, destinationPath);
		}
		catch (Exception failure)
		{
			Restore(aside, destinationPath, failure);
			throw;
		}

		try
		{
			Directory.Delete(aside, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The move succeeded, so a leftover that is locked is only garbage under a hidden name, and reporting a failure would be wrong.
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

		if (Directory.Exists(destinationPath) || File.Exists(destinationPath))
			throw new IOException($"\"{destinationPath}\" already exists.");

		try
		{
			Copy(sourcePath, destinationPath, overwrite: false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// Only the copy that this call started is removed, because the destination did not exist before it.
			RemovePartialCopy(destinationPath);
			throw;
		}

		Directory.Delete(sourcePath, recursive: true);
	}

	private static void RemovePartialCopy(string folderPath)
	{
		try
		{
			if (Directory.Exists(folderPath))
				Directory.Delete(folderPath, recursive: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The failure of the move is the one to report.
		}
	}
}
