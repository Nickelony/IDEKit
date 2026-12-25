namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>
/// Supplies the raw file operations that <see cref="AtomicFileWriter"/> probes, publishes and cleans up with.
/// </summary>
/// <remarks>
/// A caller substitutes an operation to make a race or a half-completed publish deterministic, and keeps the contract
/// of its default: <see cref="ReplaceFile"/> and <see cref="MoveFile"/> take the staged file and the destination,
/// in that order, and <see cref="ReplaceFile"/> takes the backup path after them. The record compares
/// each delegate by reference, so two instances are equal only when they hold the same delegates.
/// </remarks>
public sealed record AtomicFilePrimitives
{
	private readonly Func<string, bool> _fileExists = static path => File.Exists(path);

	// ignoreMetadataErrors: true publishes the content even when the attributes or access control entries cannot be merged, as on a network share.
	// A Unix-like replace is one rename that leaves no file behind, and its backup would be a hard link that some file systems refuse.
	private readonly Action<string, string, string> _replaceFile = static (stagedPath, destinationPath, backupPath) =>
		File.Replace(
			sourceFileName: stagedPath,
			destinationFileName: destinationPath,
			destinationBackupFileName: OperatingSystem.IsWindows() ? backupPath : null,
			ignoreMetadataErrors: true
		);

	// A destination that appeared after the check stays instead of being replaced silently. The second move is for Windows, whose call refuses by
	// itself, for another volume, and for the exception that says why the first one refused.
	private readonly Action<string, string> _moveFile = static (stagedPath, destinationPath) =>
	{
		if (!FreePathMoveInterop.TryMove(stagedPath, destinationPath))
			File.Move(stagedPath, destinationPath, overwrite: false);
	};

	private readonly Action<string> _deleteFile = static path => File.Delete(path);

	/// <summary>The operations that act on the local file system.</summary>
	public static AtomicFilePrimitives Default { get; } = new();

	/// <summary>
	/// Tells whether a file exists at the path, which is how the writer picks between a replace and a move.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// A substitute answers for a path that names a folder,
	/// and for one that cannot be probed, with <see langword="false"/>, as <see cref="File.Exists(string)"/> does.
	/// </remarks>
	public Func<string, bool> FileExists
	{
		get => _fileExists;
		init => _fileExists = value ?? throw new ArgumentNullException(nameof(FileExists));
	}

	/// <summary>
	/// Replaces the existing destination file with the staged file, and fails when the destination does not exist.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The third argument is the path where the replaced file waits while the replace runs,
	/// beside the staged file. On Windows, a replace that fails after it set the destination aside leaves
	/// the old file there, and the writer puts it back or removes it when the write ends. The default ignores the path
	/// on a Unix-like system, where the replace is one rename.
	/// </remarks>
	public Action<string, string, string> ReplaceFile
	{
		get => _replaceFile;
		init => _replaceFile = value ?? throw new ArgumentNullException(nameof(ReplaceFile));
	}

	/// <summary>
	/// Moves the staged file to a destination that does not exist, and fails when the destination exists.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default also refuses a file that another program puts there in the last moment, because it leaves the look to the
	/// system. Only a file system of a Unix-like system without such a call, and a move to another volume there, leave a
	/// short time between the look and the move.
	/// </remarks>
	public Action<string, string> MoveFile
	{
		get => _moveFile;
		init => _moveFile = value ?? throw new ArgumentNullException(nameof(MoveFile));
	}

	/// <summary>Deletes the staged file, and does nothing when the file does not exist.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Action<string> DeleteFile
	{
		get => _deleteFile;
		init => _deleteFile = value ?? throw new ArgumentNullException(nameof(DeleteFile));
	}
}
