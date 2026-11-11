namespace Nickelony.Toolkit.TreeList.Files;

/// <summary>Reads and changes the local disk through <see cref="System.IO"/>.</summary>
public sealed class LocalWritableFileTreeFileSystem : IWritableFileTreeFileSystem
{
	private readonly LocalFileTreeFileSystem _reader = LocalFileTreeFileSystem.Instance;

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
		if (Directory.Exists(sourcePath))
		{
			if (overwrite && Directory.Exists(destinationPath))
				Directory.Delete(destinationPath, recursive: true);

			Directory.Move(sourcePath, destinationPath);
			return;
		}

		File.Move(sourcePath, destinationPath, overwrite);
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
}
