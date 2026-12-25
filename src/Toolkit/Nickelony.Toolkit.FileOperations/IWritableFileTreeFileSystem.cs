namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// The file-system operations that a file tree needs on top of reading, so a host with a virtual or remote file system
/// can supply its own.
/// </summary>
/// <remarks>
/// <para>
/// A path is a full path in the form <see cref="IFileTreeFileSystem"/> lists, such as the result
/// of <c>LocalPath.Normalize</c>. The members run on any thread, and several calls can overlap:
/// a <see cref="FileOperationService"/> reads with them on the thread of its caller while it plans an operation,
/// and changes the disk on a pool thread. A member throws <see cref="IOException"/>
/// or <see cref="UnauthorizedAccessException"/> for a failure that the operation reports, and the runner of a plan
/// stops at the first one.
/// </para>
/// <para>
/// <see cref="LocalWritableFileTreeFileSystem"/> works on the local disk.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a file system that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IWritableFileTreeFileSystem : IFileTreeFileSystem
{
	/// <summary>Tells whether a file exists.</summary>
	/// <param name="path">The file.</param>
	bool FileExists(string path);

	/// <summary>Returns the length of a file in bytes.</summary>
	/// <param name="path">The file.</param>
	long GetFileLength(string path);

	/// <summary>
	/// Returns the time a file was last written, which the undo of a copy compares with that of the source to find a copy
	/// that was edited afterwards.
	/// </summary>
	/// <param name="path">The file.</param>
	/// <returns>
	/// The time in UTC, which a copy takes over from its source; a host that keeps no times returns one value for every file,
	/// which leaves the length as the only sign of an edit.
	/// </returns>
	/// <remarks>
	/// The undo of a copy with another time than its source needs <see cref="HasSameContent"/>.
	/// </remarks>
	DateTime GetLastWriteTimeUtc(string path);

	/// <summary>
	/// Tells whether two files hold the same bytes, which the undo of a copy asks about a file whose length or time is not
	/// that of its source, such as one whose edit was taken back.
	/// </summary>
	/// <param name="firstPath">The one file.</param>
	/// <param name="secondPath">The other file.</param>
	/// <returns>
	/// <see langword="true"/> when the content is the same; <see langword="false"/> when it is not or the file system cannot
	/// tell, which is the answer of the default implementation and keeps the copy.
	/// </returns>
	bool HasSameContent(string firstPath, string secondPath) => false;

	/// <summary>
	/// Lists the paths of everything in a folder, with what <see cref="IFileTreeFileSystem.ReadDirectory"/> leaves out, such
	/// as a link, so an undo does not take a folder for empty that holds one.
	/// </summary>
	/// <param name="folderPath">The folder.</param>
	/// <returns>The paths; the default implementation lists those that a listing shows.</returns>
	IReadOnlyList<string> ReadEntryPaths(string folderPath) => [.. ReadDirectory(folderPath).Select(entry => entry.FilePath)];

	/// <summary>
	/// Finds an item that keeps a file or a folder from being moved or deleted now, or from coming to a free path, so an undo
	/// asks before it changes anything.
	/// </summary>
	/// <param name="path">The file or the folder, or the free path that one will go to.</param>
	/// <returns>
	/// The path of the item, which is <paramref name="path"/> or an item below it, or <see langword="null"/> when there
	/// is none or the file system cannot tell, which is the answer of the default implementation.
	/// </returns>
	/// <remarks>The call changes nothing. The local file system asks <see cref="HeldItemProbe"/>.</remarks>
	string? FindHeldItem(string path) => null;

	/// <summary>Creates a folder.</summary>
	/// <param name="path">The folder; the folder above it exists.</param>
	void CreateDirectory(string path);

	/// <summary>Creates an empty file.</summary>
	/// <param name="path">The file; the folder above it exists, and the file does not.</param>
	void CreateFile(string path);

	/// <summary>Moves a file or a folder with its content.</summary>
	/// <param name="sourcePath">The file or folder.</param>
	/// <param name="destinationPath">The new path.</param>
	/// <param name="overwrite">
	/// Whether an existing file or folder at the new path is replaced; a replaced folder keeps
	/// nothing of its old content.
	/// </param>
	/// <remarks>
	/// A move that fails leaves the item that <paramref name="overwrite"/>
	/// would have replaced as it was, except in one case that follows. A move of a folder across volumes copies
	/// it and then deletes the original. A folder that holds a link is refused before anything changes, because a link
	/// does not move across volumes, and the exception names the link. When the delete of the original fails, or a file of
	/// it was changed after it was copied, the copy stays, because the original can be partly deleted by then, the replaced
	/// item is gone, and the exception names both folders. The changed file stays where it is.
	/// </remarks>
	void Move(string sourcePath, string destinationPath, bool overwrite);

	/// <summary>Copies a file or a folder with its content.</summary>
	/// <param name="sourcePath">The file or folder.</param>
	/// <param name="destinationPath">The path of the copy.</param>
	/// <param name="overwrite">
	/// Whether an existing file or folder at the path of the copy is replaced; a replaced folder
	/// keeps nothing of its old content, as it does in <see cref="Move"/>. Without it, a path that is taken makes
	/// the copy fail.
	/// </param>
	/// <remarks>
	/// A copy of a folder skips the links that a listing leaves out, and fails when a folder
	/// of it cannot be read, so it is never short. A copy that fails removes what it created, so the path of the copy
	/// is free again unless another program put something there, and leaves the item that <paramref name="overwrite"/>
	/// would have replaced as it was.
	/// </remarks>
	void Copy(string sourcePath, string destinationPath, bool overwrite);

	/// <summary>Deletes a file, or a folder with its content.</summary>
	/// <param name="path">The file or folder.</param>
	/// <param name="onlyIfEmpty">
	/// Whether a folder is deleted only when it holds nothing, and a file only when it has no bytes.
	/// </param>
	/// <remarks>
	/// <para>
	/// A delete of a folder with its content that fails can have deleted part
	/// of the content already, because it cannot be rolled back.
	/// </para>
	/// <para>
	/// The undo of a creation calls this member only for a file whose <see cref="GetFileLength"/> is 0, so a file system
	/// that counts a file with a header as empty answers 0 there too.
	/// </para>
	/// </remarks>
	void Delete(string path, bool onlyIfEmpty);
}
