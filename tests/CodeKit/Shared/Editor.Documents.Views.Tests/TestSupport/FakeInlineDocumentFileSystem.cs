using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

#if AVALONIA
namespace Nickelony.CodeKit.Documents.Views.Avalonia.Tests;

#else
namespace Nickelony.CodeKit.Documents.Views.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// A document file system that completes every call before it returns, over a real one, so a test that runs
/// on the one thread of an editor never resumes on a pool thread when the store reads or writes a file.
/// </summary>
internal sealed class FakeInlineDocumentFileSystem(IDocumentFileSystem inner) : IDocumentFileSystem
{
	public Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.ReadAsync(path, cancellationToken));

	public Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.CaptureStampAsync(path, cancellationToken));

	public Task<FileReplacementResult> WriteFileAsync(
		string destinationPath,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	)
	{
		return Complete(inner.WriteFileAsync(destinationPath, content, expectedStamp, cancellationToken));
	}

	public Task<FileMoveResult> MoveAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		DocumentIdentityPolicy identity,
		CancellationToken cancellationToken = default
	)
	{
		return Complete(inner.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, identity, cancellationToken));
	}

	public Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.CreateDirectoryAsync(path, cancellationToken));

	public Task<FileMoveResult> MoveDirectoryAsync(
		string sourcePath,
		string destinationPath,
		DocumentIdentityPolicy identity,
		CancellationToken cancellationToken = default
	)
	{
		return Complete(inner.MoveDirectoryAsync(sourcePath, destinationPath, identity, cancellationToken));
	}

	public Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default) =>
		Complete(inner.DeleteAsync(path, expectedStamp, cancellationToken));

	public Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.DeleteDirectoryAsync(path, cancellationToken));

	private static Task<T> Complete<T>(Task<T> started) => Task.FromResult(started.GetAwaiter().GetResult());
}
