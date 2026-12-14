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
	/// The path before the rename for <see cref="FileChangeKind.Renamed"/>; <see langword="null"/> for any other kind.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="oldFilePath"/> is <see langword="null"/>, empty or whitespace-only
	/// and <paramref name="kind"/> is <see cref="FileChangeKind.Renamed"/>,
	/// or <paramref name="oldFilePath"/> is not <see langword="null"/> and <paramref name="kind"/> is another kind.
	/// </exception>
	public FileChange(string filePath, FileChangeKind kind, string? oldFilePath)
		: this(filePath, kind)
	{
		if (kind == FileChangeKind.Renamed ? string.IsNullOrWhiteSpace(oldFilePath) : oldFilePath is not null)
			throw new ArgumentException("A renamed change names its old path, and a change of another kind names none.", nameof(oldFilePath));

		OldFilePath = oldFilePath;
	}

	/// <summary>
	/// The path the file had before it moved, or <see langword="null"/> when <see cref="Kind"/>
	/// is not <see cref="FileChangeKind.Renamed"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A renamed change that a watcher reports names it, and a reader ignores
	/// it unless <see cref="Kind"/> is <see cref="FileChangeKind.Renamed"/>. Two changes are equal only when their old
	/// paths are equal too.
	/// </para>
	/// <para>
	/// The three-argument constructor keeps the pair of the kind and this path consistent. The two-argument constructor
	/// builds a renamed change without an old path, and an object initializer or a <see langword="with"/> expression
	/// can still set a path beside another kind; a consumer treats such a change as it treats any change of that kind.
	/// </para>
	/// </remarks>
	public string? OldFilePath { get; init; }
}
