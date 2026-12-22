namespace Nickelony.Toolkit.Undo;

/// <summary>What happened to a step of a history.</summary>
/// <remarks>
/// The enum can grow as a history learns another change of a step, so a host that switches over it keeps a default
/// branch.
/// </remarks>
public enum UndoStepChangeKind
{
	/// <summary>
	/// The step entered the undo list, or a later entry merged into it, which reports the same step again.
	/// </summary>
	Recorded = 0,

	/// <summary>An undo ran the step, which moved to the redo list.</summary>
	Undone = 1,

	/// <summary>A redo ran the step, which moved back to the undo list.</summary>
	Redone = 2,

	/// <summary>
	/// The step became a part of a joined step, which the next <see cref="Recorded"/> reports.
	/// </summary>
	Joined = 3,

	/// <summary>
	/// The step left the history without a run, and <see cref="StepChangedEventArgs.DropKind"/> says why.
	/// </summary>
	Dropped = 4,
}
