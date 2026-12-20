namespace Nickelony.Toolkit.Commands;

/// <summary>
/// Tells the runner that the undo step of a batch took back only part of its changes, or none, because the history
/// dropped the others, which the document still holds with no step to undo them.
/// </summary>
/// <remarks>
/// <see cref="ICommandUndoHandle.RevertAsync"/> throws it after it took back what it still held, such as when a failed
/// undo of another flow or a clear of the history dropped part of the step while the batch ran. The batch ends as
/// <see cref="CommandRunOutcome.Failed"/> with <see cref="CommandBatchResult.Revert"/> set to
/// <see cref="CommandBatchRevertOutcome.Incomplete"/>, and its message carries the reason of this exception.
/// </remarks>
public sealed class CommandUndoIncompleteException : Exception
{
	/// <param name="reason">
	/// What could not be taken back and why, such as "Part of 'Fade out' could not be taken back, because a history was
	/// cleared." (an example).
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="reason"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public CommandUndoIncompleteException(string reason)
		: base(ValidateReason(reason)) { }

	private static string ValidateReason(string reason)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(reason);
		return reason;
	}
}
