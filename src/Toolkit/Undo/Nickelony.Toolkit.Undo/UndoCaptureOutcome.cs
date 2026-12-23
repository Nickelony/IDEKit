namespace Nickelony.Toolkit.Undo;

/// <summary>What <see cref="UndoCaptureHandle{TState}.Commit"/> did with the change of a capture.</summary>
/// <remarks>The set is closed: a commit has nothing to record, or a step holds the change, or none does.</remarks>
public enum UndoCaptureOutcome
{
	/// <summary>No commit answers it.</summary>
	Unknown = 0,

	/// <summary>
	/// The state is the one that the capture began with and nothing else changed its places, so there is nothing to
	/// record.
	/// </summary>
	Unchanged = 1,

	/// <summary>The history holds the change as a step, or a group holds it for its step.</summary>
	Recorded = 2,

	/// <summary>
	/// The document can hold a change that no step takes back, because the history keeps none, the change belongs to an
	/// undo or a redo that runs, or the state from before the capture does not lead back.
	/// </summary>
	NoStep = 3,
}
