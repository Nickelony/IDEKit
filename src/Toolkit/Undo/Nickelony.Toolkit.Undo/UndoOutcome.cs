namespace Nickelony.Toolkit.Undo;

/// <summary>How an undo or a redo ended.</summary>
/// <remarks>
/// The enum can grow as a history learns another way for an undo or a redo to end, so a host that switches over it
/// keeps a default branch.
/// </remarks>
public enum UndoOutcome
{
	/// <summary>No undo ended; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The step ran in the asked direction and moved to the opposite list.</summary>
	Applied = 1,

	/// <summary>No step was waiting, and after a barrier the message names the barrier.</summary>
	NothingToApply = 2,

	/// <summary>
	/// The step did not run: another step or a change in progress lies in its way, a check said it is blocked or obsolete,
	/// the entry reported that it changed nothing, the call names one author of a step that several made, or the call came
	/// from inside a run that holds the history or a history that the step spans.
	/// </summary>
	/// <remarks>
	/// An obsolete step is dropped, and in every other case the step stays. <see cref="UndoResult.BlockingStep"/> names what
	/// lies in the way.
	/// </remarks>
	Refused = 3,

	/// <summary>
	/// The entry or its check threw an exception other than a refusal or a cancellation, so the step is dropped and every
	/// history it was on gets a barrier at the places of the step.
	/// </summary>
	Failed = 4,

	/// <summary>The token was canceled before any change.</summary>
	Canceled = 5,

	/// <summary>
	/// A group revert took back only the entries that a barrier or a clear left it, or none, because the barrier or the
	/// clear dropped the others while the group collected them.
	/// </summary>
	/// <remarks>
	/// Only <see cref="UndoGroup.RevertAsync"/> returns it. The document still holds what the dropped entries did, with no
	/// step to undo it, and the message says whether the revert took back the rest.
	/// </remarks>
	Incomplete = 6,
}
