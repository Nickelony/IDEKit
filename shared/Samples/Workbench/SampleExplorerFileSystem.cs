using System.IO;
using Nickelony.Toolkit.FileEnumeration;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Samples;

/// <summary>
/// The disk of the explorer: it reads and writes the local disk, except that a move and a delete go through the document store, so the tabs and
/// the documents that they touch follow.
/// </summary>
/// <remarks>
/// The runner of the file operations calls a step on a pool thread, so the store may reach the editors through its dispatcher while that
/// thread waits. A move that replaces an item, and a copy, are plain disk work, because the store renames a document and never replaces one.
/// </remarks>
internal sealed class SampleExplorerFileSystem(SampleDocuments documents) : IWritableFileTreeFileSystem
{
	private static LocalWritableFileTreeFileSystem Local => LocalWritableFileTreeFileSystem.Instance;

	public IReadOnlyList<FileTreeEntry> ReadFolder(string folderPath) => Local.ReadFolder(folderPath);

	public FileAttributes GetAttributes(string path) => Local.GetAttributes(path);

	public bool DirectoryExists(string path) => Local.DirectoryExists(path);

	public string GetPathOnDisk(string folderPath, string name) => Local.GetPathOnDisk(folderPath, name);

	public string? ReadText(string filePath) => Local.ReadText(filePath);

	public bool FileExists(string path) => Local.FileExists(path);

	public long GetFileLength(string path) => Local.GetFileLength(path);

	public DateTime GetLastWriteTimeUtc(string path) => Local.GetLastWriteTimeUtc(path);

	public void CreateDirectory(string path) => Local.CreateDirectory(path);

	public void CreateFile(string path) => Local.CreateFile(path);

	public void Copy(string sourcePath, string destinationPath, bool overwrite) => Local.Copy(sourcePath, destinationPath, overwrite);

	public void Move(string sourcePath, string destinationPath, bool overwrite)
	{
		if (overwrite)
		{
			Local.Move(sourcePath, destinationPath, overwrite);
			return;
		}

		Task<string> renaming = Local.DirectoryExists(sourcePath)
			? documents.RenameFolderAsync(sourcePath, destinationPath)
			: documents.RenameFileAsync(sourcePath, destinationPath);

		string outcome = renaming.GetAwaiter().GetResult();

		if (outcome != "Renamed")
			throw new IOException(outcome);
	}

	public void Delete(string path, bool onlyIfEmpty)
	{
		bool isFolder = Local.DirectoryExists(path);

		// An empty folder holds no document, so the disk deletes it; the undo of a creation relies on the same rule for the file it made.
		if (isFolder && onlyIfEmpty)
		{
			Local.Delete(path, onlyIfEmpty);
			return;
		}

		Task<string> deleting = isFolder ? documents.DeleteFolderAsync(path) : documents.DeleteFileAsync(path);
		string outcome = deleting.GetAwaiter().GetResult();

		if (outcome != "Deleted")
			throw new IOException(outcome);
	}
}
