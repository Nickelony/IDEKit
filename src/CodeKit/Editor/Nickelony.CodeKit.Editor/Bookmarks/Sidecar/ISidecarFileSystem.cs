using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Editor.Bookmarks;

/// <summary>Abstracts the file operations the <see cref="SidecarLineFile"/> kernel performs.</summary>
/// <remarks>
/// The file system is injectable so the failure mapping is testable;
/// production uses <see cref="SidecarFileSystem.Default"/>.
/// </remarks>
internal interface ISidecarFileSystem
{
	bool FileExists(string path);

	bool DirectoryExists(string path);

	/// <summary>
	/// Writes <paramref name="contents"/> to <paramref name="path"/> as an atomic write, replacing any previous file.
	/// </summary>
	AtomicWriteResult WriteAllText(string path, string contents);

	/// <summary>Deletes <paramref name="path"/>, treating a missing file as a no-op.</summary>
	void Delete(string path);

	/// <summary>
	/// Moves the file at <paramref name="sourcePath"/> onto <paramref name="destinationPath"/>, replacing a file
	/// that sits there.
	/// </summary>
	/// <remarks>
	/// On one volume the move is one atomic step, so a crash leaves the file under one name
	/// or the other and never under both.
	/// </remarks>
	void Move(string sourcePath, string destinationPath);

	/// <summary>
	/// Determines whether two paths sit on one volume, so that a move between them is one atomic step.
	/// </summary>
	bool SharesVolume(string firstPath, string secondPath);

	string[] ReadAllLines(string path);
}
