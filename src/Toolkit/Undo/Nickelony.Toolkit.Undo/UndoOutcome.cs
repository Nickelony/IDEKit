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

	/// <summary>The entry ran in the asked direction and moved to the opposite list.</summary>
	Applied = 1,

	/// <summary>No entry was waiting, and after a barrier the message names the barrier.</summary>
	NothingToApply = 2,

	/// <summary>
	/// The entry did not run: a check said it is blocked or obsolete, the entry reported
	/// that it changed nothing, a spanning entry has an entry above it, or the call came from inside a run that holds
	/// the history or a history that its next entry spans.
	/// </summary>
	/// <remarks>
	/// A blocked entry stays, and an obsolete one is dropped. A call from inside a run changes nothing.
	/// </remarks>
	Refused = 3,

	/// <summary>
	/// The entry or its check threw an exception other than a refusal or a cancellation, so the entry is dropped
	/// and every history it was on gets a barrier.
	/// </summary>
	Failed = 4,

	/// <summary>The token was canceled before any change.</summary>
	Canceled = 5,

	/// <summary>
	/// The entry did not run, because a call that names an author found an entry of another author or of none,
	/// such as <see cref="UndoHistory.UndoIfAuthorAsync"/>.
	/// </summary>
	/// <remarks>
	/// The entry stays, and the history changes nothing.
	/// </remarks>
	NotByAuthor = 6,

	/// <summary>
	/// A group revert took back only the entries that a barrier or a clear left it, or none, because the barrier or the
	/// clear dropped the others while the group collected them.
	/// </summary>
	/// <remarks>
	/// Only <see cref="UndoGroup.RevertAsync"/> returns it. The document still holds what the dropped entries did, with no
	/// step to undo it, and the message says whether the revert took back the rest.
	/// </remarks>
	Incomplete = 7,
}
