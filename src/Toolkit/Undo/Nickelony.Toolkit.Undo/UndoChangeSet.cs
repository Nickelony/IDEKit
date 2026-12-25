namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Collects what a change of the lists owes outside the lock: the entries to dispose, the steps to report and
/// the histories to announce.
/// </summary>
internal sealed class UndoChangeSet
{
	private readonly List<(IUndoEntry Entry, IUiDispatcher? Fallback, long Order)> _disposals = [];
	private readonly List<(UndoStepList List, StepChangedEventArgs Args)> _steps = [];
	private readonly HashSet<UndoStepList> _changed = [];

	/// <summary>
	/// The author that the undo or the redo behind the changes was asked for, or <see langword="null"/> when no call names
	/// one.
	/// </summary>
	internal string? RequestedBy { get; set; }

	/// <summary>The end of the undo or the redo behind the changes, or <see langword="null"/> for none.</summary>
	internal RunCompletedEventArgs? CompletedRun { get; set; }

	internal void MarkChanged(UndoStepList list) => _changed.Add(list);

	/// <summary>Queues what happened to a step, for each history that shows it.</summary>
	internal void Report(UndoNode node, UndoStepChangeKind kind, UndoDropKind? dropKind = null)
	{
		foreach (UndoStepList list in node.Lists)
			Report(node, list, kind, dropKind);
	}

	/// <summary>Queues what happened to a step in one history.</summary>
	internal void Report(UndoNode node, UndoStepList list, UndoStepChangeKind kind, UndoDropKind? dropKind = null) =>
		Report(node.StepIn(list), list, kind, dropKind);

	/// <summary>Queues what happened to a step as one history shows it.</summary>
	internal void Report(UndoStep step, UndoStepList list, UndoStepChangeKind kind, UndoDropKind? dropKind = null)
	{
		list.StepChanges++;
		_steps.Add((list, new StepChangedEventArgs(step, kind) { DropKind = dropKind, RequestedBy = RequestedBy }));
	}

	/// <summary>
	/// Queues the disposal of an entry that left. Of the entries that leave together, the one that a run would reach last
	/// comes first: the oldest done change, and the undone change that was made last.
	/// </summary>
	/// <remarks>
	/// An entry that mirrors a stack of its own, as the one of an editor does, then never finds one below it that is about
	/// to leave as well.
	/// </remarks>
	internal void Dispose(UndoChange change, bool isDone = true)
	{
		change.OwesDisposal = change.IsExtending;

		if (!change.IsExtending)
			_disposals.Add((change.Entry, change.FallbackDispatcher, isDone ? change.First : -change.First));
	}

	/// <summary>Whether the entry of a change is among those that left.</summary>
	internal bool Disposes(UndoChange change) => _disposals.Exists(disposal => ReferenceEquals(disposal.Entry, change.Entry));

	/// <summary>
	/// Disposes the entries that left, then raises <c>StepChanged</c> for each step, <c>Changed</c> of each history that
	/// changed and <c>RunCompleted</c> for the run; the caller holds no lock.
	/// </summary>
	/// <remarks>
	/// In code of the host that an earlier change called, all of it comes after what that change still owes, so nobody adds
	/// to a set that was completed.
	/// </remarks>
	internal void Complete(UndoTracker tracker)
	{
		if (_disposals.Count + _steps.Count + _changed.Count > 0 || CompletedRun is not null)
			tracker.Host.Announce(() => CallHost(tracker));
	}

	private void CallHost(UndoTracker tracker)
	{
		foreach ((IUndoEntry entry, IUiDispatcher? fallback, _) in _disposals.OrderBy(disposal => disposal.Order))
			tracker.Host.Dispose(entry, fallback);

		foreach ((UndoStepList list, StepChangedEventArgs args) in _steps)
			list.History.RaiseStepChanged(args);

		foreach (UndoStepList list in _changed)
			list.History.RaiseChanged();

		if (CompletedRun is { } run)
			tracker.RaiseRunCompleted(run);
	}
}
