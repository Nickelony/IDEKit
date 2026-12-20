namespace Nickelony.Toolkit.Commands;

/// <summary>Reports how a batch ended: the result of each run it made, and whether its changes were kept.</summary>
/// <remarks>
/// A batch is kept only when every run completed and it was no preview. Otherwise the runner takes back the runs that
/// completed, and <see cref="Reverted"/> says whether that worked.
/// </remarks>
public sealed class CommandBatchResult
{
	internal CommandBatchResult(
		CommandRunOutcome outcome,
		IReadOnlyList<CommandRunResult> runs,
		int? failedRunIndex,
		bool reverted,
		string? message,
		Exception? exception,
		bool revertRefused = false,
		bool revertIncomplete = false
	)
	{
		Outcome = outcome;
		Runs = Array.AsReadOnly([.. runs]);
		FailedRunIndex = failedRunIndex;
		Reverted = reverted;
		RevertRefused = revertRefused;
		RevertIncomplete = revertIncomplete;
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
	/// Whether the runner took the completed runs back, as it does for a preview and for a batch whose run did not complete,
	/// so the batch changed nothing that the undo step holds.
	/// </summary>
	public bool Reverted { get; }

	/// <summary>
	/// Whether the undo step refused to take the runs back, so their changes stay in it as one step to undo.
	/// </summary>
	/// <remarks>
	/// The step throws <see cref="CommandUndoRefusedException"/> to say so. A revert that failed in any other way leaves
	/// this <see langword="false"/>, because its changes may remain with no step to undo.
	/// </remarks>
	public bool RevertRefused { get; }

	/// <summary>
	/// Whether the undo step took back only part of the changes of the runs, or none, because the history dropped the
	/// others, which the document still holds with no step to undo them.
	/// </summary>
	/// <remarks>
	/// The step throws <see cref="CommandUndoIncompleteException"/> to say so, such as when a failed undo of another flow
	/// or a clear of the history dropped part of the step while the batch ran. <see cref="Reverted"/> is then
	/// <see langword="false"/>.
	/// </remarks>
	public bool RevertIncomplete { get; }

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
