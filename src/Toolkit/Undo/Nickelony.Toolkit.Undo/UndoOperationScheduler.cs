namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Lets a change of the lists through at once, or holds it back until the runs on its histories have ended.
/// </summary>
/// <remarks>
/// <see cref="UndoTracker.Gate"/> guards it. The changes of one history apply in the order in which they arrived.
/// </remarks>
internal sealed class UndoOperationScheduler(Action<Exception> reportFault)
{
	private readonly List<UndoDeferredOperation> _waiting = [];

	/// <summary>
	/// Whether a change of the histories has to wait: a run is in flight on one of them, or an earlier change waits for one.
	/// </summary>
	internal bool IsHeld(IReadOnlyList<UndoHistory> histories) =>
		histories.Any(history => history.RunCount > 0) || _waiting.Exists(operation => operation.Histories.Any(histories.Contains));

	/// <summary>Whether a waiting change touches a place of a step, so it lands on it later.</summary>
	internal bool Touches(UndoNode node) =>
		_waiting.Exists(operation =>
			operation.Histories.Any(history =>
				node.Lists.Contains(history.List) && node.StepIn(history.List).Places.Overlaps(operation.Places)
			)
		);

	/// <summary>Applies a change now, or when the runs on the histories it touches have ended.</summary>
	/// <param name="histories">The histories that the change touches.</param>
	/// <param name="places">What it touches in them.</param>
	/// <param name="operation">Changes the lists and notes in the set that it receives what that owes.</param>
	/// <param name="changes">The set of the call, for a change that does not wait.</param>
	internal void Submit(IReadOnlyList<UndoHistory> histories, UndoPlaces places, Action<UndoChangeSet> operation, UndoChangeSet changes)
	{
		if (IsHeld(histories))
			_waiting.Add(new UndoDeferredOperation(histories, places, operation));
		else
			operation(changes);
	}

	/// <summary>Applies the changes whose histories are free now, in the order in which they arrived.</summary>
	internal void Flush(UndoChangeSet changes)
	{
		HashSet<UndoHistory> held = [];

		for (int index = 0; index < _waiting.Count; )
		{
			UndoDeferredOperation operation = _waiting[index];

			if (operation.Histories.Any(history => history.RunCount > 0 || held.Contains(history)))
			{
				held.UnionWith(operation.Histories);
				index++;

				continue;
			}

			_waiting.RemoveAt(index);

			// A change that faults belongs to the entry that caused it, so the others still apply and the run that flushes ends normally.
			_ = CallbackContainment.TryRun(() => operation.Apply(changes), reportFault);
		}
	}
}
