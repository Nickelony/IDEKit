using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Tests;

/// <summary>A file-system double that logs every call and answers each one from a handler the test sets.</summary>
/// <remarks>
/// Each member appends <c>Member:path</c> to <see cref="Calls"/> before it runs its handler, so a test checks
/// the order of the calls. A handler that is not set answers as an empty file system: a read finds a missing file,
/// a capture reports a missing stamp, and a write, move or delete succeeds without reporting a stamp.
/// </remarks>
internal sealed class ScriptedDocumentFileSystem : IDocumentFileSystem
{
	private readonly object _gate = new();
	private readonly List<string> _calls = [];

	/// <summary>The calls so far, oldest first, each as <c>Member:path</c>.</summary>
	public IReadOnlyList<string> Calls
	{
		get
		{
			lock (_gate)
				return [.. _calls];
		}
	}

	public Func<string, CancellationToken, Task<FileReadResult>> OnRead { get; set; } = static (_, _) => Task.FromResult(FileReadResult.Missing);

	public Func<string, CancellationToken, Task<FileStamp>> OnCaptureStamp { get; set; } = static (_, _) => Task.FromResult(FileStamp.Missing);

	/// <summary>The identity policy each file move carried, oldest first.</summary>
	public List<DocumentIdentityPolicy> MoveIdentities { get; } = [];

	/// <summary>The identity policy each directory move carried, oldest first.</summary>
	public List<DocumentIdentityPolicy> MoveDirectoryIdentities { get; } = [];

	public Func<string, ReadOnlyMemory<byte>, FileStamp, CancellationToken, Task<FileReplacementResult>> OnWrite { get; set; } =
		static (_, _, _, _) => Task.FromResult(new FileReplacementResult(FileReplacementOutcome.Replaced));

	public Func<string, string, FileStamp, CancellationToken, Task<FileMoveResult>> OnMove { get; set; } =
		static (_, _, _, _) => Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));

	public Func<string, string, CancellationToken, Task<FileMoveResult>> OnMoveDirectory { get; set; } =
		static (_, _, _) => Task.FromResult(new FileMoveResult(FileMoveOutcome.Moved));

	public Func<string, FileStamp, CancellationToken, Task<FileDeleteResult>> OnDelete { get; set; } =
		static (_, _, _) => Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

	public Func<string, CancellationToken, Task<FileDirectoryCreationResult>> OnCreateDirectory { get; set; } =
		static (_, _) => Task.FromResult(new FileDirectoryCreationResult(FileDirectoryCreationOutcome.Created));

	public Func<string, CancellationToken, Task<FileDeleteResult>> OnDeleteDirectory { get; set; } =
		static (_, _) => Task.FromResult(new FileDeleteResult(FileDeleteOutcome.Deleted));

	public Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
	{
		Record("Read", path);
		return OnRead(path, cancellationToken);
	}

	public Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken = default)
	{
		Record("Capture", path);
		return OnCaptureStamp(path, cancellationToken);
	}

	public Task<FileReplacementResult> WriteFileAsync(
		string destinationPath,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	)
	{
		Record("Write", destinationPath);
		return OnWrite(destinationPath, content, expectedStamp, cancellationToken);
	}

	public Task<FileMoveResult> MoveAsync(
		string sourcePath,
		string destinationPath,
		FileStamp expectedSourceStamp,
		DocumentIdentityPolicy identity,
		CancellationToken cancellationToken = default
	)
	{
		Record("Move", sourcePath);
		MoveIdentities.Add(identity);

		return OnMove(sourcePath, destinationPath, expectedSourceStamp, cancellationToken);
	}

	public Task<FileMoveResult> MoveDirectoryAsync(
		string sourcePath,
		string destinationPath,
		DocumentIdentityPolicy identity,
		CancellationToken cancellationToken = default
	)
	{
		Record("MoveDirectory", sourcePath);
		MoveDirectoryIdentities.Add(identity);

		return OnMoveDirectory(sourcePath, destinationPath, cancellationToken);
	}

	public Task<FileDeleteResult> DeleteAsync(string path, FileStamp expectedStamp, CancellationToken cancellationToken = default)
	{
		Record("Delete", path);
		return OnDelete(path, expectedStamp, cancellationToken);
	}

	public Task<FileDirectoryCreationResult> CreateDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		Record("CreateDirectory", path);
		return OnCreateDirectory(path, cancellationToken);
	}

	public Task<FileDeleteResult> DeleteDirectoryAsync(string path, CancellationToken cancellationToken = default)
	{
		Record("DeleteDirectory", path);
		return OnDeleteDirectory(path, cancellationToken);
	}

	private void Record(string member, string path)
	{
		lock (_gate)
			_calls.Add($"{member}:{path}");
	}
}
