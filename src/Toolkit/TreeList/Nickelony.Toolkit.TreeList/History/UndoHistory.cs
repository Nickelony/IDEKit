namespace Nickelony.Toolkit.TreeList;

/// <summary>The operations of a tree that the user can undo and redo, newest first.</summary>
/// <remarks>
/// <para>
/// The members are safe to call from any thread, because a file operation records its entry on the thread that finished its work.
/// Recording an entry clears the redo list, and the history keeps at most <see cref="MaxDepth"/> entries by dropping the oldest.
/// An operation that cannot be reverted calls <see cref="RecordBarrier"/>, which empties both lists, because an undo of an older entry would then act
/// on a state that is gone. An undo or a redo runs one at a time: a second call while one runs waits for the entry that is next.
/// </para>
/// </remarks>
public sealed class UndoHistory
{
	private readonly object _syncRoot = new();

	private readonly List<IUndoEntry> _undo = [];
	private readonly List<IUndoEntry> _redo = [];

	private Task _lastRun = Task.CompletedTask;

	/// <summary>Creates a history.</summary>
	/// <param name="maxDepth">The largest number of entries kept.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDepth"/> is not positive.</exception>
	public UndoHistory(int maxDepth = 100)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
		MaxDepth = maxDepth;
	}

	/// <summary>
	/// Raised after an entry was recorded, undone, redone or dropped, on the thread that made the change, which is a pool thread when a file
	/// operation finished there; a handler that touches the UI marshals to its thread.
	/// </summary>
	public event EventHandler? Changed;

	/// <summary>The largest number of entries kept.</summary>
	public int MaxDepth { get; }

	/// <summary>The number of entries that can be undone.</summary>
	public int UndoCount
	{
		get
		{
			lock (_syncRoot)
				return _undo.Count;
		}
	}

	/// <summary>The number of entries that can be redone.</summary>
	public int RedoCount
	{
		get
		{
			lock (_syncRoot)
				return _redo.Count;
		}
	}

	/// <summary>The label of the entry that undo would revert, or <see langword="null"/> when none waits.</summary>
	public string? NextUndoLabel
	{
		get
		{
			lock (_syncRoot)
				return _undo.Count > 0 ? _undo[^1].Label : null;
		}
	}

	/// <summary>The label of the entry that redo would do again, or <see langword="null"/> when none waits.</summary>
	public string? NextRedoLabel
	{
		get
		{
			lock (_syncRoot)
				return _redo.Count > 0 ? _redo[^1].Label : null;
		}
	}

	/// <summary>Tells whether undo can run now.</summary>
	/// <param name="reason">Why it cannot, or <see langword="null"/> when it can.</param>
	public bool CanUndo(out string? reason)
	{
		IUndoEntry? newest;

		lock (_syncRoot)
			newest = _undo.Count > 0 ? _undo[^1] : null;

		if (newest is null)
		{
			reason = "Nothing to undo.";
			return false;
		}

		return newest.CanUndo(out reason);
	}

	/// <summary>Records an operation that was done.</summary>
	/// <param name="entry">The operation.</param>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	public void Record(IUndoEntry entry)
	{
		ArgumentNullException.ThrowIfNull(entry);

		lock (_syncRoot)
		{
			_redo.Clear();
			_undo.Add(entry);

			if (_undo.Count > MaxDepth)
				_undo.RemoveRange(0, _undo.Count - MaxDepth);
		}

		RaiseChanged();
	}

	/// <summary>Records an operation that cannot be reverted, which ends the history that came before it.</summary>
	public void RecordBarrier() => Clear();

	/// <summary>Forgets every entry.</summary>
	public void Clear()
	{
		lock (_syncRoot)
		{
			_undo.Clear();
			_redo.Clear();
		}

		RaiseChanged();
	}

	/// <summary>Reverts the newest entry.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	public Task<UndoResult> UndoAsync(CancellationToken cancellationToken = default) => ApplyAsync(redo: false, cancellationToken);

	/// <summary>Does the newest undone entry again.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	public Task<UndoResult> RedoAsync(CancellationToken cancellationToken = default) => ApplyAsync(redo: true, cancellationToken);

	private Task<UndoResult> ApplyAsync(bool redo, CancellationToken cancellationToken)
	{
		lock (_syncRoot)
		{
			Task<UndoResult> run = ApplyAfterAsync(_lastRun, redo, cancellationToken);
			_lastRun = run;

			return run;
		}
	}

	private async Task<UndoResult> ApplyAfterAsync(Task previous, bool redo, CancellationToken cancellationToken)
	{
		// A run that failed or was canceled has reported to its own caller, and the next run starts after it either way.
		await Task.WhenAny(previous).ConfigureAwait(true);
		return await ApplyNextAsync(redo, cancellationToken).ConfigureAwait(true);
	}

	private async Task<UndoResult> ApplyNextAsync(bool redo, CancellationToken cancellationToken)
	{
		List<IUndoEntry> from = redo ? _redo : _undo;
		List<IUndoEntry> to = redo ? _undo : _redo;

		IUndoEntry? entry;

		lock (_syncRoot)
			entry = from.Count > 0 ? from[^1] : null;

		if (entry is null)
			return new UndoResult(UndoOutcome.NothingToApply, Label: null, Message: null);

		if (!redo && !entry.CanUndo(out string? reason))
		{
			Drop(from, entry);
			return new UndoResult(UndoOutcome.Refused, entry.Label, reason);
		}

		try
		{
			await (redo ? entry.RedoAsync(cancellationToken) : entry.UndoAsync(cancellationToken)).ConfigureAwait(true);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			return new UndoResult(UndoOutcome.Canceled, entry.Label, Message: null);
		}
		catch (Exception exception)
		{
			Drop(from, entry);
			return new UndoResult(UndoOutcome.Failed, entry.Label, exception.Message);
		}

		lock (_syncRoot)
		{
			_ = from.Remove(entry);
			to.Add(entry);
		}

		RaiseChanged();
		return new UndoResult(UndoOutcome.Applied, entry.Label, Message: null);
	}

	private void Drop(List<IUndoEntry> list, IUndoEntry entry)
	{
		lock (_syncRoot)
			_ = list.Remove(entry);

		RaiseChanged();
	}

	private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}