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
	/// The step did not run: another step or a change in progress lies in its way, a check said that an entry is
	/// blocked or that all of them are obsolete, an entry changed nothing and those that ran before it ran back, the
	/// call names one author of a step that several made, the call came from inside a run that holds the history or a
	/// history that the step spans, or the step came or changed while the call waited.
	/// </summary>
	/// <remarks>
	/// A step whose entries are all obsolete is dropped, and in every other case the step stays.
	/// <see cref="UndoResult.BlockingStep"/> names what lies in the way.
	/// </remarks>
	Refused = 3,

	/// <summary>
	/// An entry threw an exception other than a refusal or the cancellation that the token asked for, and no check of its
	/// content says that nothing changed, or an entry that ran before a refusal could not run back, so the step is
	/// dropped and every history it was on gets a barrier at the places of the step.
	/// </summary>
	Failed = 4,

	/// <summary>The token was canceled before any change.</summary>
	Canceled = 5,

	/// <summary>
	/// The run left a part of the action as it was, or a revert all of it, and no step undoes or redoes that part.
	/// </summary>
	/// <remarks>
	/// An undo returns it for a step with a <see cref="UndoStep.PartWithoutUndo"/>, and an undo or a redo for one in which an
	/// entry answered that it is <see cref="UndoReadiness.Obsolete"/>. The step ran and moved to the other list as with
	/// <see cref="Applied"/>, and the message names the part. The remarks of <see cref="UndoGroup.RevertAsync"/> say when a
	/// revert returns it.
	/// </remarks>
	Incomplete = 6,
}
