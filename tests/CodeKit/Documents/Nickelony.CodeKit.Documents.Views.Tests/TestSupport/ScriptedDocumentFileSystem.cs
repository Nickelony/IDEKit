using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Views.Tests;

/// <summary>Calls a script of the test after each file write, so the test cancels a run between two files.</summary>
/// <remarks>
/// The decorator base forwards every other member to the real file system.
/// </remarks>
internal sealed class ScriptedDocumentFileSystem(LocalDocumentFileSystem inner) : DocumentFileSystemDecorator(inner)
{
	/// <summary>Called with the path after the write reached the disk.</summary>
	public Action<string>? AfterWrite { get; set; }

	public override async Task<FileWriteResult> WriteAsync(
		string destinationPath,
		ReadOnlyMemory<byte> content,
		FileStamp expectedStamp,
		CancellationToken cancellationToken = default
	)
	{
		FileWriteResult result = await Inner.WriteAsync(destinationPath, content, expectedStamp, cancellationToken).ConfigureAwait(false);

		AfterWrite?.Invoke(destinationPath);
		return result;
	}
}
