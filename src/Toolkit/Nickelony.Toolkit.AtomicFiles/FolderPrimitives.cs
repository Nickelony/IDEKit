namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>
/// The raw folder operations that <see cref="AtomicFolderReplacer"/> swaps with, so a test makes a move fail
/// on purpose.
/// </summary>
internal sealed record FolderPrimitives
{
	internal static FolderPrimitives Default { get; } = new();

	/// <summary>Tells whether a folder exists at the path.</summary>
	internal Func<string, bool> DirectoryExists { get; init; } = static path => Directory.Exists(path);

	/// <summary>Moves a folder to a path that does not exist, on the same volume.</summary>
	internal Action<string, string> MoveDirectory { get; init; } =
		static (sourcePath, destinationPath) => Directory.Move(sourcePath, destinationPath);

	/// <summary>Deletes a folder and everything in it.</summary>
	internal Action<string> DeleteDirectory { get; init; } = static path => Directory.Delete(path, recursive: true);
}
