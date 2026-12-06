using Nickelony.Toolkit.FileOperations;

namespace Nickelony.CodeKit.Documents.Views.FileOperations;

/// <summary>
/// The follow-ups of a host to the file operations that a <see cref="DocumentFileOperationParticipant"/> sees,
/// each optional.
/// </summary>
/// <remarks>
/// A hook runs on a pool thread, one at a time, so a hook that touches a window or an editor marshals to the UI thread.
/// It runs inside the run of the file-operations service that called the participant, and that service runs one
/// operation, undo or redo at a time, and the undo and the redo of an entry call the hooks too. A hook does not start
/// an operation, an undo or a redo of the same service. An operation that a hook starts is refused at the call, awaited
/// or not: the returned task faults with <see cref="InvalidOperationException"/> before anything runs. An undo or a
/// redo through the history ends as <c>UndoOutcome.Refused</c> with its entry kept when the hook awaits it, and also
/// when it does not and the hook runs inside an undo or a redo of the service. One that a hook inside an operation
/// starts and does not await is checked only when its entry runs, so it is refused while the run lasts and runs after
/// the run ends; a hook must not start one without awaiting it. A hook that wants an operation, an undo or a redo to
/// follow starts it where the execution context does not flow, as the file operations guide shows.
/// A hook that throws ends the operation: one that throws from <see cref="Deleting"/> refuses the step with the message
/// of the exception, and one that throws after a step ran leaves the step in the result and in the undo history,
/// as the contract of <see cref="IFileOperationParticipant"/> says.
/// </remarks>
public sealed record DocumentFileOperationHooks
{
	/// <summary>Runs after a file was created, so the host can open it in an editor.</summary>
	public Func<FileOperationStep, CancellationToken, ValueTask>? Created { get; init; }

	/// <summary>
	/// Runs after a file or a folder moved, with the documents below it already re-keyed, so the host can carry
	/// the state it keeps by path along.
	/// </summary>
	public Func<FileOperationStep, CancellationToken, ValueTask>? Moved { get; init; }

	/// <summary>
	/// Runs before a delete takes a file or a folder away, once nothing refused it, while the content of the folder
	/// can still be listed.
	/// </summary>
	public Func<FileOperationStep, CancellationToken, ValueTask>? Deleting { get; init; }

	/// <summary>
	/// Runs after a delete took a file or a folder away, with the views of the documents below it already closed.
	/// </summary>
	public Func<FileOperationStep, CancellationToken, ValueTask>? Deleted { get; init; }

	/// <summary>
	/// Runs when a delete that <see cref="Deleting"/> saw does not run, so the host drops what it kept for the delete.
	/// </summary>
	/// <remarks>
	/// The delete does not run because the disk fails, another participant refuses it, or the operation is canceled.
	/// The hook receives the failure and never a canceled token.
	/// </remarks>
	public Func<FileOperationStep, Exception, CancellationToken, ValueTask>? DeleteFailed { get; init; }
}
