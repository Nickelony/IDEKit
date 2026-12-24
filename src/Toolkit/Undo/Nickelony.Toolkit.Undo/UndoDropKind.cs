namespace Nickelony.Toolkit.Undo;

/// <summary>Why a step left a history without a run.</summary>
/// <remarks>
/// The enum can grow as a history learns another reason to drop a step, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum UndoDropKind
{
	/// <summary>
	/// The history was full, as <see cref="UndoHistoryOptions.MaxDepth"/> and
	/// <see cref="UndoHistoryOptions.MaxEstimatedBytes"/> say.
	/// </summary>
	LimitReached = 0,

	/// <summary>
	/// An undone step can no longer be done again: a new step ended its redo, its entry has none, or the change it was made
	/// for was taken back.
	/// </summary>
	RedoEnded = 1,

	/// <summary>Every entry of the step, or of its part in the history, answered that it cannot run again.</summary>
	Obsolete = 2,

	/// <summary>An undo or a redo failed after it may have changed the places of the step.</summary>
	Failed = 3,

	/// <summary>
	/// A change that cannot be reverted touched the places of the step, or one that no step could take in, such as a
	/// capture whose state could not be read.
	/// </summary>
	Barrier = 4,

	/// <summary>The host discarded the step.</summary>
	Discarded = 5,

	/// <summary>The host cleared or removed the history.</summary>
	Cleared = 6,
}
