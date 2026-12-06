namespace Nickelony.Toolkit.ArchiveExtraction;

/// <summary>Sets how the entries of an archive are written.</summary>
public sealed record ArchiveExtractionOptions
{
	/// <summary>The options with every member at its default: files that are there are replaced, and every entry keeps its path.</summary>
	public static ArchiveExtractionOptions Default { get; } = new();

	/// <summary>Whether a file that is there is replaced; when it is <see langword="false"/>, the file stays and the entry counts as skipped.</summary>
	public bool Overwrite { get; init; } = true;

	/// <summary>
	/// A prefix of the entry paths that is removed, or <see langword="null"/> to keep them whole; <c>Engine/Bin/</c>
	/// turns <c>Engine/Bin/x64/game.exe</c> into <c>x64/game.exe</c>.
	/// </summary>
	/// <remarks>
	/// The prefix is compared without regard to case, and an entry that does not start with it keeps only its file name.
	/// </remarks>
	public string? PathPrefixToTrim { get; init; }

	/// <summary>
	/// Decides which entries are extracted, by the path of the entry after <see cref="PathPrefixToTrim"/>, or <see langword="null"/> to
	/// extract all of them.
	/// </summary>
	/// <remarks>
	/// An entry that is not extracted is not checked for its path either, and counts as processed.
	/// </remarks>
	public Func<string, bool>? ShouldExtract { get; init; }
}

/// <summary>Reports how far an extraction is.</summary>
/// <param name="Processed">The number of entries that are done, the skipped ones included.</param>
/// <param name="Total">The number of entries of the extraction.</param>
/// <param name="CurrentEntry">The path in the archive of the entry that was done last.</param>
public sealed record ArchiveExtractionProgress(int Processed, int Total, string CurrentEntry);

/// <summary>Contains what an extraction wrote.</summary>
/// <param name="FilesWritten">The number of files that were written.</param>
/// <param name="FilesSkipped">
/// The number of files that were left alone because they existed and <see cref="ArchiveExtractionOptions.Overwrite"/> was off.
/// </param>
/// <param name="FoldersCreated">
/// The number of folders that the extraction created below the destination folder, for folder entries and for the parent
/// folders of file entries.
/// </param>
public sealed record ArchiveExtractionResult(int FilesWritten, int FilesSkipped, int FoldersCreated);
