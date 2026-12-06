namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>
/// Tells how a conflict of a merge view stands: undecided, or settled by one of the actions or by the user's own edit.
/// </summary>
/// <remarks>
/// The enum can grow as a merge view settles a conflict another way, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum MergeConflictState
{
	/// <summary>No decision yet; the result shows the conflict markers.</summary>
	Unresolved = 0,

	/// <summary>The result holds the lines of the current side.</summary>
	Current = 1,

	/// <summary>The result holds the lines of the incoming side.</summary>
	Incoming = 2,

	/// <summary>The result holds the current lines, then the incoming lines.</summary>
	Both = 3,

	/// <summary>The result holds the lines of the base.</summary>
	Ignored = 4,

	/// <summary>
	/// The user edited the conflict in the result and removed its conflict markers, so it holds lines that match
	/// none of the actions.
	/// </summary>
	Edited = 5,
}
