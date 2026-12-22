namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Tells the runner that the undo step of a batch refused to take its changes back, so it took none back and keeps what
/// it holds as it keeps a kept batch.
/// </summary>
/// <remarks>
/// <see cref="ICommandUndoHandle.RevertAsync"/> throws it when it changed nothing, such as when the user changed the same
/// history while the batch ran. The batch ends as <see cref="CommandRunOutcome.Failed"/> with
/// <see cref="CommandBatchResult.Revert"/> set to <see cref="CommandBatchRevertOutcome.Refused"/>, and its message
/// carries the reason of this exception.
/// </remarks>
public sealed class CommandUndoRefusedException : Exception
{
	/// <param name="reason">
	/// Why the step refused, such as "Another change reached the history after 'Fade out' began." (an example).
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandUndoRefusedException(string reason)
		: base(ValidateReason(reason)) { }

	private static string ValidateReason(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		return reason;
	}
}
