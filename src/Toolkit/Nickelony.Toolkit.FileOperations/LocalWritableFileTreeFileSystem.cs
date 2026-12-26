using Nickelony.Toolkit.AtomicFiles;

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
/// <para>
/// A move or a copy that replaces a link takes the place of the link and leaves its target alone.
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

	private const int ComparisonBufferLength = 81920;

	// The HResult of a copy whose destination exists: ERROR_FILE_EXISTS, and the errno EEXIST, which the runtime reports as it is.
	private const int WindowsFileExists = unchecked((int)0x80070050);
	private const int UnixFileExists = 17;

	private readonly LocalFileTreeFileSystem _reader = LocalFileTreeFileSystem.Instance;
	private readonly Func<string, string, bool> _areOnDifferentVolumes;
	private readonly FileOperationMessages _messages;
	private readonly LocalWritableFileTreeFileSystemTestHooks _testHooks;

	/// <summary>Creates a file system on the local disk.</summary>
	/// <param name="messages">
	/// The texts of the failures it reports, or <see langword="null"/> for <see cref="FileOperationMessages.Default"/>.
	/// </param>
	public LocalWritableFileTreeFileSystem(FileOperationMessages? messages = null)
		: this(AreOnDifferentVolumes, messages) { }

	internal LocalWritableFileTreeFileSystem(
		Func<string, string, bool> areOnDifferentVolumes,
		FileOperationMessages? messages = null,
		LocalWritableFileTreeFileSystemTestHooks? testHooks = null
	)
	{
		_areOnDifferentVolumes = areOnDifferentVolumes;
		_testHooks = testHooks ?? LocalWritableFileTreeFileSystemTestHooks.None;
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
	/// <remarks>The call reads both files, unless their lengths differ.</remarks>
	public bool HasSameContent(string firstPath, string secondPath)
	{
		ArgumentNullException.ThrowIfNull(firstPath);
		ArgumentNullException.ThrowIfNull(secondPath);

		using FileStream first = OpenForComparison(firstPath);
		using FileStream second = OpenForComparison(secondPath);

		if (first.Length != second.Length)
			return false;

		byte[] firstBytes = new byte[ComparisonBufferLength];
		byte[] secondBytes = new byte[ComparisonBufferLength];

		while (true)
		{
			int firstCount = first.ReadAtLeast(firstBytes, firstBytes.Length, throwOnEndOfStream: false);
			int secondCount = second.ReadAtLeast(secondBytes, secondBytes.Length, throwOnEndOfStream: false);

			if (!firstBytes.AsSpan(0, firstCount).SequenceEqual(secondBytes.AsSpan(0, secondCount)))
				return false;

			if (firstCount < firstBytes.Length)
				return true;
		}
	}

	/// <inheritdoc/>
	public IReadOnlyList<string> ReadEntryPaths(string folderPath) => Directory.GetFileSystemEntries(folderPath);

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
			// The link would lead to itself afterwards, and nothing would have the content any more.
			if (overwrite && CopiedContent.IsLinkTo(this, sourcePath, destinationPath))
				throw new IOException(FileOperationMessages.Format(_messages.AlreadyExistsFormat, destinationPath));

			if (overwrite)
				File.Move(sourcePath, destinationPath, overwrite: true);
			else
				AtomicFilePrimitives.Default.MoveFile(sourcePath, destinationPath);

			return;
		}

		// The refusal comes before the folder that is replaced is set aside, so a refused move changes nothing.
		if (_areOnDifferentVolumes(sourcePath, destinationPath))
			ThrowIfHoldsLink(sourcePath);

		if (overwrite && Directory.Exists(destinationPath))
			ReplaceFolder(sourcePath, destinationPath, () => MoveFolder(sourcePath, destinationPath));
		else
			MoveFolder(sourcePath, destinationPath);
	}

	/// <inheritdoc/>
	public void Copy(string sourcePath, string destinationPath, bool overwrite)
	{
		if (!Directory.Exists(sourcePath))
		{
			if (overwrite && CopiedContent.IsLink(this, destinationPath))
				ReplaceLink(sourcePath, destinationPath);
			else
				File.Copy(sourcePath, destinationPath, overwrite);

			return;
		}

		if (!overwrite || !Directory.Exists(destinationPath))
			CopyFolder(sourcePath, destinationPath);
		else
			ReplaceFolder(sourcePath, destinationPath, () => CopyFolder(sourcePath, destinationPath));
	}

	/// <inheritdoc/>
	public void Delete(string path, bool onlyIfEmpty)
	{
		if (Directory.Exists(path))
		{
			if (onlyIfEmpty && Directory.EnumerateFileSystemEntries(path).Any())
				throw new IOException(FileOperationMessages.Format(_messages.FolderNotEmptyFormat, path));

			if (onlyIfEmpty)
				LocalDeleter.DeleteEmptyFolder(path);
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

	// A copy onto a link would write into its target, so the copy is made beside the link and takes its place.
	private static void ReplaceLink(string sourcePath, string linkPath)
	{
		string copy = Path.Combine(Path.GetDirectoryName(linkPath) ?? linkPath, $".{Guid.NewGuid():N}.copied");
		CopyFile(sourcePath, copy);

		try
		{
			File.Move(copy, linkPath, overwrite: true);
		}
		catch
		{
			File.Delete(copy);
			throw;
		}
	}

	// A folder that is replaced is set aside under a temporary name first and deleted only after the new one is in place, so a failure loses nothing.
	// The placement removes what it started when it fails, because the destination is free while the old folder is aside.
	//
	// A source that went aside too is the folder itself under another spelling, or lies in it, so nothing is placed and the folder is put back.
	private void ReplaceFolder(string sourcePath, string destinationPath, Action place)
	{
		string aside = Path.Combine(
			Path.GetDirectoryName(Path.TrimEndingDirectorySeparator(destinationPath)) ?? destinationPath,
			$".{Guid.NewGuid():N}.replaced"
		);

		Directory.Move(destinationPath, aside);

		try
		{
			if (!Directory.Exists(sourcePath))
				throw new IOException(FileOperationMessages.Format(_messages.AlreadyExistsFormat, destinationPath));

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

		CopiedContent copied = CopyFolder(sourcePath, destinationPath);

		try
		{
			// A file that another program wrote after it was copied has its newer text only here.
			if (copied.Delete(this, sourcePath, counterpart: destinationPath) is { } changed)
				throw new IOException(FileOperationMessages.Format(_messages.CopyChangedFormat, changed));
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

	// Copies a folder that does not exist yet, and removes what this call copied when it fails, so no partial copy stays.
	private CopiedContent CopyFolder(string sourcePath, string destinationPath)
	{
		if (Directory.Exists(destinationPath) || File.Exists(destinationPath))
			throw new IOException(FileOperationMessages.Format(_messages.AlreadyExistsFormat, destinationPath));

		CopiedContent copied = new(sourcePath);

		try
		{
			CopyFolderContent(copied, relativePath: string.Empty, destinationPath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			RemovePartialCopy(copied, destinationPath);
			throw;
		}

		return copied;
	}

	// A link is skipped as the listing skips it, so the copy holds what the file tree shows. The listing is strict, so a
	// folder that cannot be read fails the copy instead of leaving it short.
	private void CopyFolderContent(CopiedContent copied, string relativePath, string destinationPath)
	{
		string sourcePath = Path.Join(copied.SourcePath, relativePath);

		copied.Add(this, sourcePath, relativePath, isFolder: true);
		_ = Directory.CreateDirectory(destinationPath);

		foreach (FileSystemInfo entry in EnumerateStrictly(sourcePath))
		{
			if (FileSystemLinkProbe.IsLink(entry.FullName, entry.Attributes))
				continue;

			string relative = Path.Join(relativePath, entry.Name);
			string target = Path.Combine(destinationPath, entry.Name);

			if (entry is DirectoryInfo)
			{
				CopyFolderContent(copied, relative, target);
				continue;
			}

			copied.Add(this, entry.FullName, relative, isFolder: false);
			CopyFile(entry.FullName, target);

			_testHooks.AfterFileCopy?.Invoke(entry.FullName);
		}
	}

	// A copy that breaks off, such as on a full disk, leaves a part of the file on some systems. A file that was there before belongs to another program.
	private static void CopyFile(string sourcePath, string destinationPath)
	{
		try
		{
			File.Copy(sourcePath, destinationPath, overwrite: false);
		}
		catch (IOException exception) when (exception.HResult is not (WindowsFileExists or UnixFileExists) && File.Exists(destinationPath))
		{
			File.Delete(destinationPath);
			throw;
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

	private void RemovePartialCopy(CopiedContent copied, string folderPath)
	{
		try
		{
			_ = copied.Delete(this, folderPath, copied.SourcePath);
		}
		catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
		{
			// The failure of the copy is the one to report.
		}
	}

	private static FileStream OpenForComparison(string path) =>
		new(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete, bufferSize: 1, FileOptions.SequentialScan);
}
