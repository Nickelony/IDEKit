namespace Nickelony.Toolkit.TreeList;

/// <summary>The operations of a tree that the user can undo and redo, newest first.</summary>
/// <remarks>
/// <para>
/// The members belong to the UI thread. Recording an entry clears the redo list, and the history keeps at most <see cref="MaxDepth"/>
/// entries by dropping the oldest. An operation that cannot be reverted calls <see cref="RecordBarrier"/>, which empties both lists, because an undo
/// of an older entry would then act on a state that is gone.
/// </para>
/// </remarks>
public sealed class UndoHistory
{
	private readonly List<IUndoEntry> _undo = [];
	private readonly List<IUndoEntry> _redo = [];

	/// <summary>Creates a history.</summary>
	/// <param name="maxDepth">The largest number of entries kept.</param>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxDepth"/> is not positive.</exception>
	public UndoHistory(int maxDepth = 100)
	{
		ArgumentOutOfRangeException.ThrowIfNegativeOrZero(maxDepth);
		MaxDepth = maxDepth;
	}

	/// <summary>Raised after an entry was recorded, undone, redone or dropped.</summary>
	public event EventHandler? Changed;

	/// <summary>The largest number of entries kept.</summary>
	public int MaxDepth { get; }

	/// <summary>The number of entries that can be undone.</summary>
	public int UndoCount => _undo.Count;

	/// <summary>The number of entries that can be redone.</summary>
	public int RedoCount => _redo.Count;

	/// <summary>The label of the entry that undo would revert, or <see langword="null"/> when none waits.</summary>
	public string? NextUndoLabel => _undo.Count > 0 ? _undo[^1].Label : null;

	/// <summary>The label of the entry that redo would do again, or <see langword="null"/> when none waits.</summary>
	public string? NextRedoLabel => _redo.Count > 0 ? _redo[^1].Label : null;

	/// <summary>Tells whether undo can run now.</summary>
	/// <param name="reason">Why it cannot, or <see langword="null"/> when it can.</param>
	public bool CanUndo(out string? reason)
	{
		if (_undo.Count == 0)
		{
			reason = "Nothing to undo.";
			return false;
		}

		return _undo[^1].CanUndo(out reason);
	}

	/// <summary>Records an operation that was done.</summary>
	/// <param name="entry">The operation.</param>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	public void Record(IUndoEntry entry)
	{
		ArgumentNullException.ThrowIfNull(entry);

		_redo.Clear();
		_undo.Add(entry);

		if (_undo.Count > MaxDepth)
			_undo.RemoveRange(0, _undo.Count - MaxDepth);

		RaiseChanged();
	}

	/// <summary>Records an operation that cannot be reverted, which ends the history that came before it.</summary>
	public void RecordBarrier() => Clear();

	/// <summary>Forgets every entry.</summary>
	public void Clear()
	{
		_undo.Clear();
		_redo.Clear();

		RaiseChanged();
	}

	/// <summary>Reverts the newest entry.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	public Task<UndoResult> UndoAsync(CancellationToken cancellationToken = default) =>
		ApplyAsync(from: _undo, to: _redo, redo: false, cancellationToken);

	/// <summary>Does the newest undone entry again.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	public Task<UndoResult> RedoAsync(CancellationToken cancellationToken = default) =>
		ApplyAsync(from: _redo, to: _undo, redo: true, cancellationToken);

	private async Task<UndoResult> ApplyAsync(List<IUndoEntry> from, List<IUndoEntry> to, bool redo, CancellationToken cancellationToken)
	{
		if (from.Count == 0)
			return new UndoResult(UndoOutcome.NothingToApply, Label: null, Message: null);

		IUndoEntry entry = from[^1];

		if (!redo && !entry.CanUndo(out string? reason))
		{
			from.RemoveAt(from.Count - 1);
			RaiseChanged();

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
			from.Remove(entry);
			RaiseChanged();

			return new UndoResult(UndoOutcome.Failed, entry.Label, exception.Message);
		}

		from.Remove(entry);
		to.Add(entry);
		RaiseChanged();

		return new UndoResult(UndoOutcome.Applied, entry.Label, Message: null);
	}

	private void RaiseChanged() => Changed?.Invoke(this, EventArgs.Empty);
}
