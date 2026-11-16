namespace Nickelony.Samples;

/// <summary>What a command that opens or changes a hierarchy answers: the rows the hierarchy panel shows now.</summary>
/// <param name="Total">The number of rows the panel shows.</param>
/// <param name="Rows">The rows in panel order, each below its parent.</param>
internal sealed record HierarchyReading(int Total, IReadOnlyList<HierarchyRowReading> Rows);
