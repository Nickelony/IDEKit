namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The undo list and the redo list of one context, such as a document, a tree or a level, with its saved point.
/// </summary>
/// <remarks>
/// <para>
/// A tracker creates a history under a key. Recording an entry clears the redo list,
/// and the history keeps at most <see cref="UndoHistoryOptions.MaxDepth"/> entries by dropping the oldest.
/// An undo or a redo returns an <see cref="UndoResult"/> and never throws for a canceled token. A run waits for the run
/// before it on the same history, and a run on another history does not wait. A call from inside a run that holds the
/// history, or a history that its next entry spans, is refused instead of waiting, as <see cref="UndoAsync"/>
/// describes.
/// </para>
/// <para>
/// The members are safe to call from any thread, because a file operation finishes on a pool
/// thread and records there. A record that arrives while a run moves an entry of this history is held and applied
/// when the run ends, so the lists show the order of the changes.
/// </para>
/// </remarks>
public sealed class UndoHistory
{
	private readonly List<UndoNode> _undo = [];
	private readonly List<UndoNode> _redo = [];

	private object _key;
	private long? _saved = 0;
	private string? _barrierDescription;

	internal UndoHistory(UndoTracker tracker, object key, UndoHistoryOptions options, long sequence)
	{
		Tracker = tracker;
		_key = key;

		Options = options;
		Sequence = sequence;
	}

	/// <summary>Raised after the lists or the saved point changed.</summary>
	/// <remarks>
	/// <see cref="Changed"/> is raised on the thread that changed the lists, outside the lock; when a run on the history
	/// delays a change, that is the thread that finishes the run. A handler that throws is contained and reported to
	/// <c>reportFault</c> of the tracker that created the history, and the handlers after it still run.
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>The key that the tracker finds this history under.</summary>
	public object Key => Volatile.Read(ref _key);

	/// <summary>
	/// The description of the entry that an undo would revert, or <see langword="null"/> when none waits.
	/// </summary>
	public string? NextUndoDescription
	{
		get
		{
			lock (Gate)
				return _undo.Count > 0 ? _undo[^1].Description : null;
		}
	}

	/// <summary>
	/// The description of the entry that a redo would do again, or <see langword="null"/> when none waits.
	/// </summary>
	public string? NextRedoDescription
	{
		get
		{
			lock (Gate)
				return _redo.Count > 0 ? _redo[^1].Description : null;
		}
	}

	/// <summary>The descriptions of the undo list, newest first, for a drop-down of steps.</summary>
	public IReadOnlyList<string> UndoDescriptions
	{
		get
		{
			lock (Gate)
				return [.. _undo.AsEnumerable().Reverse().Select(node => node.Description)];
		}
	}

	/// <summary>The descriptions of the redo list, newest first.</summary>
	public IReadOnlyList<string> RedoDescriptions
	{
		get
		{
			lock (Gate)
				return [.. _redo.AsEnumerable().Reverse().Select(node => node.Description)];
		}
	}

	/// <summary>
	/// The author of the entry that an undo would revert, or <see langword="null"/> when that entry has none or none
	/// waits.
	/// </summary>
	/// <remarks>
	/// <see cref="IUndoEntry.Author"/> says where the author of a step comes from, and <see cref="CanUndo"/> tells
	/// an entry with no author from an empty list.
	/// </remarks>
	public string? NextUndoAuthor
	{
		get
		{
			lock (Gate)
				return _undo.Count > 0 ? _undo[^1].Author : null;
		}
	}

	/// <summary>
	/// The author of the entry that a redo would do again, or <see langword="null"/> when that entry has none or none
	/// waits.
	/// </summary>
	public string? NextRedoAuthor
	{
		get
		{
			lock (Gate)
				return _redo.Count > 0 ? _redo[^1].Author : null;
		}
	}

	/// <summary>
	/// The authors of the undo list, newest first, with <see langword="null"/> for an entry that has none.
	/// </summary>
	/// <remarks>
	/// The list is read under its own lock, so it lines up with <see cref="UndoDescriptions"/> only while nothing
	/// records between the two reads.
	/// </remarks>
	public IReadOnlyList<string?> UndoAuthors
	{
		get
		{
			lock (Gate)
				return [.. _undo.AsEnumerable().Reverse().Select(node => node.Author)];
		}
	}

	/// <summary>
	/// The authors of the redo list, newest first, with <see langword="null"/> for an entry that has none.
	/// </summary>
	public IReadOnlyList<string?> RedoAuthors
	{
		get
		{
			lock (Gate)
				return [.. _redo.AsEnumerable().Reverse().Select(node => node.Author)];
		}
	}

	/// <summary>Whether the undo list holds an entry.</summary>
	public bool CanUndo
	{
		get
		{
			lock (Gate)
				return _undo.Count > 0;
		}
	}

	/// <summary>Whether the redo list holds an entry.</summary>
	public bool CanRedo
	{
		get
		{
			lock (Gate)
				return _redo.Count > 0;
		}
	}

	/// <summary>
	/// Whether the history has unsaved changes: it is anywhere but at the state that <see cref="MarkSaved"/> recorded.
	/// </summary>
	/// <remarks>
	/// An undo back to the saved entry reports
	/// no unsaved changes, and a redo past it reports some. A barrier loses the point, and so does a change that leaves
	/// the saved state without a path: a record that clears the redo list that holds it, an eviction of the entry
	/// that follows it, and the commit of a group that held entries of the history at the save, as
	/// <see cref="UndoGroup"/> describes. This stays <see langword="true"/> until the next <see cref="MarkSaved"/>. A
	/// document history follows the store, whose content comparison stays the authority for a document.
	/// </remarks>
	public bool IsDirty
	{
		get
		{
			lock (Gate)
				return _saved != CurrentRevision;
		}
	}

	/// <summary>
	/// The description of the barrier that bounds an empty undo list, such as "permanent delete",
	/// or <see langword="null"/> when no barrier does.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host shows it as "Nothing to undo after" and this text when <see cref="CanUndo"/> is <see langword="false"/>,
	/// and needs no <see cref="CanUndo"/> guard, because the value is <see langword="null"/> while the undo
	/// list holds an entry. A new history has none. <see cref="RecordBarrier"/> sets it, and so does a run that failed,
	/// as the failed undo or redo of its entry (<c>the failed undo of "Rename symbol"</c>), on every history
	/// that the entry was on, and so does <see cref="DiscardNewest"/> when it drops an entry, on every history
	/// of that entry. A later barrier replaces it.
	/// </para>
	/// <para>
	/// <see cref="Clear"/>, <see cref="UndoTracker.Clear"/> and the removal of the history forget it. So does an entry
	/// that leaves the oldest end of the undo list without running, because the list then ends at a loss
	/// that the barrier did not cause: an eviction by depth or by size, a spanning entry that another history dropped,
	/// a <see cref="ClearOwnEntries"/> call and an obsolete entry that was dropped. A record, an undo,
	/// a redo and a save leave it, so a barrier that newer entries sit above shows again once an undo has taken
	/// them back.
	/// </para>
	/// <para>
	/// Every change of it comes with <see cref="Changed"/>, which is raised after the value is set,
	/// so a host that shows a tooltip for a disabled undo refreshes it from the handler. A barrier recorded
	/// while a run holds the history is held until the run ends, and this property then shows the earlier value
	/// until <see cref="Changed"/> is raised. The read is safe from any thread.
	/// </para>
	/// </remarks>
	public string? BarrierDescription
	{
		get
		{
			lock (Gate)
				return _undo.Count == 0 ? _barrierDescription : null;
		}
	}

	internal UndoTracker Tracker { get; }

	internal UndoHistoryOptions Options { get; }

	/// <summary>
	/// The number that the tracker gave the history when it created it, which orders the lanes of a run
	/// over several histories.
	/// </summary>
	internal long Sequence { get; }

	internal SemaphoreSlim Lane { get; } = new(1, 1);

	/// <summary>The number of runs that changed this history and have not ended; a record waits for them.</summary>
	internal int RunCount { get; set; }

	internal bool IsRemoved { get; set; }

	/// <summary>Whether the newest entry may absorb the next record.</summary>
	internal bool CanMerge { get; set; }

	internal long CurrentRevision { get; set; }

	/// <summary>The barrier text that the runner reads when it holds the gate and the undo list is empty.</summary>
	internal string? BarrierDescriptionLocked => _barrierDescription;

	private object Gate => Tracker.Gate;

	/// <summary>Records one change that was made, as an entry of this history.</summary>
	/// <param name="entry">The change.</param>
	/// <param name="group">
	/// The group to join, or <see langword="null"/> for the ambient group of the calling flow.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> belongs to another tracker.</exception>
	/// <remarks>
	/// A recorder that the ambient group does not reach, such as a timer that started before the group opened,
	/// passes the group it took from the code that started the work. A closed group collects nothing, so the entry
	/// is then recorded on its own. A call made while an undo or a redo runs in the same async
	/// flow records nothing, because what the playback of an entry does belongs to that entry.
	/// </remarks>
	public void Record(IUndoEntry entry, UndoGroup? group = null)
	{
		ArgumentNullException.ThrowIfNull(entry);
		Tracker.Record(this, entry, group);
	}

	/// <summary>Reads the state before a change, so the change can record one entry that swaps the states.</summary>
	/// <typeparam name="TState">The state that the change replaces.</typeparam>
	/// <param name="request">Says how to read, apply and check the state.</param>
	/// <returns>The handle that records the entry when the change is done.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or a delegate of it is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <see cref="UndoCaptureRequest{TState}.Description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public UndoCaptureHandle<TState> BeginCapture<TState>(UndoCaptureRequest<TState> request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Description);

		ArgumentNullException.ThrowIfNull(request.CaptureState);
		ArgumentNullException.ThrowIfNull(request.ApplyState);

		return new UndoCaptureHandle<TState>(this, request, request.CaptureState());
	}

	/// <summary>Records a change that cannot be reverted, which ends the history that came before it.</summary>
	/// <param name="description">
	/// What happened, such as "permanent delete"; the history says "Nothing to undo after" and this text when the list
	/// ends there.
	/// </param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// Both lists are emptied and the saved point is lost, because an undo of an older entry
	/// would act on a state that is gone. A spanning entry leaves every history it was on. The children of an open
	/// group that touch this history are dropped with the entries, including a child that touches
	/// other histories too, and the other children stay.
	/// </remarks>
	public void RecordBarrier(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		Tracker.Submit([this], changes => BarrierLocked(description, changes));
	}

	/// <summary>
	/// Forgets every entry and any barrier, as a host does when it closes the folder or replaces the level
	/// that the history belongs to.
	/// </summary>
	public void Clear() => Tracker.Submit([this], ClearLocked);

	/// <summary>
	/// Forgets the entries that sit on this history alone and keeps the spanning ones, as a host does when the last
	/// view of a document closes.
	/// </summary>
	/// <remarks>
	/// The entries of the undo list and the redo list that no other history shares are disposed.
	/// The document keeps its state, so a history that is at its saved point stays there, and any other history
	/// loses the point, because the states between the entries that stay are gone. The newest entry is sealed.
	/// </remarks>
	public void ClearOwnEntries() => Tracker.Submit([this], ClearOwnLocked);

	/// <summary>Records the current state as the one that the file holds.</summary>
	/// <remarks>
	/// The newest entry is sealed, so nothing merges into the entry that the file holds.
	/// </remarks>
	public void MarkSaved()
	{
		Tracker.Submit(
			[this],

			changes =>
			{
				_saved = CurrentRevision;
				CanMerge = false;
				Tracker.NoteSaveLocked(this);
				changes.MarkChanged(this);
			}
		);
	}

	/// <summary>Forgets the saved point, as a host does for a document that has no file yet.</summary>
	public void MarkUnsaved()
	{
		Tracker.Submit(
			[this],

			changes =>
			{
				_saved = null;
				changes.MarkChanged(this);
			}
		);
	}

	/// <summary>
	/// Extends the newest entry over a change that continued it, so the change adds no step of its own.
	/// </summary>
	/// <param name="entry">
	/// The entry that the change continued: the newest entry of this history, the last child of the newest group
	/// that holds this history alone, or the last child of the group that the change is recorded into.
	/// </param>
	/// <param name="group">
	/// The group that the change is recorded into, as for <see cref="Record"/>, or <see langword="null"/> for the group
	/// that the calling flow has open. A closed group holds nothing, so the call then looks at the newest step
	/// of the history.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the entry now covers the change; <see langword="false"/> when the history left
	/// everything as it was and the caller records the change as an entry of its own.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> belongs to another tracker.</exception>
	/// <remarks>
	/// <para>
	/// It is the amendment that <see cref="IUndoEntry.TryMerge"/> makes for a plain entry,
	/// or for one that cannot merge because its group closed. The caller extends the entry over the change
	/// only when the call returns <see langword="true"/>, because a declined entry must stay as it was.
	/// </para>
	/// <para>
	/// A call made while an undo or a redo runs in the calling flow returns <see langword="false"/>,
	/// because the change belongs to the running entry. Otherwise, an open group that holds a child for this history
	/// answers before every other check: <see langword="true"/> when the entry is the last child for this history,
	/// and <see langword="false"/> otherwise, because the group has no revision yet and commits the entry
	/// with the state after the change. Without such a group, the call declines in these cases:
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The history sits at its saved point, because the save sealed the newest entry and the saved state stays
	/// one undo away.
	/// </description>
	/// </item>
	/// <item><description>The redo list holds an entry.</description></item>
	/// <item>
	/// <description>The history is removed, or its <see cref="UndoHistoryOptions.MaxDepth"/> is <c>0</c>.</description>
	/// </item>
	/// <item><description>A run holds the history, or a record that waits for a run does.</description></item>
	/// <item>
	/// <description>The newest entry spans several histories, or is not <paramref name="entry"/>.</description>
	/// </item>
	/// </list>
	/// </remarks>
	public bool TryAmendNewest(IUndoEntry entry, UndoGroup? group = null)
	{
		ArgumentNullException.ThrowIfNull(entry);
		return Tracker.TryAmend(this, entry, group);
	}

	/// <summary>Reverts the newest entry, or the newest spanning entry across every history it sits on.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <remarks>
	/// <para>
	/// A spanning entry runs only when it is the newest
	/// entry of every history it spans. Otherwise, the result is <see cref="UndoOutcome.Refused"/>
	/// and names the entries above it, and the host chooses between <see cref="UndoHereOnlyAsync"/>,
	/// <see cref="DiscardNewest"/> and undoing those entries first.
	/// </para>
	/// <para>
	/// A call from inside a run that holds this history, such as one that its entry or its check makes, or that a
	/// handler of an event raised by the entry makes, is refused at once with <see cref="UndoOutcome.Refused"/> and no
	/// entry runs, because it would wait for the lane of the run that waits for it. So is a call for a history whose
	/// next entry spans a history that such a run holds, and a call from inside a run that such a run started. The
	/// refusal comes before the token is looked at, so a canceled token does not turn it into
	/// <see cref="UndoOutcome.Canceled"/>. A call that the run starts and does not await is refused too, and is not
	/// queued: a flow that does not carry the run, such as one that started under
	/// <see cref="ExecutionContext.SuppressFlow"/>, queues behind the run instead.
	/// </para>
	/// </remarks>
	public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default) =>
		Tracker.RunAsync(history: this, redo: false, hereOnly: false, author: null, cancellationToken);

	/// <summary>Does the newest undone entry again.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <remarks>
	/// <para>
	/// A spanning entry redoes only when it is the newest redo entry of every history it spans.
	/// </para>
	/// <para>
	/// A call from inside a run that holds this history, or whose next redo entry spans a history that such a run
	/// holds, is refused at once, before the token is looked at, as <see cref="UndoAsync"/> describes.
	/// </para>
	/// </remarks>
	public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default) =>
		Tracker.RunAsync(history: this, redo: true, hereOnly: false, author: null, cancellationToken);

	/// <summary>
	/// Reverts the newest entry, as <see cref="UndoAsync"/> does, only when one author made it, so a host can let an
	/// actor undo its own steps and never a step of another.
	/// </summary>
	/// <param name="author">
	/// The author that the newest entry must have, as <see cref="IUndoEntry.Author"/> describes, compared as an ordinal
	/// string.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>
	/// What the call did: <see cref="UndoOutcome.NotByAuthor"/> when the newest entry has another author or none,
	/// otherwise what <see cref="UndoAsync"/> returns. It never throws for a token that was canceled.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="author"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The author is checked under the lock that every record takes, and the run then holds the history, so a step
	/// that another flow records at the same time either lands first and is refused, or waits until the undo ended.
	/// A host undoes the steps of one actor by calling it until the outcome is no longer
	/// <see cref="UndoOutcome.Applied"/>.
	/// </remarks>
	public ValueTask<UndoResult> UndoIfAuthorAsync(string author, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(author);
		return Tracker.RunAsync(history: this, redo: false, hereOnly: false, author, cancellationToken);
	}

	/// <summary>
	/// Does the newest undone entry again, as <see cref="RedoAsync"/> does, only when one author made it.
	/// </summary>
	/// <param name="author">
	/// The author that the newest redo entry must have, as <see cref="IUndoEntry.Author"/> describes, compared as an
	/// ordinal string.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	/// <returns>
	/// What the call did: <see cref="UndoOutcome.NotByAuthor"/> when the newest redo entry has another author or none,
	/// otherwise what <see cref="RedoAsync"/> returns. It never throws for a token that was canceled.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="author"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	public ValueTask<UndoResult> RedoIfAuthorAsync(string author, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(author);
		return Tracker.RunAsync(history: this, redo: true, hereOnly: false, author, cancellationToken);
	}

	/// <summary>
	/// Undoes the part of the newest entry that belongs to this history and leaves the rest to the other histories.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>What the call did.</returns>
	/// <remarks>
	/// <para>
	/// It is available for a group in which no child ties this history to another history. The other children
	/// stay as an entry of each other history, below the entries that blocked them, and a child that touches
	/// several histories keeps them together. A group that ties this history to another through a child is refused,
	/// and so is any other spanning entry, because its change cannot be cut.
	/// </para>
	/// <para>
	/// A call from inside a run that holds this history, or whose next entry spans a history that such a run holds,
	/// is refused at once, before the token is looked at, as <see cref="UndoAsync"/> describes.
	/// </para>
	/// </remarks>
	public ValueTask<UndoResult> UndoHereOnlyAsync(CancellationToken cancellationToken = default) =>
		Tracker.RunAsync(history: this, redo: false, hereOnly: true, author: null, cancellationToken);

	/// <summary>
	/// Drops the newest entry from every history it spans without running it, and records a described barrier
	/// in each of them.
	/// </summary>
	/// <param name="description">What the host did, which the lists show when they end there.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The entries older than it are cleared too, because they were made for the state it changed.
	/// The entries above it stay, and the redo list stays. The call does nothing when the undo list is empty.
	/// </remarks>
	public void DiscardNewest(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		UndoHistory[] affected = Tracker.HistoriesOfNewest(this);

		Tracker.Submit(affected, changes => DiscardNewestLocked(description, changes));
	}

	/// <summary>
	/// Counts the newest entries of the undo list, in a row, that one author made, so a host can undo the steps of one
	/// actor and no step of another.
	/// </summary>
	/// <param name="author">
	/// The author to count, as <see cref="IUndoEntry.Author"/> describes, compared as an ordinal string.
	/// </param>
	/// <returns>
	/// The number of entries from the newest down to the first one of another author or of none; <c>0</c> when
	/// the newest entry is not by <paramref name="author"/> or the list is empty.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="author"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The count is read at one moment, and a record from another flow can land between the count and an undo, so a
	/// host that must never undo a step of another author undoes with <see cref="UndoIfAuthorAsync"/>, which checks
	/// each step as it runs.
	/// </remarks>
	public int CountNewestUndoStepsBy(string author)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(author);

		lock (Gate)
		{
			int count = 0;

			for (int index = _undo.Count - 1; index >= 0 && string.Equals(_undo[index].Author, author, StringComparison.Ordinal); index--)
				count++;

			return count;
		}
	}

	internal UndoNode? NewestLocked(bool redo)
	{
		List<UndoNode> list = redo ? _redo : _undo;
		return list.Count > 0 ? list[^1] : null;
	}

	internal List<UndoNode> ListLocked(bool redo) => redo ? _redo : _undo;

	internal void SetKeyLocked(object key) => Volatile.Write(ref _key, key);

	internal void AddUndoLocked(UndoNode node, UndoChangeSet changes)
	{
		_undo.Add(node);
		CurrentRevision = node.After;
		changes.MarkChanged(this);
	}

	/// <summary>
	/// Moves the newest node to a new revision when it holds the entry, as a merge does, and leaves the saved point
	/// where it was.
	/// </summary>
	internal bool TryAmendNewestLocked(IUndoEntry entry, UndoChangeSet changes)
	{
		// The save sealed the newest entry, so a change after it stays a step of its own and the saved state stays one undo away.
		if (_redo.Count > 0 || _saved == CurrentRevision || NewestLocked(redo: false) is not { IsSpanning: false } newest)
			return false;

		if (newest.Entry is UndoGroupEntry group ? !group.EndsWith(entry) : !ReferenceEquals(newest.Entry, entry))
			return false;

		newest.After = Tracker.NextRevisionLocked();
		newest.Bytes = newest.Entry.EstimatedBytes;

		CurrentRevision = newest.After;

		changes.MarkChanged(this);
		EvictLocked(changes);

		return true;
	}

	internal void RemoveNodeLocked(UndoNode node, UndoChangeSet changes)
	{
		// An entry that leaves the oldest end without running ends the list at a loss that the barrier did not cause.
		if (_undo.Count > 0 && ReferenceEquals(_undo[0], node))
			_barrierDescription = null;

		if (!_undo.Remove(node))
			_ = _redo.Remove(node);

		changes.MarkChanged(this);
	}

	/// <summary>Forgets the saved point, because the file holds a state that no revision names.</summary>
	internal void ForgetSavedLocked(UndoChangeSet changes)
	{
		_saved = null;
		changes.MarkChanged(this);
	}

	internal void ClearRedoLocked(UndoChangeSet changes)
	{
		foreach (UndoNode node in _redo.ToArray())
			node.RemoveEverywhereLocked(changes);
	}

	/// <summary>
	/// Drops the oldest entries beyond the depth and the byte budget, from every history they sit on.
	/// </summary>
	internal void EvictLocked(UndoChangeSet changes)
	{
		while (_undo.Count > Options.MaxDepth)
			_undo[0].RemoveEverywhereLocked(changes);

		if (Options.MaxEstimatedBytes is not { } budget)
			return;

		long total = _undo.Sum(node => node.Bytes);

		while (_undo.Count > 1 && total > budget)
		{
			total -= _undo[0].Bytes;
			_undo[0].RemoveEverywhereLocked(changes);
		}
	}

	internal void BarrierLocked(string description, UndoChangeSet changes)
	{
		EmptyLocked(changes, $"a history ended at {description}");

		_barrierDescription = description;

		CurrentRevision = Tracker.NextRevisionLocked();
		_saved = null;
	}

	internal void ClearLocked(UndoChangeSet changes)
	{
		EmptyLocked(changes, "a history was cleared");
		_barrierDescription = null;
	}

	// Each handler is contained on its own, so one that throws neither reaches the caller whose change raised the event nor hides it from the next
	// handler. A history has no reporter of its own, so the fault goes to the one of its tracker.
	internal void RaiseChanged()
	{
		if (Changed is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, EventArgs.Empty), Tracker.ReportFault);
		}
	}

	private void ClearOwnLocked(UndoChangeSet changes)
	{
		foreach (UndoNode node in _undo.Concat(_redo).Where(node => !node.IsSpanning).ToArray())
			node.RemoveEverywhereLocked(changes);

		CanMerge = false;

		// The document keeps its state, so the revision stays, and the saved point survives only while the history is at it.
		if (_saved != CurrentRevision)
			_saved = null;

		changes.MarkChanged(this);
	}

	private void EmptyLocked(UndoChangeSet changes, string cause)
	{
		foreach (UndoNode node in _undo.Concat(_redo).ToArray())
			node.RemoveEverywhereLocked(changes);

		Tracker.DropGroupChildrenLocked(this, cause, changes);

		CanMerge = false;
		changes.MarkChanged(this);
	}

	private void DiscardNewestLocked(string description, UndoChangeSet changes)
	{
		if (NewestLocked(redo: false) is not { } newest)
			return;

		// The entries below the newest are read for every history first, because removing a spanning entry changes the lists that come next.
		List<UndoNode> doomed = [];

		foreach (UndoHistory history in newest.Histories)
			doomed.AddRange(history._undo.TakeWhile(node => node != newest));

		doomed.Add(newest);

		foreach (UndoNode node in doomed)
			node.RemoveEverywhereLocked(changes);

		foreach (UndoHistory history in newest.Histories)
		{
			history._barrierDescription = description;
			history.CanMerge = false;

			changes.MarkChanged(history);
		}
	}
}
