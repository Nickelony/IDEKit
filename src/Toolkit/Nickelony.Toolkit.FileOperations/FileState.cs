namespace Nickelony.Toolkit.FileOperations;

/// <summary>What tells cheaply that a file was written since: its length and its write time.</summary>
internal readonly record struct FileState(long Length, DateTime WriteTime)
{
	internal static FileState Read(IWritableFileTreeFileSystem fileSystem, string path) =>
		new(fileSystem.GetFileLength(path), fileSystem.GetLastWriteTimeUtc(path));
}
