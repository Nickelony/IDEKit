namespace Nickelony.Toolkit.Commands;

/// <summary>Reports how a batch ended: the result of each run it made, and whether its changes were kept.</summary>
/// <remarks>
/// A batch is kept only when every run completed and it was no preview. Otherwise the runner takes back the runs that
/// completed, and <see cref="Revert"/> says how that went.
/// </remarks>
public sealed class CommandBatchResult
{
	internal CommandBatchResult(
		CommandRunOutcome outcome,
		IReadOnlyList<CommandRunResult> runs,
		int? failedRunIndex,
		CommandBatchRevertOutcome revert,
		string? message,
		Exception? exception
	)
	{
		Outcome = outcome;
		Runs = Array.AsReadOnly([.. runs]);
		FailedRunIndex = failedRunIndex;
		Revert = revert;
		Message = message;
		Exception = exception;
	}

	/// <summary>
	/// <see cref="CommandRunOutcome.Completed"/> when every run completed, the outcome of the run that ended the batch,
	/// or the outcome of the batch itself when it did not start or could not take its runs back.
	/// </summary>
	/// <remarks>
	/// A batch that the runner refused before any run, such as one for a host without
	/// <see cref="CommandRunnerOptions.BeginBatchUndo"/>, ends as <see cref="CommandRunOutcome.Unavailable"/>, and a revert
	/// that failed, that the undo step refused, or that took the runs back only in part ends it as
	/// <see cref="CommandRunOutcome.Failed"/>.
	/// </remarks>
	public CommandRunOutcome Outcome { get; }

	/// <summary>
	/// The result of each run the batch made, in order, so the item at an index answers the request at the same index of
	/// <see cref="CommandBatchRequest.Runs"/>.
	/// </summary>
	/// <remarks>
	/// The batch stops at the first run that does not complete, so that run is the last item. The list is empty when
	/// no run started, such as when a request names no command or its arguments do not bind.
	/// </remarks>
	public IReadOnlyList<CommandRunResult> Runs { get; }

	/// <summary>
	/// The zero-based index in <see cref="CommandBatchRequest.Runs"/> of the request that ended the batch,
	/// or <see langword="null"/> when no request did.
	/// </summary>
	public int? FailedRunIndex { get; }

	/// <summary>
	/// How the runner took the completed runs back, as it does for a preview and for a batch whose run did not complete,
	/// or <see cref="CommandBatchRevertOutcome.None"/> when it tried no revert.
	/// </summary>
	/// <remarks>
	/// Only <see cref="CommandBatchRevertOutcome.Reverted"/> means that the batch changed nothing that the undo step holds.
	/// </remarks>
	public CommandBatchRevertOutcome Revert { get; }

	/// <summary>
	/// What the caller needs to know beyond the outcome: why the batch ended and what became of its changes,
	/// or <see langword="null"/> for a kept batch.
	/// </summary>
	public string? Message { get; }

	/// <summary>
	/// The exception that ended the batch, of its failing run, of its undo step, or both in an
	/// <see cref="AggregateException"/>; or <see langword="null"/>.
	/// </summary>
	public Exception? Exception { get; }
}

/// <summary>Describes how a batch took back the runs that completed.</summary>
/// <remarks>
/// The enum can grow as a runner learns another way for a revert to end, so a host that switches over it keeps a default
/// branch and reads a member it does not know as changes that may remain.
/// </remarks>
public enum CommandBatchRevertOutcome
{
	/// <summary>
	/// The runner tried no revert, because no run started, or every run completed and the batch was no preview.
	/// </summary>
	None = 0,

	/// <summary>The undo step took back every change of the runs, so the batch changed nothing that the step holds.</summary>
	Reverted = 1,

	/// <summary>
	/// The undo step took nothing back and keeps what it holds as it keeps a kept batch, such as when the user changed the
	/// same history while the batch ran.
	/// </summary>
	/// <remarks>
	/// The step throws <see cref="CommandUndoRefusedException"/> to say so, and <see cref="CommandBatchResult.Message"/>
	/// carries its reason, which says whether part of the changes was already left with no step to undo.
	/// </remarks>
	Refused = 2,

	/// <summary>
	/// The undo step took back only the changes it still held, or none, because the history dropped the others, which the
	/// document still holds with no step to undo them.
	/// </summary>
	/// <remarks>
	/// The step throws <see cref="CommandUndoIncompleteException"/> to say so, such as when a failed undo of another flow
	/// or a clear of the history dropped part of the step while the batch ran.
	/// </remarks>
	Incomplete = 3,

	/// <summary>
	/// The revert threw in another way, such as an undo that failed halfway, so the changes may remain with no step to undo.
	/// </summary>
	Failed = 4,
}
