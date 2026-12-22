namespace Nickelony.Toolkit.Undo;

/// <summary>What happened to a step of a history.</summary>
/// <remarks>
/// The enum can grow as a history learns another change of a step, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum UndoStepChangeKind
{
	/// <summary>The step entered the undo list.</summary>
	Recorded = 0,

	/// <summary>
	/// The step, which stays the same object, took in a later change: an entry merged into it, or
	/// <see cref="UndoHistory.TryAmendNewest"/> extended it.
	/// </summary>
	Extended = 1,

	/// <summary>An undo ran the step, which moved to the redo list.</summary>
	Undone = 2,

	/// <summary>A redo ran the step, which moved back to the undo list.</summary>
	Redone = 3,

	/// <summary>
	/// The step became a part of a joined step, which the next <see cref="Recorded"/> reports.
	/// </summary>
	Joined = 4,

	/// <summary>
	/// The step left the history without a run, and <see cref="StepChangedEventArgs.DropKind"/> says why.
	/// </summary>
	Dropped = 5,
}
