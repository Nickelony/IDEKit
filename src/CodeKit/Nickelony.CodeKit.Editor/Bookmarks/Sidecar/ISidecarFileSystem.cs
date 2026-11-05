using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Abstracts the file operations the <see cref="SidecarLineFile"/> kernel performs.</summary>
/// <remarks>
/// The file system is injectable so the failure mapping is testable; production uses <see cref="SidecarFileSystem.Default"/>.
/// </remarks>
internal interface ISidecarFileSystem
{
	bool FileExists(string path);

	bool DirectoryExists(string path);

	/// <summary>Writes <paramref name="contents"/> to <paramref name="path"/> as an atomic write, replacing any previous file.</summary>
	AtomicWriteResult WriteAllText(string path, string contents);

	/// <summary>Deletes <paramref name="path"/>, treating a missing file as a no-op.</summary>
	void Delete(string path);

	string[] ReadAllLines(string path);
}
