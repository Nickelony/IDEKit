namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// Reads the folders and files that a walk and a file list need, so a host with a virtual or remote file system
/// can list its own.
/// </summary>
/// <remarks>
/// <para>
/// A path is a full path in the form the file system lists, such as the result of <c>LocalPath.Normalize</c>
/// for a local one. A host that implements its document store over its own files implements this contract
/// over the same files, so the file list and the documents agree.
/// </para>
/// <para>
/// The members run on any thread, and several calls can overlap.
/// <see cref="LocalFileTreeFileSystem"/> reads the local disk.
/// </para>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a file system that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IFileTreeFileSystem
{
	/// <summary>Lists the files and folders that a folder holds, without the entries below its subfolders.</summary>
	/// <param name="path">The folder to read.</param>
	/// <returns>The entries, in any order, without the links that a walk must not follow.</returns>
	/// <exception cref="IOException">The folder vanished or cannot be read; the walk lists no file from it.</exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The caller may not read the folder; the walk lists no file from it.
	/// </exception>
	/// <remarks>
	/// An implementation leaves out every entry that links elsewhere, such as a symbolic link or a junction,
	/// so a walk cannot leave its root or loop. It includes hidden and system entries, and reports the attributes
	/// of each in <see cref="FileTreeEntry.Attributes"/> when it knows them.
	/// </remarks>
	IReadOnlyList<FileTreeEntry> ReadDirectory(string path);

	/// <summary>
	/// Returns the attributes of a file or a folder,
	/// as <see cref="File.GetAttributes(string)"/> does, except that the reparse-point attribute marks a link only.
	/// </summary>
	/// <param name="path">The file or folder.</param>
	/// <returns>
	/// The attributes; <see cref="FileAttributes.Directory"/> marks a folder
	/// and <see cref="FileAttributes.ReparsePoint"/> a link.
	/// </returns>
	/// <exception cref="FileNotFoundException">The file does not exist.</exception>
	/// <exception cref="DirectoryNotFoundException">The folder or a folder above the path does not exist.</exception>
	/// <exception cref="IOException">
	/// The attributes cannot be read now; the list neither adds nor drops the path.
	/// </exception>
	/// <exception cref="UnauthorizedAccessException">
	/// The caller may not read the attributes; the list neither adds nor drops the path.
	/// </exception>
	FileAttributes GetAttributes(string path);

	/// <summary>Tells whether a folder exists.</summary>
	/// <param name="path">The folder.</param>
	/// <returns><see langword="true"/> when the folder exists; otherwise, <see langword="false"/>.</returns>
	bool DirectoryExists(string path);

	/// <summary>
	/// Returns the full path of an entry with the spelling that its folder holds, which differs from a given name
	/// only in its casing.
	/// </summary>
	/// <param name="folderPath">The folder that holds the entry.</param>
	/// <param name="name">The name of the entry, as a report spelled it.</param>
	/// <returns>
	/// The full path of the entry; the path of <paramref name="name"/> when the folder does not tell its spelling.
	/// </returns>
	string GetPathOnDisk(string folderPath, string name);

	/// <summary>Reads the text of a file, such as a <c>.gitignore</c>.</summary>
	/// <param name="path">The file.</param>
	/// <returns>The text; <see langword="null"/> when the file does not exist or cannot be read.</returns>
	string? ReadText(string path);
}
