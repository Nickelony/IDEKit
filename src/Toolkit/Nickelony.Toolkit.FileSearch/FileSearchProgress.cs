namespace Nickelony.Toolkit.FileSearch;

/// <summary>What a search has done so far.</summary>
/// <param name="FilesSearched">The number of files whose text the search read and searched without a timeout.</param>
/// <param name="FilesSkipped">
/// The number of files the search left out: binary, too large, unreadable or undecodable.
/// </param>
/// <param name="FilesTimedOut">
/// The number of files in which a match attempt exceeded the time limit of the pattern, so the pattern
/// is too slow for them; a host that stops at the first one cancels the search when this becomes above zero.
/// </param>
/// <param name="MatchedFiles">The number of files with a match.</param>
/// <param name="Matches">The number of matches in those files.</param>
public readonly record struct FileSearchProgress(int FilesSearched, int FilesSkipped, int FilesTimedOut, int MatchedFiles, int Matches);
