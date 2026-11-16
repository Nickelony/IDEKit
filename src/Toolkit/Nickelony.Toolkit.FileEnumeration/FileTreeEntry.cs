namespace Nickelony.Toolkit.FileEnumeration;

/// <summary>
/// One file or folder that a folder holds, as <see cref="IFileTreeFileSystem.ReadDirectory"/> reports it.
/// </summary>
/// <param name="FilePath">The full path of the entry, in the form the file system lists.</param>
/// <param name="Name">The name of the entry, without the folder.</param>
/// <param name="IsDirectory"><see langword="true"/> for a folder; <see langword="false"/> for a file.</param>
public readonly record struct FileTreeEntry(string FilePath, string Name, bool IsDirectory)
{
	/// <summary>
	/// The attributes
	/// that the listing reported, such as <see cref="FileAttributes.Hidden"/> and <see cref="FileAttributes.System"/>,
	/// or <see cref="FileAttributes.None"/> for a file system that reports none.
	/// </summary>
	/// <remarks>
	/// The reparse-point attribute is never set, because a listing leaves out links and a cloud-sync placeholder
	/// is no link. On Unix the runtime reports a name that starts with a dot as hidden.
	/// </remarks>
	public FileAttributes Attributes { get; init; }
}
