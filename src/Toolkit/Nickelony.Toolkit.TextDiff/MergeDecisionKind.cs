namespace Nickelony.Toolkit.TextDiff;

/// <summary>Selects which lines a resolved conflict of a three-way merge takes.</summary>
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
