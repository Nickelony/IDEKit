using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Undo;

/// <summary>Describes how an undo of a workspace edit ended.</summary>
public enum WorkspaceEditUndoOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>Every change of the step was taken back.</summary>
	Undone = 1,

	/// <summary>The history holds no step.</summary>
	NothingToUndo = 2,

	/// <summary>A file is not as the edit left it, so nothing changed; <see cref="WorkspaceEditUndoResult.Reason"/> says which.</summary>
	Refused = 3,

	/// <summary>A change could not be taken back after others were; <see cref="WorkspaceEditUndoResult.Failure"/> says which.</summary>
	PartiallyUndone = 4,

	/// <summary>The token was canceled before the first change, or between two changes, which leaves the step in the history.</summary>
	Canceled = 5,

	/// <summary>Another undo was running, so nothing changed.</summary>
	OperationInProgress = 6,
}

/// <summary>Contains the outcome of undoing the newest step of a <see cref="WorkspaceEditHistory"/>.</summary>
/// <param name="Outcome">How the undo ended.</param>
/// <param name="Title">The title of the step, or <see langword="null"/> when the history held none.</param>
/// <param name="Reason">Why the undo was refused; otherwise, <see langword="null"/>.</param>
/// <param name="Failure">The change that could not be taken back; otherwise, <see langword="null"/>.</param>
public sealed record WorkspaceEditUndoResult(
	WorkspaceEditUndoOutcome Outcome,
	string? Title = null,
	string? Reason = null,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// The documents that the undo opened because the store did not track them, which the host releases when it has no use for them.
	/// </summary>
	public IReadOnlyList<DocumentUri> OpenedDocuments { get; init; } = [];
}
