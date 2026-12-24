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
	/// The entry or its check threw an exception other than a refusal or the cancellation that the token asked for, so the
	/// step is dropped and every history it was on gets a barrier at the places of the step.
	/// </summary>
	Failed = 4,

	/// <summary>The token was canceled before any change.</summary>
	Canceled = 5,

	/// <summary>
	/// An undo or a group revert took back only a part of the action, or a revert nothing, and no step undoes the rest.
	/// </summary>
	/// <remarks>
	/// An undo returns it for a step with a <see cref="UndoStep.PartWithoutUndo"/>. The step ran and moved to the redo list as
	/// with <see cref="Applied"/>, and the message names the part that the document keeps. A redo never returns it. The
	/// remarks of <see cref="UndoGroup.RevertAsync"/> say when a revert does.
	/// </remarks>
	Incomplete = 6,
}
