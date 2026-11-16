namespace Nickelony.Toolkit.FileSearch;

/// <summary>What a finished search found and left out.</summary>
/// <param name="Progress">The totals of the search.</param>
/// <param name="Truncated">
/// Whether the search stopped
/// at <see cref="FileSearchQuery.MaxMatches"/> or <see cref="FileSearchQuery.MaxMatchedFiles"/>, so the folder may hold
/// more matches.
/// </param>
public sealed record FileSearchResult(FileSearchProgress Progress, bool Truncated);
