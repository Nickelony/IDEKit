namespace Nickelony.Toolkit.FileSearch;

/// <summary>The matches of one file, in text order.</summary>
/// <param name="FilePath">The full path of the file.</param>
/// <param name="Matches">The matches of the file; never empty.</param>
/// <param name="FromUnsavedText">
/// Whether the matches address the unsaved text of an open document, which the host supplied, and not the file on disk.
/// </param>
public sealed record FileSearchFileResult(string FilePath, IReadOnlyList<FileSearchMatch> Matches, bool FromUnsavedText);
