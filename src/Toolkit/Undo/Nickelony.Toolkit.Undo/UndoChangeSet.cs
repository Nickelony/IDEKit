namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Collects what a change of the lists owes outside the lock: the entries to dispose and the histories to announce.
/// </summary>
internal sealed class UndoChangeSet
{
	private readonly List<(IUndoEntry Entry, IUiDispatcher? Fallback)> _disposals = [];
	private readonly HashSet<UndoHistory> _changed = [];
	private readonly List<Action> _afterwards = [];

	internal void MarkChanged(UndoHistory history) => _changed.Add(history);

	/// <summary>Queues an announcement that the caller makes once the lock is released.</summary>
	internal void After(Action announcement) => _afterwards.Add(announcement);

	internal void Dispose(UndoNode node) => _disposals.Add((node.Entry, node.FallbackDispatcher));

	internal void Dispose(IUndoEntry entry, UndoHistory history) => _disposals.Add((entry, history.Options.Dispatcher));

	/// <summary>
	/// Disposes the entries that left, then raises <c>Changed</c> of each history that changed; the caller holds
	/// no lock.
	/// </summary>
	internal void Complete(UndoTracker tracker)
	{
		foreach ((IUndoEntry entry, IUiDispatcher? fallback) in _disposals)
			tracker.DisposeEntry(entry, fallback);

		_disposals.Clear();

		foreach (UndoHistory history in _changed)
			history.RaiseChanged();

		_changed.Clear();

		foreach (Action announcement in _afterwards)
			announcement();

		_afterwards.Clear();
	}
}
