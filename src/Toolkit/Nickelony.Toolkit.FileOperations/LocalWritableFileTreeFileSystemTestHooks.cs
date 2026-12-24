namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Holds the hook that exposes the interleaving point between the copies of two files of a folder
/// in <see cref="LocalWritableFileTreeFileSystem"/>.
/// </summary>
/// <remarks>
/// The type is internal and the hook defaults to <see langword="null"/>, so the default configuration installs no hook.
/// </remarks>
internal sealed class LocalWritableFileTreeFileSystemTestHooks
{
	/// <summary>The shared hooks instance that installs no hook.</summary>
	internal static LocalWritableFileTreeFileSystemTestHooks None { get; } = new();

	/// <summary>
	/// The hook invoked after a file of a folder was copied, with the path of its source, so a test can change it while the
	/// rest is copied; or <see langword="null"/>.
	/// </summary>
	internal Action<string>? AfterFileCopy { get; init; }
}
