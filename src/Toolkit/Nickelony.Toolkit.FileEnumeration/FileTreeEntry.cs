namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>One file or folder that a folder holds, as <see cref="IFileTreeFileSystem.ReadFolder"/> reports it.</summary>
/// <param name="Path">The full path of the entry, in the form the file system lists.</param>
/// <param name="Name">The name of the entry, without the folder.</param>
/// <param name="IsDirectory"><see langword="true"/> for a folder; <see langword="false"/> for a file.</param>
public readonly record struct FileTreeEntry(string Path, string Name, bool IsDirectory);
