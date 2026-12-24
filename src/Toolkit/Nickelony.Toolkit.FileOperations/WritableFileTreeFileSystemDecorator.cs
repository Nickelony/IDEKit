namespace Nickelony.Toolkit.FileOperations;

/// <summary>
/// Forwards every <see cref="IWritableFileTreeFileSystem"/> member to an inner file system, so a host overrides
/// only the operations that need its own policy.
/// </summary>
/// <remarks>
/// <para>
/// Derive and override the members that implement host behavior, such as a delete that sends the item to the recycle
/// bin of the system, while the rest keep forwarding to <see cref="Inner"/>. An override keeps the contract
/// of the member it replaces: a failure that the operation reports is an <see cref="IOException"/>
/// or an <see cref="UnauthorizedAccessException"/>.
/// </para>
/// <para>
/// A member that a later version adds to <see cref="IWritableFileTreeFileSystem"/> or <see cref="IFileTreeFileSystem"/>
/// arrives here, in the same release, as a virtual member that forwards to <see cref="Inner"/>.
/// </para>
/// <para>
/// A service without an <see cref="IFileTrash"/> records each delete as a barrier in the undo history, whatever
/// its file system does with the item, because it plans a delete for good. <see cref="Delete"/> also serves the undo
/// of a creation, which passes <c>onlyIfEmpty</c>, and the undo of a copy, which deletes the files of a folder one by one
/// and then the empty folder, so an override sees those deletes too.
/// </para>
/// </remarks>
public abstract class WritableFileTreeFileSystemDecorator : IWritableFileTreeFileSystem
{
	/// <summary>
	/// Creates a decorator that forwards each member to <paramref name="inner"/>, unless a subclass overrides it.
	/// </summary>
	/// <param name="inner">The file system that receives the forwarded calls.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
	protected WritableFileTreeFileSystemDecorator(IWritableFileTreeFileSystem inner)
	{
		ArgumentNullException.ThrowIfNull(inner);
		Inner = inner;
	}

	/// <summary>The file system that receives the forwarded calls.</summary>
	protected IWritableFileTreeFileSystem Inner { get; }

	/// <inheritdoc/>
	public virtual IReadOnlyList<FileTreeEntry> ReadDirectory(string path) => Inner.ReadDirectory(path);

	/// <inheritdoc/>
	public virtual FileAttributes GetAttributes(string path) => Inner.GetAttributes(path);

	/// <inheritdoc/>
	public virtual bool DirectoryExists(string path) => Inner.DirectoryExists(path);

	/// <inheritdoc/>
	public virtual string GetPathOnDisk(string folderPath, string name) => Inner.GetPathOnDisk(folderPath, name);

	/// <inheritdoc/>
	public virtual string? ReadText(string path) => Inner.ReadText(path);

	/// <inheritdoc/>
	public virtual bool FileExists(string path) => Inner.FileExists(path);

	/// <inheritdoc/>
	public virtual long GetFileLength(string path) => Inner.GetFileLength(path);

	/// <inheritdoc/>
	public virtual DateTime GetLastWriteTimeUtc(string path) => Inner.GetLastWriteTimeUtc(path);

	/// <inheritdoc/>
	public virtual bool HasSameContent(string firstPath, string secondPath) => Inner.HasSameContent(firstPath, secondPath);

	/// <inheritdoc/>
	public virtual IReadOnlyList<string> ReadEntryPaths(string folderPath) => Inner.ReadEntryPaths(folderPath);

	/// <inheritdoc/>
	public virtual string? FindHeldItem(string path) => Inner.FindHeldItem(path);

	/// <inheritdoc/>
	public virtual void CreateDirectory(string path) => Inner.CreateDirectory(path);

	/// <inheritdoc/>
	public virtual void CreateFile(string path) => Inner.CreateFile(path);

	/// <inheritdoc/>
	public virtual void Move(string sourcePath, string destinationPath, bool overwrite) => Inner.Move(sourcePath, destinationPath, overwrite);

	/// <inheritdoc/>
	public virtual void Copy(string sourcePath, string destinationPath, bool overwrite) => Inner.Copy(sourcePath, destinationPath, overwrite);

	/// <inheritdoc/>
	public virtual void Delete(string path, bool onlyIfEmpty) => Inner.Delete(path, onlyIfEmpty);
}
