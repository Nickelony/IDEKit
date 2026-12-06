namespace Nickelony.Toolkit.TextDiff;

/// <summary>Classifies a run of a three-way merge by which side changed it relative to the base.</summary>
/// <remarks>
/// The enum can grow as a merge learns another kind of run, so a host that switches over it keeps a default branch.
/// </remarks>
public enum MergeSegmentKind
{
	/// <summary>Neither side changed the lines.</summary>
	Unchanged = 0,

	/// <summary>Only the current side changed the lines.</summary>
	ChangedByCurrent = 1,

	/// <summary>Only the incoming side changed the lines.</summary>
	ChangedByIncoming = 2,

	/// <summary>Both sides changed the lines to the same text.</summary>
	ChangedByBoth = 3,

	/// <summary>Both sides changed the lines, to different text.</summary>
	Conflict = 4,
}
