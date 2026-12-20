using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The keyed set of histories of one application, which opens the groups and holds the history that has the focus.
/// </summary>
/// <remarks>
/// <para>
/// A host creates a history per context and keys it by something it already has, such as a <c>DocumentUri</c>,
/// a tree or a level. The tracker holds the histories so that a spanning entry can find its members,
/// and it owns the lock that every list of its histories shares, so a change that touches several histories is one step
/// for a reader.
/// </para>
/// <para>
/// Groups are ambient: a group covers the entries recorded in the async flow of the caller
/// that opened it, as <see cref="BeginGroup(string)"/> describes.
/// </para>
/// </remarks>
public sealed class UndoTracker
{
	private readonly Dictionary<object, UndoHistory> _histories;
	private readonly List<UndoGroup> _collecting = [];
	private readonly List<UndoDeferredOperation> _deferred = [];
	private readonly AsyncLocal<UndoGroup?> _ambientGroup = new();
	private readonly AsyncLocal<UndoRunner?> _currentRun = new();
	private readonly Action<Exception>? _reportFault;

	private UndoHistory? _active;

	private long _revision;
	private long _sequence;

	/// <param name="options">
	/// The comparer of the history keys; <see cref="UndoTrackerOptions.Default"/> when <see langword="null"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of an entry whose disposal or merge threw, and of a handler of
	/// <see cref="RunCompleted"/>, <see cref="ActiveHistoryChanged"/> or <see cref="UndoHistory.Changed"/> that threw,
	/// on the thread that ran it; the tracker contains the fault and goes on. A <see langword="null"/> action drops
	/// the fault. An action that itself throws is not contained, so its exception reaches the caller of the operation
	/// that raised the fault.
	/// </param>
	public UndoTracker(UndoTrackerOptions? options = null, Action<Exception>? reportFault = null)
	{
		_histories = new Dictionary<object, UndoHistory>((options ?? UndoTrackerOptions.Default).KeyComparer);
		_reportFault = reportFault;
	}

	/// <summary>
	/// Raised after the history that has the focus changed, which includes the removal of that history.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread that set <see cref="ActiveHistory"/> or called <see cref="RemoveHistory"/>, and on the
	/// thread that finishes the run when a run on the history delays the removal. A handler that throws is contained and
	/// reported to <c>reportFault</c> of the constructor, and the handlers after it still run.
	/// </remarks>
	public event EventHandler? ActiveHistoryChanged;

	/// <summary>
	/// Raised for every undo and redo that ends, with its result, so a host hears of a refusal that no command
	/// run reports.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread that finished the run, after the lists changed and the lock was released. A handler
	/// that throws is contained and reported to <c>reportFault</c> of the constructor, so it neither reaches the caller of
	/// the undo or the redo nor keeps the handlers after it from running.
	/// </remarks>
	public event EventHandler<RunCompletedEventArgs>? RunCompleted;

	/// <summary>The history that the focus selects, which the host sets, or <see langword="null"/> for none.</summary>
	/// <exception cref="ArgumentException">The history belongs to another tracker or was removed.</exception>
	public UndoHistory? ActiveHistory
	{
		get
		{
			lock (Gate)
				return _active;
		}
		set
		{
			lock (Gate)
			{
				if (value is not null && (value.Tracker != this || value.IsRemoved))
					throw new ArgumentException("The history belongs to another tracker or was removed.", nameof(value));

				if (ReferenceEquals(_active, value))
					return;

				_active = value;
			}

			RaiseActiveHistoryChanged();
		}
	}

	/// <summary>
	/// The entry that the undo or redo of the calling async flow moves, or <see langword="null"/> outside such a flow.
	/// </summary>
	/// <remarks>
	/// A recorder that sees a change while a run is in flight asks it, because a change that the run
	/// makes belongs to the running entry and is no step of its own. For a group, it is the child that is running.
	/// A flow that the run forked answers <see langword="null"/> once the run ended.
	/// </remarks>
	public IUndoEntry? RunningEntry => ActiveRun?.CurrentEntry;

	internal object Gate { get; } = new();

	internal UndoRunner? CurrentRun => ActiveRun;

	/// <summary>Creates the history of one context.</summary>
	/// <param name="key">What the host knows the context by, compared with the comparer of the options.</param>
	/// <param name="options">
	/// The options of the history; <see cref="UndoHistoryOptions.Default"/> when <see langword="null"/>.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// A history exists under the key, so a caller that may find it calls <see cref="GetOrCreateHistory"/>.
	/// </exception>
	public UndoHistory CreateHistory(object key, UndoHistoryOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(key);

		lock (Gate)
		{
			if (_histories.ContainsKey(key))
				throw new ArgumentException($"A history exists under the key '{key}'.", nameof(key));

			return AddHistoryLocked(key, options);
		}
	}

	/// <summary>Finds the history under a key, or creates it.</summary>
	/// <param name="key">What the host knows the context by.</param>
	/// <param name="options">The options of a history that is created; the options of one that exists are kept.</param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public UndoHistory GetOrCreateHistory(object key, UndoHistoryOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(key);

		lock (Gate)
			return _histories.TryGetValue(key, out UndoHistory? existing) ? existing : AddHistoryLocked(key, options);
	}

	/// <summary>Finds the history under a key.</summary>
	/// <param name="key">What the host knows the context by.</param>
	/// <param name="history">The history, or <see langword="null"/> when none exists.</param>
	/// <returns>
	/// <see langword="true"/> when a history exists under the key; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public bool TryGetHistory(object key, [NotNullWhen(true)] out UndoHistory? history)
	{
		ArgumentNullException.ThrowIfNull(key);

		lock (Gate)
			return _histories.TryGetValue(key, out history);
	}

	/// <summary>Moves a history to a new key, as a document does when it is renamed.</summary>
	/// <param name="oldKey">The key the history is under.</param>
	/// <param name="newKey">The key it takes.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldKey"/> or <paramref name="newKey"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// No history exists under <paramref name="oldKey"/>, or another one is under <paramref name="newKey"/>.
	/// </exception>
	/// <remarks>
	/// A host that overwrote a file removes the history of the overwritten file first.
	/// </remarks>
	public void Rekey(object oldKey, object newKey)
	{
		ArgumentNullException.ThrowIfNull(oldKey);
		ArgumentNullException.ThrowIfNull(newKey);

		lock (Gate)
		{
			if (!_histories.TryGetValue(oldKey, out UndoHistory? history))
				throw new ArgumentException($"No history exists under the key '{oldKey}'.", nameof(oldKey));

			if (_histories.TryGetValue(newKey, out UndoHistory? other) && !ReferenceEquals(other, history))
				throw new ArgumentException($"A history exists under the key '{newKey}'.", nameof(newKey));

			_ = _histories.Remove(oldKey);
			_histories[newKey] = history;
			history.SetKeyLocked(newKey);
		}
	}

	/// <summary>
	/// Removes the history under a key and disposes its entries; a spanning entry leaves every history it was on.
	/// </summary>
	/// <param name="key">What the host knows the context by.</param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call does nothing when no history exists under the key. A removal while a run is in flight on the history
	/// happens when that run ends, and the call returns without waiting for it.
	/// </remarks>
	public void RemoveHistory(object key)
	{
		ArgumentNullException.ThrowIfNull(key);

		UndoHistory? history;

		lock (Gate)
		{
			if (!_histories.TryGetValue(key, out history))
				return;
		}

		Submit(
			[history],

			changes =>
			{
				if (history.IsRemoved)
					return;

				history.IsRemoved = true;
				_ = _histories.Remove(history.Key);

				history.ClearLocked(changes);

				if (ReferenceEquals(_active, history))
				{
					_active = null;
					changes.After(RaiseActiveHistoryChanged);
				}
			}
		);
	}

	/// <summary>
	/// Forgets every entry and any barrier of every history, as a host does when it closes the folder
	/// that the histories belong to.
	/// </summary>
	public void Clear()
	{
		UndoHistory[] all;

		lock (Gate)
			all = [.. _histories.Values];

		Submit(all, changes => Array.ForEach(all, history => history.ClearLocked(changes)));
	}

	/// <summary>Opens a group for the async flow of the caller.</summary>
	/// <param name="description">
	/// The name of the step, such as "Rename symbol", which a host shows as "Undo Rename symbol".
	/// </param>
	/// <returns>
	/// The group, which commits as one step when it is disposed; or a handle that does nothing when a group is open
	/// in this flow already.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A group that opens while an undo or a redo runs in the same flow adds no step, because what a playback records
	/// belongs to the running entry.
	/// </para>
	/// <para>
	/// The group is ambient: it joins the entries recorded in the async flow of the caller. That value reaches
	/// work that a dispatcher runs after a post, and it misses work that was queued before the group opened,
	/// code that suppressed the flow of the execution context, and input that a nested dispatcher frame handles.
	/// A recorder that can be in one of these cases takes the group from the code that started the work and passes
	/// it to <see cref="UndoHistory.Record"/> or, for an entry over several histories, to
	/// <see cref="RecordSpanning(IUndoEntry, IReadOnlyList{UndoHistory}, UndoGroup)"/>.
	/// </para>
	/// </remarks>
	public UndoGroup BeginGroup(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		return BeginGroupCore(description, author: null);
	}

	/// <summary>
	/// Opens a group for the async flow of the caller, as <see cref="BeginGroup(string)"/> does, for a step whose
	/// author the host tracks.
	/// </summary>
	/// <param name="description">
	/// The name of the step, such as "Rename symbol", which a host shows as "Undo Rename symbol".
	/// </param>
	/// <param name="author">
	/// Who makes the step, as <see cref="IUndoEntry.Author"/> describes, such as <c>"user"</c> (an example).
	/// </param>
	/// <returns>
	/// The group, which commits as one step when it is disposed; or a handle that does nothing when a group is open
	/// in this flow already.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> or <paramref name="author"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// A nested call joins the open group and keeps its author, as it keeps its description.
	/// </remarks>
	public UndoGroup BeginGroup(string description, string author)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentException.ThrowIfNullOrWhiteSpace(author);

		return BeginGroupCore(description, author);
	}

	/// <summary>
	/// Records one entry on the lists of several histories, which undoes and redoes only when it is the newest entry
	/// of each.
	/// </summary>
	/// <param name="entry">The change; it cannot be cut into one part for each history.</param>
	/// <param name="histories">The histories that the change touches, which belong to this tracker.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="entry"/> or <paramref name="histories"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="histories"/> is empty or holds a history of another tracker.
	/// </exception>
	/// <remarks>
	/// A group that touches several histories makes the same entry from its children, and an entry recorded
	/// here while a group is open in the flow joins that group as one child over these histories, which the group keeps
	/// together when it is cut. A history with a <see cref="UndoHistoryOptions.MaxDepth"/> of zero takes no part in it.
	/// A recorder that the ambient group does not reach passes its group to
	/// <see cref="RecordSpanning(IUndoEntry, IReadOnlyList{UndoHistory}, UndoGroup)"/>.
	/// </remarks>
	public void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentNullException.ThrowIfNull(histories);

		RecordSpanningCore(entry, histories, group: null);
	}

	/// <summary>
	/// Records one entry on the lists of several histories, as the overload without a group does, into a group that
	/// the caller names.
	/// </summary>
	/// <param name="entry">The change; it cannot be cut into one part for each history.</param>
	/// <param name="histories">The histories that the change touches, which belong to this tracker.</param>
	/// <param name="group">
	/// The group to join, which the code that started the work took from <see cref="BeginGroup(string)"/>.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="entry"/>, <paramref name="histories"/> or <paramref name="group"/> is
	/// <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="histories"/> is empty or holds a history of another tracker, or <paramref name="group"/>
	/// belongs to another tracker.
	/// </exception>
	/// <remarks>
	/// A recorder that the ambient group does not reach, such as a timer that started before the group opened,
	/// names the group here, as it does for <see cref="UndoHistory.Record"/>. A closed group collects nothing, so the
	/// entry is then recorded on its own, and a call made while an undo or a redo runs in the same async flow records
	/// nothing.
	/// </remarks>
	public void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories, UndoGroup group)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentNullException.ThrowIfNull(histories);
		ArgumentNullException.ThrowIfNull(group);

		RecordSpanningCore(entry, histories, group);
	}

	internal void Record(UndoHistory history, IUndoEntry entry, UndoGroup? group)
	{
		if (group is not null && group.Tracker != this)
			throw new ArgumentException("The group belongs to another tracker.", nameof(group));

		if (ActiveRun is not null)
		{
			DisposeEntry(entry, history.Options.Dispatcher);
			return;
		}

		lock (Gate)
		{
			UndoGroup? target = group?.Root ?? OpenAmbientLocked()?.Root;

			if (target is { IsClosed: false })
			{
				AddChildLocked(target, [history], entry);
				return;
			}
		}

		Submit([history], changes => RecordLocked(history, entry, changes));
	}

	internal bool TryAmend(UndoHistory history, IUndoEntry entry, UndoGroup? group)
	{
		if (group is not null && group.Tracker != this)
			throw new ArgumentException("The group belongs to another tracker.", nameof(group));

		// A change that a run of this flow makes belongs to the running entry, so it extends nothing.
		if (ActiveRun is not null)
			return false;

		UndoChangeSet changes = new();

		lock (Gate)
		{
			// An entry that an open group collected has no revision yet, so the change joins it when the group commits.
			if ((group?.Root ?? OpenAmbientLocked()?.Root) is { IsClosed: false } open)
			{
				int newest = open.Children.FindLastIndex(child => child.Histories.Contains(history));

				// A group that holds nothing of this history leaves its newest committed step as it is, and the group commits later with a newer revision.
				if (newest >= 0)
					return ReferenceEquals(open.Children[newest].Entry, entry);
			}

			// A removed history and a history with no depth hold no step, so the amend finds nothing to extend there.
			if (IsHeldLocked([history]) || !history.TryAmendNewestLocked(entry, changes))
				return false;
		}

		changes.Complete(this);
		return true;
	}

	internal void CloseGroup(UndoGroup group)
	{
		UndoHistory[] touched;

		lock (Gate)
		{
			if (group.IsClosed)
				return;

			group.MarkClosed();

			if (ReferenceEquals(_ambientGroup.Value, group))
				_ambientGroup.Value = null;

			touched = HistoriesOfLocked(group);
		}

		Submit(touched, changes => CommitGroupLocked(group, changes));
	}

	internal async ValueTask<UndoResult> RevertGroupAsync(UndoGroup group, CancellationToken cancellationToken)
	{
		UndoHistory[] touched;

		lock (Gate)
		{
			if (group.IsClosed)
				throw new InvalidOperationException($"The group '{group.Description}' was committed or reverted already.");

			group.MarkClosed();

			if (ReferenceEquals(_ambientGroup.Value, group))
				_ambientGroup.Value = null;

			// The group stays among the collecting ones until the revert holds its histories, so a barrier that lands meanwhile still drops its
			// entries; this copy only chooses the lanes, and a closed group never grows past it.
			touched = HistoriesOfLocked(group);

			if (touched.Length == 0)
			{
				_ = _collecting.Remove(group);

				return group.DropCause is null
					? new UndoResult(UndoOutcome.NothingToApply, group.Description, "The group collected no entry.") { Author = group.Author }
					: group.Incomplete(anyTakenBack: false);
			}
		}

		UndoResult result;

		// What a playback records belongs to the running entry, so the group of a run reverts nothing of its own.
		if (group.IsBoundToRun)
		{
			result = KeepGroup(group, touched, UndoOutcome.Refused, "The group opened inside an undo or a redo, whose entry owns what it recorded.");
		}
		else if (cancellationToken.IsCancellationRequested)
		{
			result = KeepGroup(group, touched, UndoOutcome.Canceled, "The operation was canceled.");
		}
		else
		{
			UndoChangeSet changes = new();
			UndoRunner runner = new(tracker: this, touched[0], redo: false, hereOnly: false, author: null, changes, outer: RawRun?.FirstLiveRun());

			(result, UndoGroupEntry? reverted) = await runner.RevertAsync(group, touched).ConfigureAwait(true);

			changes.Complete(this);

			// An entry that ran its undo is gone from the group and from every list, so it is disposed here.
			reverted?.Dispose();
		}

		if (result.Outcome is not (UndoOutcome.Refused or UndoOutcome.Canceled))
			return result;

		string? cause;

		lock (Gate)
			cause = group.DropCause;

		// The group keeps what it still holds, but a barrier or a clear already dropped the rest, which no step can undo. A drop that the run
		// flushed as it ended can have taken every entry, so the message claims no part that stays undoable.
		if (cause is null)
			return result;

		string dropped = $"Some or all of \"{group.Description}\" stays in the document with no step to undo, because {cause}.";
		return result with { Message = result.Message is { } message ? $"{message} {dropped}" : dropped };
	}

	/// <summary>
	/// Commits a group that a revert closed without running its entries, as its disposal would, so the user can still
	/// undo what it holds.
	/// </summary>
	/// <remarks>
	/// The commit waits for the runs on the histories, a revert that holds them included, and the group keeps collecting
	/// until then, so a barrier that lands first drops its entries as it drops those of an open group.
	/// </remarks>
	internal UndoResult KeepGroup(UndoGroup group, UndoHistory[] histories, UndoOutcome outcome, string? message)
	{
		Submit(histories, changes => CommitGroupLocked(group, changes));
		return new UndoResult(outcome, group.Description, message) { Author = group.Author };
	}

	/// <summary>Takes the entries out of a group that a revert closed, so no barrier drops them any more.</summary>
	internal void DetachGroupLocked(UndoGroup group)
	{
		_ = _collecting.Remove(group);
		group.Children.Clear();
	}

	/// <summary>Whether a change that waits for a run touches one of the histories, so it lands on them later.</summary>
	internal bool HasDeferredLocked(IReadOnlyList<UndoHistory> histories) =>
		_deferred.Any(operation => operation.Histories.Any(histories.Contains));

	/// <summary>Applies a change of the lists now, or when the runs on the histories it touches have ended.</summary>
	internal void Submit(IReadOnlyList<UndoHistory> histories, Action<UndoChangeSet> operation)
	{
		UndoChangeSet changes = new();

		lock (Gate)
		{
			if (IsHeldLocked(histories))
			{
				_deferred.Add(new UndoDeferredOperation(histories, operation));
				return;
			}

			operation(changes);
		}

		changes.Complete(this);
	}

	/// <summary>
	/// Applies the changes that waited for runs, in the order they arrived, once the histories they touch are free.
	/// </summary>
	internal void FlushDeferredLocked(UndoChangeSet changes)
	{
		HashSet<UndoHistory> held = [];

		for (int index = 0; index < _deferred.Count; )
		{
			UndoDeferredOperation operation = _deferred[index];

			if (operation.Histories.Any(history => history.RunCount > 0 || held.Contains(history)))
			{
				held.UnionWith(operation.Histories);
				index++;

				continue;
			}

			_deferred.RemoveAt(index);

			// A change that faults belongs to the entry that caused it, so the others still apply and the run that flushes ends normally.
			_ = CallbackContainment.TryRun(() => operation.Apply(changes), ReportFault);
		}
	}

	internal long NextRevisionLocked() => ++_revision;

	/// <summary>
	/// The marker of the run of this async flow, which a flow forked inside the run keeps after the run ended.
	/// </summary>
	internal UndoRunner? RawRun => _currentRun.Value;

	internal void MarkRun(UndoRunner? run) => _currentRun.Value = run;

	internal UndoHistory[] HistoriesOfNewest(UndoHistory history)
	{
		lock (Gate)
			return history.NewestLocked(redo: false)?.Histories ?? [history];
	}

	/// <summary>
	/// Drops the entries that the open groups collected for a history, because a barrier or a clear ended it.
	/// </summary>
	/// <param name="history">The history that a barrier or a clear emptied.</param>
	/// <param name="cause">
	/// Why the history emptied, such as "a history was cleared", which completes the "because" of what the revert of a
	/// group that lost an entry here says.
	/// </param>
	/// <param name="changes">The changes of the barrier or the clear.</param>
	internal void DropGroupChildrenLocked(UndoHistory history, string cause, UndoChangeSet changes)
	{
		foreach (UndoGroup group in _collecting)
		{
			for (int index = group.Children.Count - 1; index >= 0; index--)
			{
				(UndoHistory[] childHistories, IUndoEntry entry) = group.Children[index];

				if (!childHistories.Contains(history))
					continue;

				group.Children.RemoveAt(index);
				changes.Dispose(entry, history);

				// The document keeps what the entry did, so a revert of the group can no longer take all of it back.
				group.DropCause ??= cause;
			}

			// The barrier moved the revision and lost the saved point of the history it emptied, and a dropped spanning entry leaves the group with
			// nothing of its other histories either, so a revert compares no revision there, forgets no saved point there, and a later entry starts
			// from the revision it finds.
			HashSet<UndoHistory> held = [.. group.Children.SelectMany(child => child.Histories)];

			foreach (UndoHistory left in group.StartRevisions.Keys.Where(key => !held.Contains(key)).ToArray())
				_ = group.StartRevisions.Remove(left);

			_ = group.SavedWhileCollecting.RemoveWhere(saved => !held.Contains(saved));
		}
	}

	/// <summary>Notes a save of a history in every open group that holds an entry of it.</summary>
	internal void NoteSaveLocked(UndoHistory history)
	{
		foreach (UndoGroup group in _collecting)
		{
			if (group.StartRevisions.ContainsKey(history))
				_ = group.SavedWhileCollecting.Add(history);
		}
	}

	private static void AddChildLocked(UndoGroup group, UndoHistory[] histories, IUndoEntry entry)
	{
		group.Children.Add((histories, entry));

		foreach (UndoHistory history in histories)
			_ = group.StartRevisions.TryAdd(history, history.CurrentRevision);
	}

	/// <summary>
	/// Disposes an entry on its dispatcher, containing a fault so that one entry never keeps
	/// the others from being disposed.
	/// </summary>
	internal void DisposeEntry(IUndoEntry entry, IUiDispatcher? fallback)
	{
		if (entry is not IDisposable disposable)
			return;

		IUiDispatcher? dispatcher = entry.Dispatcher ?? fallback;

		if (dispatcher is null || dispatcher.CheckAccess())
		{
			_ = CallbackContainment.TryRun(disposable.Dispose, ReportFault);
			return;
		}

		_ = CallbackContainment.TryRun(() => dispatcher.Post(() => CallbackContainment.TryRun(disposable.Dispose, ReportFault)), ReportFault);
	}

	internal bool TryMergeLocked(IUndoEntry newest, IUndoEntry newer) =>
		CallbackContainment.TryRun(() => newest.TryMerge(newer), ReportFault, out bool merged) && merged;

	internal async ValueTask<UndoResult> RunAsync(
		UndoHistory history,
		bool redo,
		bool hereOnly,
		string? author,
		CancellationToken cancellationToken
	)
	{
		UndoChangeSet changes = new();

		// A flow that an inner run left behind carries the marker of that run, so the run that started the inner one is the outer run while it lasts.
		UndoRunner runner = new(tracker: this, history, redo, hereOnly, author, changes, outer: RawRun?.FirstLiveRun());

		UndoResult result = await runner.RunAsync(cancellationToken).ConfigureAwait(true);

		changes.Complete(this);
		RaiseRunCompleted(new RunCompletedEventArgs(history, redo, result));

		return result;
	}

	private UndoHistory AddHistoryLocked(object key, UndoHistoryOptions? options)
	{
		UndoHistory history = new(tracker: this, key, options: options ?? UndoHistoryOptions.Default, sequence: ++_sequence);

		_histories[key] = history;
		return history;
	}

	private UndoGroup BeginGroupCore(string description, string? author)
	{
		lock (Gate)
		{
			if (OpenAmbientLocked() is { } open)
				return open.Join();

			UndoGroup group = new(this, description, author, isBoundToRun: ActiveRun is not null);

			_collecting.Add(group);
			_ambientGroup.Value = group;

			return group;
		}
	}

	/// <summary>
	/// The run that this async flow belongs to while it is in flight, or <see langword="null"/> once it ended.
	/// </summary>
	private UndoRunner? ActiveRun => _currentRun.Value is { IsEnded: false } run ? run : null;

	private UndoGroup? OpenAmbientLocked() => _ambientGroup.Value is { IsClosed: false } open && open.Tracker == this ? open : null;

	private bool IsHeldLocked(IReadOnlyList<UndoHistory> histories) => histories.Any(history => history.RunCount > 0) || HasDeferredLocked(histories);

	private void RecordSpanningCore(IUndoEntry entry, IReadOnlyList<UndoHistory> histories, UndoGroup? group)
	{
		if (histories.Count == 0)
			throw new ArgumentException("A spanning entry needs a history.", nameof(histories));

		UndoHistory[] distinct = [.. histories.Distinct().OrderBy(history => history.Sequence)];

		if (distinct.Any(history => history.Tracker != this))
			throw new ArgumentException("A history belongs to another tracker.", nameof(histories));

		if (group is not null && group.Tracker != this)
			throw new ArgumentException("The group belongs to another tracker.", nameof(group));

		if (ActiveRun is not null)
		{
			DisposeEntry(entry, distinct[0].Options.Dispatcher);
			return;
		}

		lock (Gate)
		{
			UndoGroup? target = group?.Root ?? OpenAmbientLocked()?.Root;

			if (target is { IsClosed: false })
			{
				AddChildLocked(target, distinct, entry);
				return;
			}
		}

		Submit(
			distinct,
			changes => CommitLocked(entry, description: entry.Description, author: entry.Author, histories: distinct, isGroup: false, changes)
		);
	}

	private void RecordLocked(UndoHistory history, IUndoEntry entry, UndoChangeSet changes)
	{
		if (history.IsRemoved || history.Options.MaxDepth == 0)
		{
			changes.Dispose(entry, history);
			return;
		}

		if (
			history.CanMerge
			&& history.NewestLocked(redo: false) is { IsGroup: false, IsSpanning: false } newest
			&& string.Equals(newest.Author, entry.Author, StringComparison.Ordinal)
			&& TryMergeLocked(newest.Entry, entry)
		)
		{
			newest.After = NextRevisionLocked();
			newest.Bytes = newest.Entry.EstimatedBytes;
			history.CurrentRevision = newest.After;

			changes.Dispose(entry, history);
			changes.MarkChanged(history);

			history.EvictLocked(changes);
			return;
		}

		CommitLocked(entry, description: entry.Description, author: entry.Author, histories: [history], isGroup: false, changes);
		history.CanMerge = true;
	}

	private void CommitGroupLocked(UndoGroup group, UndoChangeSet changes)
	{
		_ = _collecting.Remove(group);

		(UndoHistory[] Histories, IUndoEntry Entry)[] children = [.. group.Children];
		group.Children.Clear();

		List<(UndoHistory[] Histories, IUndoEntry Entry)> live = [];

		foreach ((UndoHistory[] childHistories, IUndoEntry entry) in children)
		{
			UndoHistory[] alive = [.. childHistories.Where(history => !history.IsRemoved && history.Options.MaxDepth > 0)];

			if (group.IsBoundToRun || alive.Length == 0)
				changes.Dispose(entry, childHistories[0]);
			else
				live.Add((alive, entry));
		}

		if (live.Count == 0)
			return;

		UndoHistory[] histories = [.. live.SelectMany(child => child.Histories).Distinct().OrderBy(history => history.Sequence)];
		UndoGroupEntry groupEntry = new(this, group.Description, group.Author, [.. live]);

		CommitLocked(entry: groupEntry, description: group.Description, author: group.Author, histories, isGroup: true, changes);

		// A save while the group collected named a revision without its entries, but the file holds them, so an undo of the step would read clean.
		foreach (UndoHistory history in histories.Where(group.SavedWhileCollecting.Contains))
			history.ForgetSavedLocked(changes);
	}

	private static UndoHistory[] HistoriesOfLocked(UndoGroup group) =>
		[.. group.Children.SelectMany(child => child.Histories).Distinct().OrderBy(history => history.Sequence)];

	/// <summary>
	/// Puts one new entry on the undo list of each history it touches, after it cleared their redo lists.
	/// </summary>
	private void CommitLocked(IUndoEntry entry, string description, string? author, UndoHistory[] histories, bool isGroup, UndoChangeSet changes)
	{
		UndoHistory[] live = [.. histories.Where(history => !history.IsRemoved && history.Options.MaxDepth > 0)];

		if (live.Length == 0)
		{
			changes.Dispose(entry, histories[0]);
			return;
		}

		foreach (UndoHistory history in live)
			history.ClearRedoLocked(changes);

		UndoNode node = new(
			entry,
			description,
			author,
			histories: live,
			before: [.. live.Select(history => history.CurrentRevision)],
			after: NextRevisionLocked(),
			isGroup
		);

		foreach (UndoHistory history in live)
		{
			history.AddUndoLocked(node, changes);
			history.CanMerge = false;
		}

		foreach (UndoHistory history in live)
			history.EvictLocked(changes);
	}

	internal void ReportFault(Exception exception) => _reportFault?.Invoke(exception);

	// Each handler is contained on its own, so one that throws neither reaches the caller of the operation, which changed its state before the
	// event, nor hides the event from the handlers after it.
	private void RaiseActiveHistoryChanged()
	{
		if (ActiveHistoryChanged is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, EventArgs.Empty), ReportFault);
		}
	}

	private void RaiseRunCompleted(RunCompletedEventArgs args)
	{
		if (RunCompleted is not { } subscribers)
			return;

		foreach (Delegate subscriber in subscribers.GetInvocationList())
		{
			var handler = (EventHandler<RunCompletedEventArgs>)subscriber;
			_ = CallbackContainment.TryRun(() => handler(this, args), ReportFault);
		}
	}
}
