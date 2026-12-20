using Nickelony.Toolkit.Commands;

namespace Nickelony.Toolkit.Undo.Commands;

/// <summary>
/// The undo step of a batch of command runs over a group of the tracker, which the runner keeps by disposing it or
/// takes back through <see cref="UndoGroup.RevertAsync"/>.
/// </summary>
/// <param name="group">The outermost group that the batch opened.</param>
internal sealed class UndoGroupCommandHandle(UndoGroup group) : ICommandUndoHandle
{
	public async ValueTask RevertAsync(CancellationToken cancellationToken)
	{
		UndoResult result = await group.RevertAsync(cancellationToken).ConfigureAwait(false);

		switch (result.Outcome)
		{
			case UndoOutcome.Applied:
			case UndoOutcome.NothingToApply:
				return;

			case UndoOutcome.Failed:
				throw new InvalidOperationException(
					$"Taking back '{group.Description}' failed, so the history ended where the changes stand: {result.Message}",
					result.Exception
				);

			default:
				throw new InvalidOperationException(
					$"'{group.Description}' could not be taken back, so it stays as one step to undo: {result.Message}"
				);
		}
	}

	// A disposal after a revert finds the group closed and keeps nothing.
	public void Dispose() => group.Dispose();
}
