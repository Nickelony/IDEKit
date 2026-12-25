using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Views.FileOperations.Tests;

/// <summary>Calls a test before the store reads the stamp of a file, as another program can work in that moment.</summary>
internal sealed class ScriptedStampDocumentFileSystem() : DocumentFileSystemDecorator(new LocalDocumentFileSystem())
{
	/// <summary>Called before each stamp is read, or <see langword="null"/> for none.</summary>
	public Action? BeforeStamp { get; set; }

	public override Task<FileStamp> CaptureStampAsync(string path, CancellationToken cancellationToken = default)
	{
		BeforeStamp?.Invoke();
		return Inner.CaptureStampAsync(path, cancellationToken);
	}
}
