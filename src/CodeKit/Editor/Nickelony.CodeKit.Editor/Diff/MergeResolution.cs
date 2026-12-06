namespace Nickelony.CodeKit.Editor.Diff;

/// <summary>Selects what a merge view writes into the result for a conflict.</summary>
/// <remarks>
/// The enum can grow as a merge view offers another resolution of a conflict, and an existing value keeps its meaning.
/// </remarks>
public enum MergeResolution
{
	/// <summary>The lines of the current side, which a text merge calls ours.</summary>
	AcceptCurrent = 0,

	/// <summary>The lines of the incoming side, which a text merge calls theirs.</summary>
	AcceptIncoming = 1,

	/// <summary>The current lines, then the incoming lines.</summary>
	AcceptBoth = 2,

	/// <summary>The lines of the base, which settles the conflict without taking either side.</summary>
	Ignore = 3,
}
