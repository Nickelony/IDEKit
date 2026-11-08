using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Supplies the raw file primitives used by <see cref="LocalDocumentFileSystem"/>.</summary>
/// <remarks>
/// The default replace, file move and delete are those of <see cref="AtomicFilePrimitives.Default"/>, so a document save and an atomic write publish
/// with the same operations; the default directory move is <see cref="Directory.Move(string, string)"/>. The delegates let a caller substitute
/// the operations to make the races and half-completed states around them deterministic.
/// </remarks>
internal sealed record FileSystemPrimitives(
	Action<string, string> Replace,
	Action<string, string> MoveFile,
	Action<string, string> MoveDirectory,
	Action<string> DeleteFile
)
{
	/// <summary>The operations that act on the local file system.</summary>
	internal static FileSystemPrimitives Default { get; } =
		new(
			Replace: AtomicFilePrimitives.Default.ReplaceFile,
			MoveFile: AtomicFilePrimitives.Default.MoveFile,
			MoveDirectory: static (sourcePath, targetPath) => Directory.Move(sourcePath, targetPath),
			DeleteFile: AtomicFilePrimitives.Default.DeleteFile
		);
}
