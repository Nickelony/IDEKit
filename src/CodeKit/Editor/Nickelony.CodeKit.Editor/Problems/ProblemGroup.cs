namespace Nickelony.CodeKit.Editor.Problems;

/// <summary>Holds the problems that share one source, project or document, with their counts.</summary>
/// <param name="Kind">The property that the problems of the group share.</param>
/// <param name="Key">The value of the property, which identifies the group among its siblings.</param>
/// <param name="Label">
/// The text a view shows for the group: the name of a document, or the source or project name.
/// </param>
/// <param name="Counts">The problems below the group, by severity.</param>
/// <param name="Children">The groups of the next level of the grouping; empty at the last level.</param>
/// <param name="Entries">The problems of the group, ordered by place; empty above the last level.</param>
public sealed record ProblemGroup(
	ProblemGroupKind Kind,
	string Key,
	string Label,
	ProblemCounts Counts,
	IReadOnlyList<ProblemGroup> Children,
	IReadOnlyList<ProblemEntry> Entries
);
