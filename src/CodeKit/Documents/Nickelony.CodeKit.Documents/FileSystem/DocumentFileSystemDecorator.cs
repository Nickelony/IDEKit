using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>
/// Forwards every <see cref="IDocumentFileSystem"/> member to an inner implementation so a host can override
/// only the operations that need host policy.
/// </summary>
/// <remarks>
/// Derive and override the members that implement host behavior, such as routing a delete through a trash store,
/// while the rest keep forwarding to <see cref="Inner"/>. An override preserves the member's contract:
/// expected environmental failures are reported through the result, only an unexpected exception is thrown,
/// and an expected stamp is validated before a mutation.
/// </remarks>
public abstract class DocumentFileSystemDecorator : IDocumentFileSystem
{
	/// <summary>
	/// Creates a decorator that forwards each operation to <paramref name="inner"/>, unless a subclass overrides it.
	/// </summary>
	/// <param name="inner">The file system that receives the forwarded operations.</param>
	/// <exception cref="ArgumentNullException"><paramref name="inner"/> is <see langword="null"/>.</exception>
	protected DocumentFileSystemDecorator(IDocumentFileSystem inner)
	{
		ArgumentNullException.ThrowIfNull(inner);
		Inner = inner;
	}

	/// <summary>The file system that receives the forwarded operations.</summary>
	protected IDocumentFileSystem Inner { get; }

	/// <inheritdoc/>
	public virtual Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default) =>
		Inner.ReadAsync(path, cancellationToken);

	/// <inheritdoc/>
	public virtual Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken = default) =>
		Inner.CaptureStampAsync(path, cancellationToken);

	/// <inheritdoc/>
	public virtual Task<FileReplacementResult> WriteFileAsync(
		string destinationPath,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	)
	{
		return Inner.WriteFileAsync(destinationPath, content, expectedStamp, cancellationToken);
	}

	/// <inheritdoc/>
	public virtual Task<FileMoveResult> MoveAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		DocumentIdentityPolicy identity,
		CancellationToken cancellationToken = default
	)
	{
		return Inner.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, identity, cancellationToken);
	}

	/// <inheritdoc/>
	public virtual Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		Inner.CreateDirectoryAsync(path, cancellationToken);

	/// <inheritdoc/>
	public virtual Task<FileMoveResult> MoveDirectoryAsync(
		string sourcePath,
		string destinationPath,
		DocumentIdentityPolicy identity,
		CancellationToken cancellationToken = default
	)
	{
		return Inner.MoveDirectoryAsync(sourcePath, destinationPath, identity, cancellationToken);
	}

	/// <inheritdoc/>
	public virtual Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default) =>
		Inner.DeleteAsync(path, expectedStamp, cancellationToken);

	/// <inheritdoc/>
	public virtual Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		Inner.DeleteDirectoryAsync(path, cancellationToken);
}
