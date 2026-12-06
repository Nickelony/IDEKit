namespace Nickelony.Toolkit.TextDiff;

/// <summary>Selects which lines a resolved conflict of a three-way merge takes.</summary>
/// <remarks>
/// The enum can grow as a conflict can take another resolution, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum MergeDecisionKind
{
	/// <summary>The current lines.</summary>
	Current = 0,

	/// <summary>The incoming lines.</summary>
	Incoming = 1,

	/// <summary>The current lines, then the incoming lines.</summary>
	Both = 2,

	/// <summary>The lines that the user wrote in place of both sides.</summary>
	Edited = 3,
}
