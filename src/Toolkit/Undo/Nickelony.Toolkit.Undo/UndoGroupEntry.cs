namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The entry that stands for the children of one group, which a history undoes and redoes as one step.
/// </summary>
/// <remarks>
/// The children undo in reverse order and redo in recorded order. The check of a group asks each child in the order
/// the children would run and stops at the first obsolete answer; otherwise, the first blocked answer decides.
/// A run that has completed one child never cancels the later ones, because a group half applied is worse
/// than one applied.
/// </remarks>
internal sealed class UndoGroupEntry : IUndoEntry, IDisposable
{
	private readonly UndoTracker _tracker;
	private readonly (UndoHistory[] Histories, IUndoEntry Entry)[] _children;

	internal UndoGroupEntry(UndoTracker tracker, string description, string? author, (UndoHistory[] Histories, IUndoEntry Entry)[] children)
	{
		_tracker = tracker;
		_children = children;

		Description = description;
		Author = author;
	}

	public string Description { get; }

	public string? Author { get; }

	public bool CanRedo => _children.All(child => child.Entry.CanRedo);

	public long EstimatedBytes => _children.Sum(child => child.Entry.EstimatedBytes);

	/// <summary>
	/// Whether the newest child of the group is the entry, so a change that continued it extends the group.
	/// </summary>
	internal bool EndsWith(IUndoEntry entry) => _children.Length > 0 && ReferenceEquals(_children[^1].Entry, entry);

	/// <summary>
	/// Makes the group that holds the children of some histories, which the escape of a blocked spanning entry
	/// runs alone.
	/// </summary>
	internal UndoGroupEntry Subset(IReadOnlyCollection<UndoHistory> histories) =>
		new(_tracker, Description, Author, [.. _children.Where(child => child.Histories.Any(histories.Contains))]);

	/// <summary>
	/// Splits histories into the sets that the children tie together: a child that touches several histories keeps
	/// them in one set.
	/// </summary>
	/// <returns>
	/// The sets, each in the order of the creation sequence numbers, and the sets in the order of their first history.
	/// </returns>
	internal List<UndoHistory[]> Partition(IEnumerable<UndoHistory> histories)
	{
		List<List<UndoHistory>> sets = [.. histories.Select(history => new List<UndoHistory> { history })];

		foreach ((UndoHistory[] childHistories, _) in _children.Where(child => child.Histories.Length > 1))
		{
			List<UndoHistory> merged = [];

			foreach (UndoHistory history in childHistories)
			{
				if (sets.Find(set => set.Contains(history)) is not { } found)
					continue;

				merged.AddRange(found);
				_ = sets.Remove(found);
			}

			if (merged.Count > 0)
				sets.Add(merged);
		}

		return [.. sets.Select(set => set.OrderBy(history => history.Sequence).ToArray()).OrderBy(set => set[0].Sequence)];
	}

	public ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken) => CheckAsync(redo: false, cancellationToken);

	public ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken) => CheckAsync(redo: true, cancellationToken);

	public async ValueTask UndoAsync(CancellationToken cancellationToken)
	{
		CancellationToken childToken = cancellationToken;
		bool changed = false;

		for (int index = _children.Length - 1; index >= 0; index--)
		{
			await RunChildAsync(child: _children[index], redo: false, earlierChildChanged: changed, cancellationToken: childToken)
				.ConfigureAwait(true);

			changed = true;
			childToken = CancellationToken.None;
		}
	}

	public async ValueTask RedoAsync(CancellationToken cancellationToken)
	{
		CancellationToken childToken = cancellationToken;
		bool changed = false;

		foreach ((UndoHistory[] Histories, IUndoEntry Entry) child in _children)
		{
			await RunChildAsync(child, redo: true, earlierChildChanged: changed, cancellationToken: childToken).ConfigureAwait(true);

			changed = true;
			childToken = CancellationToken.None;
		}
	}

	public void Dispose()
	{
		foreach ((UndoHistory[] histories, IUndoEntry entry) in _children)
			_tracker.DisposeEntry(entry, FallbackOf(histories));
	}

	private async ValueTask<UndoReadiness> CheckAsync(bool redo, CancellationToken cancellationToken)
	{
		UndoReadiness? blocked = null;

		for (int step = 0; step < _children.Length; step++)
		{
			(UndoHistory[] histories, IUndoEntry entry) = _children[redo ? step : _children.Length - 1 - step];

			UndoReadiness readiness = await UndoEntryInvoker
				.CheckAsync(tracker: _tracker, entry, redo, fallback: FallbackOf(histories), cancellationToken)
				.ConfigureAwait(true);

			if (readiness.Kind == UndoReadinessKind.Obsolete)
				return UndoReadiness.Obsolete($"{entry.Description}: {readiness.Reason}");

			if (readiness.Kind == UndoReadinessKind.Blocked && blocked is null)
				blocked = UndoReadiness.Blocked($"{entry.Description}: {readiness.Reason}");
		}

		return blocked ?? UndoReadiness.Ready;
	}

	private static IUiDispatcher? FallbackOf(UndoHistory[] histories) =>
		histories.Select(history => history.Options.Dispatcher).FirstOrDefault(dispatcher => dispatcher is not null);

	private async ValueTask RunChildAsync(
		(UndoHistory[] Histories, IUndoEntry Entry) child,
		bool redo,
		bool earlierChildChanged,
		CancellationToken cancellationToken
	)
	{
		_tracker.CurrentRun?.Enter(child.Entry);

		try
		{
			await UndoEntryInvoker
				.RunAsync(tracker: _tracker, entry: child.Entry, redo, fallback: FallbackOf(child.Histories), cancellationToken)
				.ConfigureAwait(true);
		}
		catch (Exception exception) when (earlierChildChanged && exception is UndoRefusedException or OperationCanceledException)
		{
			// A refusal or a cancellation after an earlier child changed state leaves the group half applied, which only a failure reports.
			throw new InvalidOperationException(
				$"'{child.Entry.Description}' stopped after an earlier child of '{Description}' had changed state.",
				exception
			);
		}
	}
}
