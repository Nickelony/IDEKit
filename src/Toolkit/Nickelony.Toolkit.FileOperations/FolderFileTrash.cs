namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Keeps the deleted items in a trash folder, one subfolder for each delete, and puts them back from there.
/// </summary>
/// <remarks>
/// <para>
/// The trash folder should lie outside the folder a file tree shows, so the tree does not list the trash.
/// The folder grows until the host empties it, because a delete that cannot be undone any more is the host's to finish.
/// </para>
/// <para>
/// The items move through the file system the trash is given, so a move across volumes copies and then deletes,
/// as <see cref="IWritableFileTreeFileSystem.Move"/> does. The token is the path of the item in the trash.
/// </para>
/// </remarks>
public sealed class FolderFileTrash : IFileTrash
{
	private readonly IWritableFileTreeFileSystem _fileSystem;
	private readonly string _trashFolderPath;

	/// <summary>Creates a trash in a folder.</summary>
	/// <param name="fileSystem">The file system that moves the items.</param>
	/// <param name="trashFolderPath">The folder that receives the items; it is created when it does not exist.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="fileSystem"/> or <paramref name="trashFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="trashFolderPath"/> is empty.</exception>
	public FolderFileTrash(IWritableFileTreeFileSystem fileSystem, string trashFolderPath)
	{
		ArgumentNullException.ThrowIfNull(fileSystem);
		ArgumentException.ThrowIfNullOrEmpty(trashFolderPath);

		_fileSystem = fileSystem;
		_trashFolderPath = LocalPath.Normalize(trashFolderPath);
	}

	/// <inheritdoc/>
	public string MoveToTrash(string path)
	{
		ArgumentNullException.ThrowIfNull(path);

		string name = Path.GetFileName(Path.TrimEndingDirectorySeparator(path));
		string holder = LocalPath.Normalize(Path.Combine(_trashFolderPath, Guid.NewGuid().ToString("N")));
		string trashed = LocalPath.Normalize(Path.Combine(holder, name));

		if (!_fileSystem.DirectoryExists(_trashFolderPath))
			_fileSystem.CreateDirectory(_trashFolderPath);

		_fileSystem.CreateDirectory(holder);

		try
		{
			_fileSystem.Move(path, trashed, overwrite: false);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or NotSupportedException)
		{
			RemoveHolder(holder);
			throw;
		}

		return trashed;
	}

	/// <inheritdoc/>
	public bool CanRestore(string token)
	{
		ArgumentNullException.ThrowIfNull(token);
		return _fileSystem.FileExists(token) || _fileSystem.DirectoryExists(token);
	}

	/// <inheritdoc/>
	public void Restore(string token, string path)
	{
		ArgumentNullException.ThrowIfNull(token);
		ArgumentNullException.ThrowIfNull(path);

		_fileSystem.Move(token, path, overwrite: false);

		if (Path.GetDirectoryName(token) is { } holder)
			RemoveHolder(holder);
	}

	// The folder of one delete holds nothing once its item left, so it goes; a folder that is not empty or locked stays as garbage under its own name.
	private void RemoveHolder(string holder)
	{
		try
		{
			_fileSystem.Delete(holder, onlyIfEmpty: true);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The item reached its place or never left it, so an empty folder that stays is only clutter.
		}
	}
}
