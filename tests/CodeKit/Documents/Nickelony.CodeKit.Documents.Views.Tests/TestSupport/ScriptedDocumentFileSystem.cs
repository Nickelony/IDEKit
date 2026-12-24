using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>
/// Calls a script of the test before each file read and around each file write, so the test holds a reload or a save or cancels a
/// run between two files.
/// </summary>
/// <remarks>
/// The decorator base forwards every other member to the real file system.
/// </remarks>
internal sealed class ScriptedDocumentFileSystem(LocalDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
{
	/// <summary>Called with the path after the write reached the disk.</summary>
	public Action<string>? AfterWrite { get; set; }

	/// <summary>Called with the path before the write, which waits for the answer.</summary>
	public Func<string, Task>? BeforeWrite { get; set; }

	/// <summary>Called with the path before the read, which waits for the answer.</summary>
	public Func<string, Task>? BeforeRead { get; set; }

	public override async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
	{
		if (BeforeRead is { } beforeRead)
			await beforeRead(path).ConfigureAwait(false);

		return await Inner.ReadAsync(path, cancellationToken).ConfigureAwait(false);
	}

	public override async Task<FileWriteResult> WriteAsync(
		string path,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	)
	{
		if (BeforeWrite is { } beforeWrite)
			await beforeWrite(path).ConfigureAwait(false);

		FileWriteResult result = await Inner.WriteAsync(path, content, expectedStamp, cancellationToken).ConfigureAwait(false);

		AfterWrite?.Invoke(path);
		return result;
	}
}
