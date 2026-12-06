namespace Nickelony.Toolkit.FileSearch;

/// <summary>What a finished search found and left out.</summary>
/// <param name="Progress">The totals of the search.</param>
/// <param name="Truncated">
/// Whether the search stopped
/// at <see cref="FileSearchQuery.MaxMatches"/> or <see cref="FileSearchQuery.MaxMatchedFiles"/>, so the folder may hold
/// more matches. It covers only those two limits: a file that the search left out because a match attempt timed out
/// (<see cref="FileSearchProgress.FilesTimedOut"/>) or because it was skipped
/// (<see cref="FileSearchProgress.FilesSkipped"/>) is not part of it, so a host that replaces in every file checks
/// <c>FilesTimedOut</c> as well.
/// </param>
public sealed record FileSearchResult(FileSearchProgress Progress, bool Truncated);
