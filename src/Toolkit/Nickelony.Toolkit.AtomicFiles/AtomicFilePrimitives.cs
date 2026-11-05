namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>Supplies the raw file operations that <see cref="AtomicFileWriter"/> publishes and cleans up with.</summary>
/// <remarks>
/// <para>
/// The default operations act on the local file system, and a caller substitutes one to make a race or a half-completed publish
/// deterministic. A substitute keeps the contract of its default: <see cref="Replace"/> and <see cref="MoveFile"/> take the staged file and the
/// destination, in that order.
/// </para>
/// <para>
/// The record compares each delegate by reference, so two instances are equal only when they hold the same delegates.
/// </para>
/// </remarks>
public sealed record AtomicFilePrimitives
{
	private readonly Action<string, string> _replace = static (stagedPath, destinationPath) => File.Replace(stagedPath, destinationPath, null);

	// overwrite: false keeps a destination that appeared after the check intact on every platform instead of replacing it silently.
	private readonly Action<string, string> _moveFile = static (stagedPath, destinationPath) => File.Move(stagedPath, destinationPath, overwrite: false);

	private readonly Action<string> _deleteFile = static path => File.Delete(path);

	/// <summary>The operations that act on the local file system.</summary>
	public static AtomicFilePrimitives Default { get; } = new();

	/// <summary>Replaces the existing destination file with the staged file, and fails when the destination does not exist.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public Action<string, string> Replace
	{
		get => _replace;
		init => _replace = value ?? throw new ArgumentNullException(nameof(Replace));
	}

	/// <summary>Moves the staged file to a destination that does not exist, and fails when the destination exists.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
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
