namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The file-system operations that a file tree needs on top of reading, so a host with a virtual or remote file system
/// can supply its own.
/// </summary>
/// <remarks>
/// <para>
/// A path is a full path in the form <see cref="IFileTreeFileSystem"/> lists,
/// such as the result of <c>LocalPath.Normalize</c>. The members run on a pool thread and several calls can overlap.
/// A member throws <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> for a failure
/// that the operation reports, and the runner of a plan stops at the first one.
/// </para>
/// <para>
/// <see cref="LocalWritableFileTreeFileSystem"/> works on the local disk.
/// </para>
/// </remarks>
public interface IWritableFileTreeFileSystem : IFileTreeFileSystem
{
	/// <summary>Tells whether a file exists.</summary>
	/// <param name="path">The file.</param>
	bool FileExists(string path);

	/// <summary>Gets the length of a file in bytes.</summary>
	/// <param name="path">The file.</param>
	long GetFileLength(string path);

	/// <summary>
	/// Gets the time a file was last written, which the undo of a copy compares to find a copy
	/// that was edited afterwards.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>
	/// The time in UTC; a host that keeps no times returns one value for every file, which leaves the length
	/// as the only sign of an edit.
	/// </returns>
	DateTime GetLastWriteTimeUtc(string path);

	/// <summary>Creates a folder.</summary>
	/// <param name="path">The folder; the folder above it exists.</param>
	void CreateDirectory(string path);

	/// <summary>Creates an empty file.</summary>
	/// <param name="path">The file; the folder above it exists, and the file does not.</param>
	void CreateFile(string path);

	/// <summary>Moves a file or a folder with its content.</summary>
	/// <param name="sourcePath">The file or folder.</param>
	/// <param name="destinationPath">The new path.</param>
	/// <param name="overwrite">Whether an existing file or folder at the new path is replaced.</param>
	/// <remarks>
	/// A move that fails leaves the item that <paramref name="overwrite"/> would have replaced as it was.
	/// </remarks>
	void Move(string sourcePath, string destinationPath, bool overwrite);

	/// <summary>Copies a file or a folder with its content.</summary>
	/// <param name="sourcePath">The file or folder.</param>
	/// <param name="destinationPath">The path of the copy.</param>
	/// <param name="overwrite">Whether an existing file or folder at the path of the copy is replaced.</param>
	void Copy(string sourcePath, string destinationPath, bool overwrite);

	/// <summary>Deletes a file, or a folder with its content.</summary>
	/// <param name="path">The file or folder.</param>
	/// <param name="onlyIfEmpty">
	/// Whether a folder is deleted only when it holds nothing, and a file only when it has no bytes.
	/// </param>
	void Delete(string path, bool onlyIfEmpty);
}
