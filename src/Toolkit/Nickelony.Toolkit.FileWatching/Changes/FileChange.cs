namespace Nickelony.Toolkit.FileWatching;

/// <summary>Represents one file change ready for forwarding.</summary>
/// <param name="FilePath">
/// The affected file path; for <see cref="FileChangeKind.Renamed"/>, the path the file has now.
/// </param>
/// <param name="Kind">The effective file change kind.</param>
/// <remarks>
/// The old path of a rename is <see cref="OldFilePath"/>, a property beside the positional ones,
/// so <c>new FileChange(path, kind)</c> and the two-value deconstruction keep compiling.
/// </remarks>
public readonly record struct FileChange(string FilePath, FileChangeKind Kind)
{
	/// <summary>Creates a change that names the path the file had before it moved.</summary>
	/// <param name="filePath">The affected file path; for a rename, the path the file has now.</param>
	/// <param name="kind">The effective file change kind.</param>
	/// <param name="oldFilePath">
	/// The path before the rename, or <see langword="null"/> for a kind
	/// other than <see cref="FileChangeKind.Renamed"/>.
	/// </param>
	public FileChange(string filePath, FileChangeKind kind, string? oldFilePath)
		: this(filePath, kind) => OldFilePath = oldFilePath;

	/// <summary>
	/// The path the file had before it moved, or <see langword="null"/> when <see cref="Kind"/>
	/// is not <see cref="FileChangeKind.Renamed"/>.
	/// </summary>
	/// <remarks>
	/// A renamed change always names it, and two changes are equal only when their old paths are equal too.
	/// </remarks>
	public string? OldFilePath { get; init; }
}
