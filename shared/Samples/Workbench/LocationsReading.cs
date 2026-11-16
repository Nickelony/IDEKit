namespace Nickelony.Samples;

/// <summary>
/// What a command that lists matches or references answers: the rows it shows in a list of the window.
/// </summary>
/// <param name="Total">The number of rows the list has.</param>
/// <param name="FileCount">The number of documents the rows lie in.</param>
/// <param name="Truncated">Whether <paramref name="Locations"/> holds fewer than <paramref name="Total"/>.</param>
/// <param name="Locations">The rows in list order, cut to the requested count.</param>
internal sealed record LocationsReading(int Total, int FileCount, bool Truncated, IReadOnlyList<LocationReading> Locations);
