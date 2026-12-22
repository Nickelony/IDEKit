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
	private readonly List<UndoDeferredOperation> _deferred = [];
	private readonly AsyncLocal<UndoGroup?> _ambientGroup = new();
	private readonly AsyncLocal<UndoRunner?> _currentRun = new();
	private readonly Action<Exception>? _reportFault;

	private UndoHistory? _active;

	private long _sequence;

	/// <param name="options">
	/// The comparer of the history keys; <see cref="UndoTrackerOptions.Default"/> when <see langword="null"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of an entry whose disposal or merge threw, and of a handler of
	/// <see cref="RunCompleted"/>, <see cref="ActiveHistoryChanged"/>, <see cref="UndoHistory.Changed"/>,
	/// <see cref="UndoHistory.StepChanged"/> or <see cref="UndoAuthorHistory.Changed"/> that threw, on the thread that ran
	/// it; the tracker contains the fault and goes on. A <see langword="null"/> action drops the fault. An action that
	/// itself throws is not contained, so its exception reaches the caller of the operation that raised the fault.
	/// </param>
	public UndoTracker(UndoTrackerOptions? options = null, Action<Exception>? reportFault = null)
	{
		_histories = new Dictionary<object, UndoHistory>((options ?? UndoTrackerOptions.Default).KeyComparer);
		_reportFault = reportFault;

		Timeline = new UndoTimeline(ReportFault);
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
	/// the undo or the redo nor keeps the handlers after it from running. It tells about calls, and
	/// <see cref="UndoHistory.StepChanged"/> tells about steps.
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
				if (value is not null && (value.Tracker != this || value.List.IsRemoved))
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

	/// <summary>The rules of the lists of every history, which <see cref="Gate"/> guards.</summary>
	internal UndoTimeline Timeline { get; }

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
	/// Removes the history under a key and disposes its entries; a spanning step leaves every history it was on.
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
				if (history.List.IsRemoved)
					return;

				history.List.IsRemoved = true;
				_ = _histories.Remove(history.Key);

				Timeline.Clear(history.List, changes);

				if (ReferenceEquals(_active, history))
				{
					_active = null;
					changes.After(RaiseActiveHistoryChanged);
				}
			}
		);
	}

	/// <summary>
	/// Forgets every step and any barrier of every history, as a host does when it closes the folder
	/// that the histories belong to.
	/// </summary>
	public void Clear()
	{
		UndoHistory[] all;

		lock (Gate)
			all = [.. _histories.Values];

		Submit(all, changes => Array.ForEach(all, history => Timeline.Clear(history.List, changes)));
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
	/// <para>
	/// An open group holds the places that its entries changed: an undo or a redo there from outside the group is refused
	/// until it closes. A host with several authors takes the places before the first change with
	/// <see cref="UndoHistory.BeginGroup(string, string, UndoPlaces, out UndoStep)"/>.
	/// </para>
	/// </remarks>
	public UndoGroup BeginGroup(string description)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);

		lock (Gate)
			return BeginGroupLocked(description, author: null);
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

		lock (Gate)
			return BeginGroupLocked(description, author);
	}

	/// <summary>
	/// Records one entry on the lists of several histories, which undoes and redoes only when nothing is in its way in any
	/// of them.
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
	/// The entry never merges, also when it names one history only. A recorder that the ambient group does not reach passes
	/// its group to <see cref="RecordSpanning(IUndoEntry, IReadOnlyList{UndoHistory}, UndoGroup)"/>.
	/// </remarks>
	public void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentNullException.ThrowIfNull(histories);

		RecordSpanning(entry, histories, group: null, nameof(histories));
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

		RecordSpanning(entry, histories, group, nameof(histories));
	}

	/// <summary>Opens a group that takes places of a history, or answers who holds them.</summary>
	internal UndoGroup? BeginGroup(string description, string? author, (UndoStepList List, UndoPlaces Places) taken, out UndoStep? holder)
	{
		lock (Gate)
		{
			holder = null;

			// What a playback changes belongs to the running step, which holds its places already.
			if (ActiveRun is not null)
				return BeginGroupLocked(description, author);

			UndoOpenChange? own = OpenAmbientLocked()?.Content;
			UndoOpenChange open = own ?? new UndoOpenChange(description, author);

			holder = Timeline.Take(open, taken.List, taken.Places, own);
			return holder is null ? BeginGroupLocked(description, author, open) : null;
		}
	}

	/// <summary>Holds the places of a capture that begins, whoever else holds them.</summary>
	internal UndoOpenChange BeginCapture<TState>(UndoHistory history, UndoCaptureRequest<TState> request)
	{
		lock (Gate)
		{
			UndoOpenChange open = new(request.Description, UndoTimeline.NameOf(request.Author), Timeline.NextNumber());

			// What a playback changes belongs to the running step, which holds its places already.
			if (ActiveRun is null)
				Timeline.Hold(open, history.List, request.Places);

			return open;
		}
	}

	/// <summary>Holds the places of a capture that begins, or answers who holds them.</summary>
	internal UndoOpenChange? BeginCapture<TState>(UndoHistory history, UndoCaptureRequest<TState> request, out UndoStep? holder)
	{
		lock (Gate)
		{
			UndoOpenChange open = new(request.Description, UndoTimeline.NameOf(request.Author), Timeline.NextNumber());

			holder = ActiveRun is null
				? Timeline.Take(open, history.List, request.Places, own: OpenLocked(request.Group)?.Content)
				: null;

			return holder is null ? open : null;
		}
	}

	/// <summary>Frees the places of a capture that records nothing.</summary>
	internal void EndCapture(UndoOpenChange capture)
	{
		lock (Gate)
			Timeline.Close(capture);
	}

	/// <summary>Records one change into the open group of the flow, or as a step of its own.</summary>
	/// <param name="histories">The histories that the change touched, in the order of their creation.</param>
	/// <param name="entry">The change.</param>
	/// <param name="group">The group that the caller names, or <see langword="null"/> for the ambient one.</param>
	/// <param name="capture">
	/// The capture that the entry commits, which holds its places until the lists take the entry, or
	/// <see langword="null"/> for an entry that no capture made.
	/// </param>
	/// <param name="canMerge">Whether the entry can become one step with the one before it.</param>
	internal void Record(
		IReadOnlyList<UndoHistory> histories,
		IUndoEntry entry,
		UndoGroup? group,
		UndoOpenChange? capture = null,
		bool canMerge = true
	)
	{
		if (group is not null && group.Tracker != this)
			throw new ArgumentException("The group belongs to another tracker.", nameof(group));

		UndoPlaces places = entry.Places;
		UndoChangeSet changes = new();

		lock (Gate)
		{
			// The number is that of the call and not of the moment at which a waiting record lands, because the change is made already.
			long now = Timeline.NextNumber();

			UndoChange change = new(entry, [.. histories.Select(history => history.List)], places, first: capture?.Began ?? now, last: now)
			{
				IsCapture = capture is not null,
				CanMerge = canMerge,
			};

			UndoGroup? open = OpenLocked(group);

			// What a playback records belongs to the running entry, and so does what reaches the group that a playback opened.
			if (ActiveRun is not null || open is { IsBoundToRun: true })
			{
				if (capture is not null)
					Timeline.Close(capture);

				changes.Dispose(change);
			}
			else if (open is not null)
				Timeline.Record(change, open.Content, capture, changes);
			else
				SubmitLocked(histories, places, waiting => Timeline.Record(change, group: null, capture, waiting), changes);
		}

		changes.Complete(this);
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
			// A group that holds nothing of this history leaves its steps as they are, and commits later with a later change.
			if (OpenLocked(group)?.Content.Changes.FindLast(change => change.IsOn(history.List)) is { } last)
				return ReferenceEquals(last.Entry, entry) && Timeline.TryAmend(last, history.List);

			// A removed history and a history with no depth hold no step, so the amend finds nothing to extend there.
			if (IsHeldLocked([history]) || !Timeline.TryAmend(history.List, entry, changes))
				return false;
		}

		changes.Complete(this);
		return true;
	}

	/// <summary>Drops the newest step of a history with the steps it lies over, and says so where the lists end.</summary>
	internal void DiscardNewest(UndoHistory history, string description)
	{
		IReadOnlyList<UndoHistory> affected;

		lock (Gate)
			affected = history.List.Choose(redo: false, author: null)?.Histories ?? [history];

		Submit(
			affected,

			changes =>
			{
				if (history.List.Choose(redo: false, author: null) is not { } newest)
					return;

				Timeline.Leave([newest], new UndoLoss(UndoDropKind.Discarded, $"a history ended at {description}"), changes);

				foreach (UndoStepList list in newest.Lists)
				{
					list.BarrierDescription = description;
					changes.MarkChanged(list);
				}
			}
		);
	}

	/// <summary>Finds what lies in the way of a step for a call from this flow.</summary>
	internal UndoStep? FindBlockingStep(UndoStep step)
	{
		lock (Gate)
			return step.Node is { IsListed: true } node ? FindBlockingStepLocked(node) : null;
	}

	/// <summary>Finds what lies in the way of a step for a call from this flow, whose own group is free to it.</summary>
	/// <param name="node">The step, or the part of it that is to run.</param>
	/// <param name="whole">
	/// The step or the group that <paramref name="node"/> is a part of, or <see langword="null"/> when it is a step itself.
	/// </param>
	internal UndoStep? FindBlockingStepLocked(UndoNode node, object? whole = null) =>
		Timeline.FindBlockingStep(node, own: OpenAmbientLocked()?.Content, whole);

	internal void CloseGroup(UndoGroup group)
	{
		UndoHistory[] touched;

		lock (Gate)
		{
			if (group.IsClosed)
				return;

			touched = CloseLocked(group);
		}

		CommitGroup(group, touched);
	}

	internal async ValueTask<UndoResult> RevertGroupAsync(UndoGroup group, CancellationToken cancellationToken)
	{
		UndoHistory[] touched;

		lock (Gate)
		{
			if (group.IsClosed)
				throw new InvalidOperationException($"The group '{group.Description}' was committed or reverted already.");

			// The group stays open for the rules until the revert holds its histories, so a barrier that lands meanwhile still drops its
			// entries; this copy only chooses the lanes, and a closed group never grows past it.
			touched = CloseLocked(group);

			if (touched.Length == 0)
			{
				Timeline.Close(group.Content);

				// What a playback records belongs to the running entry, so the group of a run takes back nothing of its own.
				if (group.IsBoundToRun)
				{
					return new UndoResult(
						UndoOutcome.Refused,
						group.Description,
						"The group opened inside an undo or a redo, whose entry owns what it recorded."
					)
					{
						Authors = [group.Author],
					};
				}

				return group.Content.DropCause is null
					? new UndoResult(UndoOutcome.NothingToApply, group.Description, "The group collected no entry.") { Authors = [group.Author] }
					: group.Incomplete(anyTakenBack: false);
			}
		}

		UndoResult result;

		if (cancellationToken.IsCancellationRequested)
		{
			result = KeepGroup(group, touched, UndoOutcome.Canceled, "The operation was canceled.");
		}
		else
		{
			UndoChangeSet changes = new();
			UndoRunner runner = new(tracker: this, new UndoRunRequest(touched[0], IsRedo: false), changes, outer: RawRun?.FirstLiveRun());

			result = await runner.RevertAsync(group, touched).ConfigureAwait(true);
			changes.Complete(this);
		}

		if (result.Outcome is not (UndoOutcome.Refused or UndoOutcome.Canceled))
			return result;

		string? cause;

		lock (Gate)
			cause = group.Content.DropCause;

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
	/// The commit waits for the runs on the histories, a revert that holds them included, and the group stays open for the
	/// rules until then, so a barrier that lands first drops its entries as it drops those of an open group.
	/// </remarks>
	internal UndoResult KeepGroup(UndoGroup group, UndoHistory[] histories, UndoOutcome outcome, string? message)
	{
		CommitGroup(group, histories);
		return new UndoResult(outcome, group.Description, message) { Authors = [group.Author] };
	}

	/// <summary>Whether a change that waits for a run touches a place of a step, so it lands on it later.</summary>
	internal bool HasDeferredLocked(UndoNode node) =>
		_deferred.Exists(operation =>
			operation.Histories.Any(history =>
				node.Lists.Contains(history.List) && node.StepIn(history.List).Places.Overlaps(operation.Places)
			)
		);

	/// <summary>Applies a change of all places of some histories, now or when the runs on them have ended.</summary>
	internal void Submit(IReadOnlyList<UndoHistory> histories, Action<UndoChangeSet> operation) =>
		Submit(histories, UndoPlaces.Everything, (_, changes) => operation(changes));

	/// <summary>Applies a change of the lists now, or when the runs on the histories it touches have ended.</summary>
	/// <param name="histories">The histories that the change touches.</param>
	/// <param name="places">What it touches in them.</param>
	/// <param name="operation">
	/// Changes the lists. It receives the number of the call and not of the moment at which it runs, because a change that
	/// an open group takes in meanwhile came later.
	/// </param>
	internal void Submit(IReadOnlyList<UndoHistory> histories, UndoPlaces places, Action<long, UndoChangeSet> operation)
	{
		UndoChangeSet changes = new();

		lock (Gate)
		{
			long now = Timeline.NextNumber();
			SubmitLocked(histories, places, waiting => operation(now, waiting), changes);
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

	/// <summary>
	/// The marker of the run of this async flow, which a flow forked inside the run keeps after the run ended.
	/// </summary>
	internal UndoRunner? RawRun => _currentRun.Value;

	internal void MarkRun(UndoRunner? run) => _currentRun.Value = run;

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

	internal async ValueTask<UndoResult> RunAsync(UndoRunRequest request, CancellationToken cancellationToken)
	{
		UndoChangeSet changes = new() { RequestedBy = request.Author?.Name };

		// A flow that an inner run left behind carries the marker of that run, so the run that started the inner one is the outer run while it lasts.
		UndoRunner runner = new(tracker: this, request, changes, outer: RawRun?.FirstLiveRun());

		UndoResult result = await runner.RunAsync(cancellationToken).ConfigureAwait(true);

		changes.Complete(this);
		RaiseRunCompleted(new RunCompletedEventArgs(request.History, request.IsRedo, result));

		return result;
	}

	private UndoHistory AddHistoryLocked(object key, UndoHistoryOptions? options)
	{
		UndoHistory history = new(tracker: this, key, options: options ?? UndoHistoryOptions.Default, sequence: ++_sequence);

		_histories[key] = history;
		return history;
	}

	/// <summary>Joins the open group of the flow, or opens one over the changes that the caller holds places for.</summary>
	private UndoGroup BeginGroupLocked(string description, string? author, UndoOpenChange? content = null)
	{
		if (OpenAmbientLocked() is { } outer)
			return outer.Join();

		UndoGroup group = new(this, content ?? new UndoOpenChange(description, author), isBoundToRun: ActiveRun is not null);

		if (content is null)
			Timeline.Open(group.Content);

		_ambientGroup.Value = group;
		return group;
	}

	/// <summary>
	/// The run that this async flow belongs to while it is in flight, or <see langword="null"/> once it ended.
	/// </summary>
	private UndoRunner? ActiveRun => _currentRun.Value is { IsEnded: false } run ? run : null;

	private UndoGroup? OpenAmbientLocked() => _ambientGroup.Value is { IsClosed: false } open && open.Tracker == this ? open : null;

	/// <summary>
	/// The group that a call records into: the one that it names, or else the one of the flow, while it is open.
	/// </summary>
	private UndoGroup? OpenLocked(UndoGroup? named) => named is null ? OpenAmbientLocked() : named is { IsClosed: false } ? named.Root : null;

	private bool IsHeldLocked(IReadOnlyList<UndoHistory> histories) =>
		histories.Any(history => history.RunCount > 0) || _deferred.Exists(operation => operation.Histories.Any(histories.Contains));

	private void SubmitLocked(IReadOnlyList<UndoHistory> histories, UndoPlaces places, Action<UndoChangeSet> operation, UndoChangeSet changes)
	{
		if (IsHeldLocked(histories))
			_deferred.Add(new UndoDeferredOperation(histories, places, operation));
		else
			operation(changes);
	}

	private void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories, UndoGroup? group, string historiesName)
	{
		if (histories.Count == 0)
			throw new ArgumentException("A spanning entry needs a history.", historiesName);

		if (histories.Any(history => history.Tracker != this))
			throw new ArgumentException("A history belongs to another tracker.", historiesName);

		Record([.. histories.Distinct().OrderBy(history => history.List.Sequence)], entry, group, canMerge: false);
	}

	private void CommitGroup(UndoGroup group, UndoHistory[] histories)
	{
		UndoChangeSet changes = new();

		lock (Gate)
			SubmitLocked(histories, group.Content.Places, CommitLocked, changes);

		changes.Complete(this);

		void CommitLocked(UndoChangeSet received)
		{
			Timeline.Close(group.Content);

			if (group.Content.Changes.Count > 0)
				Timeline.Enter(group.Content.ToNode(), received);
		}
	}

	/// <summary>Ends the recording into a group, which keeps its places until it is committed or taken back.</summary>
	/// <returns>The histories that the group touched, in the order of their creation.</returns>
	private UndoHistory[] CloseLocked(UndoGroup group)
	{
		group.MarkClosed();

		if (ReferenceEquals(_ambientGroup.Value, group))
			_ambientGroup.Value = null;

		return
		[
			.. group
				.Content.Changes.SelectMany(change => change.Lists)
				.Distinct()
				.OrderBy(list => list.Sequence)
				.Select(list => list.History),
		];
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
