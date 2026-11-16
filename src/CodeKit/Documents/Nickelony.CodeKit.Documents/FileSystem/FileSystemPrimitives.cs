using Nickelony.Toolkit.AtomicFiles;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Supplies the raw file primitives used by <see cref="LocalDocumentFileSystem"/>.</summary>
/// <param name="Atomic">
/// The replace, file move and delete that the atomic writer, the file mover and the file deleter use.
/// </param>
/// <param name="MoveDirectory">Moves a directory to a path that does not exist.</param>
/// <remarks>
/// The file operations are those of <see cref="AtomicFilePrimitives.Default"/> by default,
/// so a document save and an atomic write publish with the same operations; the default directory
/// move is <see cref="Directory.Move(string, string)"/>. The delegates let a caller substitute the operations to make
/// the races and half-completed states around them deterministic.
/// </remarks>
internal sealed record FileSystemPrimitives(AtomicFilePrimitives Atomic, Action<string, string> MoveDirectory)
{
	/// <summary>The operations that act on the local file system.</summary>
	internal static FileSystemPrimitives Default { get; } =
		new(Atomic: AtomicFilePrimitives.Default, MoveDirectory: static (sourcePath, targetPath) => Directory.Move(sourcePath, targetPath));
}
