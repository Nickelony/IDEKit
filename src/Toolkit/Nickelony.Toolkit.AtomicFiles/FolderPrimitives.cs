namespace Nickelony.Toolkit.AtomicFiles;

/// <summary>
/// The raw folder operations and the path comparison that <see cref="AtomicFolderReplacer"/> swaps with, so a test makes a
/// move fail on purpose and runs under the comparison of either kind of file system.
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

	/// <summary>
	/// How two paths compare to tell whether they name one folder: ignoring case on Windows and macOS, whose file
	/// systems ignore case by default, and ordinal elsewhere.
	/// </summary>
	internal StringComparison PathComparison { get; init; } =
		OperatingSystem.IsWindows() || OperatingSystem.IsMacOS() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;
}
