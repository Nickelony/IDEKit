namespace Nickelony.Toolkit.FileOperations;

/// <summary>Reads and changes the local disk through <see cref="System.IO"/>.</summary>
/// <remarks>
/// <para>
/// A move of a folder to another volume copies it and then deletes the original, and is refused when the folder
/// holds a link. The volumes are told apart by the root of their paths, such as the drive letter, so a mount point
/// inside one tree on Unix counts as the same volume.
/// </para>
/// <para>
/// A delete clears the read-only attribute of a file that refuses it, removes a link of the folder
/// as the item it is, and tries again, as a file manager does. It never follows a link to do so.
/// </para>
/// </remarks>
public sealed class LocalWritableFileTreeFileSystem : IWritableFileTreeFileSystem
{
	// No attribute is skipped, so the entries are those the file tree lists, hidden and system ones included, and an
	// entry that cannot be read is an error instead of a gap.
	private static readonly EnumerationOptions s_strictOptions = new()
	{
		IgnoreInaccessible = false,
		ReturnSpecialDirectories = false,
		AttributesToSkip = 0,
	};

	private readonly LocalFileTreeFileSystem _reader = LocalFileTreeFileSystem.Instance;
	private readonly Func<string, string, bool> _areOnDifferentVolumes;
	private readonly FileOperationMessages _messages;

	/// <summary>Creates a file system on the local disk.</summary>
	/// <param name="messages">
	/// The texts of the failures it reports, or <see langword="null"/> for <see cref="FileOperationMessages.Default"/>.
	/// </param>
	public LocalWritableFileTreeFileSystem(FileOperationMessages? messages = null)
		: this(AreOnDifferentVolumes, messages) { }

	internal LocalWritableFileTreeFileSystem(Func<string, string, bool> areOnDifferentVolumes, FileOperationMessages? messages = null)
	{
		_areOnDifferentVolumes = areOnDifferentVolumes;
		_messages = messages ?? FileOperationMessages.Default;
	}

	/// <summary>The one instance, which reports its failures in the English texts of <see cref="FileOperationMessages.Default"/>.</summary>
	public static LocalWritableFileTreeFileSystem Instance { get; } = new();

	/// <inheritdoc/>
	public IReadOnlyList<FileTreeEntry> ReadDirectory(string path) => _reader.ReadDirectory(path);

	/// <inheritdoc/>
	public FileAttributes GetAttributes(string path) => _reader.GetAttributes(path);

	/// <inheritdoc/>
	public bool DirectoryExists(string path) => Directory.Exists(path);

	/// <inheritdoc/>
	public string GetPathOnDisk(string folderPath, string name) => _reader.GetPathOnDisk(folderPath, name);

	/// <inheritdoc/>
	public string? ReadText(string path) => _reader.ReadText(path);

	/// <inheritdoc/>
	public bool FileExists(string path) => File.Exists(path);

	/// <inheritdoc/>
	public long GetFileLength(string path) => new FileInfo(path).Length;

	/// <inheritdoc/>
	public DateTime GetLastWriteTimeUtc(string path) => File.GetLastWriteTimeUtc(path);

	/// <inheritdoc/>
	public string? FindHeldItem(string path) => HeldItemProbe.FindHeldItem(path);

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

		// The refusal comes before the folder that is replaced is set aside, so a refused move changes nothing.
		if (_areOnDifferentVolumes(sourcePath, destinationPath))
			ThrowIfHoldsLink(sourcePath);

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
				throw new IOException(FileOperationMessages.Format(_messages.FolderNotEmptyFormat, path));

			if (onlyIfEmpty)
				Directory.Delete(path, recursive: false);
			else
				LocalDeleter.DeleteFolder(path);

			return;
		}

		if (onlyIfEmpty && new FileInfo(path).Length > 0)
			throw new IOException(FileOperationMessages.Format(_messages.FileNotEmptyFormat, path));

		LocalDeleter.DeleteFile(path);
	}

	// Whether two paths start at different roots, such as two drives; a folder cannot be renamed from one to the other.
	internal static bool AreOnDifferentVolumes(string firstPath, string secondPath)
	{
		StringComparison comparison = OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
		return !string.Equals(Path.GetPathRoot(Path.GetFullPath(firstPath)), Path.GetPathRoot(Path.GetFullPath(secondPath)), comparison);
	}

	// A folder that is replaced is set aside under a temporary name first and deleted only after the new one is in place, so a failure loses nothing.
	// The placement removes what it started when it fails, because the destination is free while the old folder is aside.
	private void ReplaceFolder(string destinationPath, Action place)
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
		catch (FolderSourceNotRemovedException)
		{
			// The new folder is in place and whole, so the old one is not put back, and its message is the one to report.
			DeleteAside(aside);
			throw;
		}
		catch (Exception failure)
		{
			Restore(aside, destinationPath, failure);
			throw;
		}

		DeleteAside(aside);
	}

	private static void DeleteAside(string aside)
	{
		try
		{
			LocalDeleter.DeleteFolder(aside);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The new folder is in place, so a leftover that is locked is only garbage under a name with a leading dot,
			// and reporting a failure would be wrong.
		}
	}

	private void Restore(string aside, string destinationPath, Exception failure)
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
			throw new IOException(FileOperationMessages.Format(_messages.FolderNotPutBackFormat, destinationPath, aside), failure);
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
			LocalDeleter.DeleteFolder(sourcePath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The original can be partly deleted by now, so the copy stays: it is the only whole one.
			throw new FolderSourceNotRemovedException(
				FileOperationMessages.Format(_messages.SourceNotRemovedFormat, sourcePath, destinationPath, exception.Message),
				exception
			);
		}
	}

	// Copies a folder that does not exist yet, and removes what this call started when it fails, so no partial copy stays.
	private void CopyFolder(string sourcePath, string destinationPath)
	{
		if (Directory.Exists(destinationPath) || File.Exists(destinationPath))
			throw new IOException(FileOperationMessages.Format(_messages.AlreadyExistsFormat, destinationPath));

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

	// A link is skipped as the listing skips it, so the copy holds what the file tree shows. The listing is strict, so a
	// folder that cannot be read fails the copy instead of leaving it short.
	private static void CopyFolderContent(string sourcePath, string destinationPath)
	{
		_ = Directory.CreateDirectory(destinationPath);

		foreach (FileSystemInfo entry in EnumerateStrictly(sourcePath))
		{
			if (FileSystemLinkProbe.IsLink(entry.FullName, entry.Attributes))
				continue;

			string target = Path.Combine(destinationPath, entry.Name);

			if (entry is DirectoryInfo)
				CopyFolderContent(entry.FullName, target);
			else
				File.Copy(entry.FullName, target, overwrite: false);
		}
	}

	// A copy to another volume cannot carry a link: it would have to be created again there, which can need a privilege
	// and can point outside the moved folder, and the delete of the original would remove it.
	private void ThrowIfHoldsLink(string folderPath)
	{
		if (FindLink(folderPath) is { } link)
			throw new IOException(FileOperationMessages.Format(_messages.FolderHoldsLinkFormat, folderPath, link));
	}

	private static string? FindLink(string path)
	{
		if (FileSystemLinkProbe.IsLink(path, File.GetAttributes(path)))
			return path;

		foreach (FileSystemInfo entry in EnumerateStrictly(path))
		{
			if (FileSystemLinkProbe.IsLink(entry.FullName, entry.Attributes))
				return entry.FullName;

			if (entry is DirectoryInfo && FindLink(entry.FullName) is { } link)
				return link;
		}

		return null;
	}

	private static IEnumerable<FileSystemInfo> EnumerateStrictly(string folderPath) =>
		new DirectoryInfo(folderPath).EnumerateFileSystemInfos("*", s_strictOptions);

	private static void RemovePartialCopy(string folderPath)
	{
		try
		{
			if (Directory.Exists(folderPath))
				LocalDeleter.DeleteFolder(folderPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The failure of the copy is the one to report.
		}
	}
}
