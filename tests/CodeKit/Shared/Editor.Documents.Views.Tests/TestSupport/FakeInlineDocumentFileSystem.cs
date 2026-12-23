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
	/// <summary>
	/// Runs once in the middle of the next write, as a person goes on typing while the file is written.
	/// </summary>
	public Action? DuringWrite { get; set; }

	public Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.ReadAsync(path, cancellationToken));

	public Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.CaptureStampAsync(path, cancellationToken));

	public Task<FileWriteResult> WriteAsync(
		string path,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	)
	{
		(Action? duringWrite, DuringWrite) = (DuringWrite, null);
		duringWrite?.Invoke();

		return Complete(inner.WriteAsync(path, content, expectedStamp, cancellationToken));
	}

	public Task<FileMoveResult> MoveAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		DocumentIdentityPolicy identityPolicy,
		CancellationToken cancellationToken = default
	)
	{
		return Complete(inner.MoveAsync(sourcePath, destinationPath, expectedSourceStamp, identityPolicy, cancellationToken));
	}

	public Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.CreateDirectoryAsync(path, cancellationToken));

	public Task<FileMoveResult> MoveDirectoryAsync(
		string sourcePath,
		string destinationPath,
		DocumentIdentityPolicy identityPolicy,
		CancellationToken cancellationToken = default
	)
	{
		return Complete(inner.MoveDirectoryAsync(sourcePath, destinationPath, identityPolicy, cancellationToken));
	}

	public Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default) =>
		Complete(inner.DeleteAsync(path, expectedStamp, cancellationToken));

	public Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default) =>
		Complete(inner.DeleteDirectoryAsync(path, cancellationToken));

	private static Task<T> Complete<T>(Task<T> started) => Task.FromResult(started.GetAwaiter().GetResult());
}
