namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Checks and runs the changes of one step in one direction, which for a group is one run over all of them.
/// </summary>
/// <remarks>
/// The changes undo in reverse order and redo in the order they were made. The check asks each entry in the order in which
/// they would run and stops at the first obsolete answer; otherwise, the first blocked answer decides. A run that has
/// completed one entry never cancels the later ones, because a step half applied is worse than one applied.
/// </remarks>
internal sealed class UndoStepRunner(UndoTracker tracker, UndoNode node, bool redo)
{
	private readonly UndoChange[] _changes = redo ? [.. node.Changes] : [.. node.Changes.Reverse()];

	internal async ValueTask<UndoReadiness> CheckAsync(CancellationToken cancellationToken)
	{
		UndoReadiness? blocked = null;

		foreach (UndoChange change in _changes)
		{
			tracker.CurrentRun?.Enter(change.Entry);

			UndoReadiness readiness = await UndoEntryInvoker.CheckAsync(tracker, change, redo, cancellationToken).ConfigureAwait(true);

			if (readiness.Kind == UndoReadinessKind.Obsolete)
				return Describe(change, readiness);

			if (readiness.Kind == UndoReadinessKind.Blocked && blocked is null)
				blocked = Describe(change, readiness);
		}

		return blocked ?? UndoReadiness.Ready;
	}

	internal async ValueTask RunAsync(CancellationToken cancellationToken)
	{
		bool changed = false;

		foreach (UndoChange change in _changes)
		{
			tracker.CurrentRun?.Enter(change.Entry);

			try
			{
				await UndoEntryInvoker
					.RunAsync(tracker, change, redo, changed ? CancellationToken.None : cancellationToken)
					.ConfigureAwait(true);
			}
			catch (Exception exception) when (changed && exception is UndoRefusedException or OperationCanceledException)
			{
				// A refusal or a cancellation after an earlier entry changed state leaves the step half applied, which only a failure reports.
				throw new InvalidOperationException(
					$"'{change.Entry.Description}' stopped after an earlier child of '{node.Description}' had changed state.",
					exception
				);
			}

			changed = true;
		}
	}

	private UndoReadiness Describe(UndoChange change, UndoReadiness readiness) =>
		node.IsGroup ? readiness with { Reason = $"{change.Entry.Description}: {readiness.Reason}" } : readiness;
}
