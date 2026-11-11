namespace Nickelony.Toolkit.FileSearch;

/// <summary>What a running search has done so far.</summary>
/// <param name="FilesSearched">The number of files whose text the search read.</param>
/// <param name="FilesSkipped">The number of files the search left unread or unfinished: binary, too large, unreadable or undecodable.</param>
/// <param name="MatchedFiles">The number of files with a match.</param>
/// <param name="Matches">The number of matches in those files.</param>
public readonly record struct FileSearchProgress(int FilesSearched, int FilesSkipped, int MatchedFiles, int Matches);
