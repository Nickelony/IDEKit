using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

/// <summary>Holds each file read while a test sets <see cref="Hold"/>, so a reload stays in flight.</summary>
internal sealed class GatedReadDocumentFileSystem() : DocumentFileSystemDecorator(new LocalDocumentFileSystem())
{
	/// <summary>The task that a read waits for, or <see langword="null"/> for none.</summary>
	public Task? Hold { get; set; }

	public override async Task<FileReadResult> ReadAsync(string path, CancellationToken cancellationToken = default)
	{
		if (Hold is { } hold)
			await hold.ConfigureAwait(false);

		return await Inner.ReadAsync(path, cancellationToken).ConfigureAwait(false);
	}
}
