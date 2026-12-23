using System.Collections.Immutable;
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
/// that opened it, as <see cref="BeginGroup"/> describes.
/// </para>
/// </remarks>
public sealed class UndoTracker
{
	private readonly AsyncLocal<UndoGroup?> _ambientGroup = new();
	private readonly AsyncLocal<UndoRun?> _currentRun = new();
	private readonly Action<Exception>? _reportFault;

	// A value that is replaced and never changed, because a lookup calls the comparer of the host, which must not run under the lock.
	private ImmutableDictionary<object, UndoHistory> _histories;

	private UndoHistory? _active;
	private long _sequence;

	/// <param name="options">
	/// The comparer of the history keys; <see cref="UndoTrackerOptions.Default"/> when <see langword="null"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of an entry whose disposal or merge threw, and of a handler of
	/// <see cref="RunCompleted"/>, <see cref="ActiveHistoryChanged"/>, <see cref="UndoHistory.Changed"/> or
	/// <see cref="UndoHistory.StepChanged"/> that threw, on the thread that ran it; the tracker contains the fault and goes
	/// on. A <see langword="null"/> action drops the fault. An action that itself throws is not contained, so its exception
	/// reaches the caller of the operation that raised the fault.
	/// </param>
	public UndoTracker(UndoTrackerOptions? options = null, Action<Exception>? reportFault = null)
	{
		_histories = ImmutableDictionary.Create<object, UndoHistory>((options ?? UndoTrackerOptions.Default).KeyComparer);
		_reportFault = reportFault;
	}

	/// <summary>
	/// Raised after the history that has the focus changed, which includes the removal of that history.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread that set <see cref="ActiveHistory"/> or called <see cref="RemoveHistory"/>. A handler that
	/// throws is contained and reported to <c>reportFault</c> of the constructor, and the handlers after it still run.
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
	internal UndoTimeline Timeline { get; } = new();

	/// <summary>What the open group of this async flow holds, or <see langword="null"/> when none is open.</summary>
	internal UndoOpenChange? OpenGroupContent => OpenAmbient()?.Content;

	/// <summary>
	/// The run that this async flow belongs to while it is in flight, or <see langword="null"/> once it ended.
	/// </summary>
	internal UndoRun? ActiveRun => RawRun is { IsEnded: false } run ? run : null;

	/// <summary>
	/// The marker of the run of this async flow, which a flow forked inside the run keeps after the run ended.
	/// </summary>
	internal UndoRun? RawRun => _currentRun.Value;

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

		return GetOrAdd(key, options, out bool isNew) is { } history && isNew
			? history
			: throw new ArgumentException($"A history exists under the key '{key}'.", nameof(key));
	}

	/// <summary>Finds the history under a key, or creates it.</summary>
	/// <param name="key">What the host knows the context by.</param>
	/// <param name="options">The options of a history that is created; the options of one that exists are kept.</param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	public UndoHistory GetOrCreateHistory(object key, UndoHistoryOptions? options = null)
	{
		ArgumentNullException.ThrowIfNull(key);
		return GetOrAdd(key, options, out _);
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
		return Volatile.Read(ref _histories).TryGetValue(key, out history);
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

		UndoHistory? history;
		ImmutableDictionary<object, UndoHistory> before;
		ImmutableDictionary<object, UndoHistory> after;

		do
		{
			before = Volatile.Read(ref _histories);

			if (!before.TryGetValue(oldKey, out history))
				throw new ArgumentException($"No history exists under the key '{oldKey}'.", nameof(oldKey));

			if (before.TryGetValue(newKey, out UndoHistory? other) && !ReferenceEquals(other, history))
				throw new ArgumentException($"A history exists under the key '{newKey}'.", nameof(newKey));

			after = before.Remove(oldKey).Add(newKey, history);
		} while (!TryReplace(before, after, () => history.SetKeyLocked(newKey)));
	}

	/// <summary>
	/// Removes the history under a key and disposes its entries; a spanning step leaves every history it was on.
	/// </summary>
	/// <param name="key">What the host knows the context by.</param>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The call does nothing when no history exists under the key. The key is free when the call returns, also while a run is
	/// in flight on the history: the step that it runs then leaves when the run ends. A host stops recording first, because a
	/// removed history takes in nothing more: a later entry of its own is disposed at once, and a later spanning entry is a
	/// step of its other histories, which know nothing of what happens here.
	/// </remarks>
	public void RemoveHistory(object key)
	{
		ArgumentNullException.ThrowIfNull(key);

		UndoChangeSet changes = new();
		UndoHistory? history;
		ImmutableDictionary<object, UndoHistory> before;
		bool wasActive = false;

		do
		{
			before = Volatile.Read(ref _histories);

			if (!before.TryGetValue(key, out history))
				return;
		} while (!TryReplace(before, before.Remove(key), RemoveLocked));

		changes.Complete(this);

		if (wasActive)
			RaiseActiveHistoryChanged();

		void RemoveLocked()
		{
			history.List.IsRemoved = true;
			Timeline.Clear(history.List, changes);

			wasActive = ReferenceEquals(_active, history);

			if (wasActive)
				_active = null;
		}
	}

	/// <summary>
	/// Forgets every step and any barrier of every history, as a host does when it closes the folder
	/// that the histories belong to.
	/// </summary>
	public void Clear()
	{
		Change(changes =>
		{
			foreach (UndoHistory history in _histories.Values)
				Timeline.Clear(history.List, changes);
		});
	}

	/// <summary>Opens a group for the async flow of the caller.</summary>
	/// <param name="description">
	/// The name of the step, such as "Rename symbol", which a host shows as "Undo Rename symbol".
	/// </param>
	/// <param name="author">
	/// Who makes the step, as <see cref="IUndoEntry.Author"/> describes, such as <c>"ada"</c> (an example), or
	/// <see langword="null"/> for the author that has no name.
	/// </param>
	/// <returns>
	/// The group, which commits as one step when it is disposed; or a handle that does nothing when a group is open
	/// in this flow already.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A nested call joins the open group, which keeps its description and its author.
	/// </para>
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
	/// <see cref="UndoHistory.TryBeginGroup"/>.
	/// </para>
	/// </remarks>
	public UndoGroup BeginGroup(string description, string? author = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		UndoAuthorKey.ThrowIfBlank(author);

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
	/// together when it is cut. A history with a <see cref="UndoHistoryOptions.MaxDepth"/> of zero does not show the step,
	/// and a later change there still counts as one that lies over it. The entry never merges, also when it names one history
	/// only. A recorder that the ambient group does not reach passes its group to
	/// <see cref="RecordSpanning(IUndoEntry, IReadOnlyList{UndoHistory}, UndoGroup)"/>.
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
	/// The group to join, which the code that started the work took from <see cref="BeginGroup"/>.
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

	/// <summary>Opens a group that takes places of a history, unless another change in progress holds one of them.</summary>
	/// <returns>What holds a place, or <see langword="null"/> when the group opened.</returns>
	internal UndoStep? TakeGroup(UndoHistory history, string description, string? author, UndoPlaces places, out UndoGroup? group)
	{
		lock (Gate)
		{
			UndoOpenChange? own = OpenGroupContent;
			UndoOpenChange open = own ?? new UndoOpenChange(description, author);

			// What a playback changes belongs to the running step, which holds its places already.
			bool isPlayback = ActiveRun is not null;
			UndoStep? holder = isPlayback ? null : Timeline.Take(open, history.List, places, own);

			group = holder is null ? BeginGroupLocked(description, author, isPlayback ? null : open) : null;
			return holder;
		}
	}

	/// <summary>Holds the places of a capture that begins, whoever else holds them.</summary>
	internal UndoOpenChange BeginCapture<TState>(UndoHistory history, UndoCaptureRequest<TState> request)
	{
		lock (Gate)
		{
			UndoOpenChange open = OpenCaptureLocked(history, request);

			if (open.CoveredBy is null)
				Timeline.Hold(open, history.List, request.Places);

			return open;
		}
	}

	/// <summary>Holds the places of a capture that begins, unless another change in progress holds one of them.</summary>
	/// <returns>What holds a place, or <see langword="null"/> when the capture may begin.</returns>
	internal UndoStep? TakeCapture<TState>(UndoHistory history, UndoCaptureRequest<TState> request, out UndoOpenChange open)
	{
		lock (Gate)
		{
			open = OpenCaptureLocked(history, request);
			return open.CoveredBy is null ? Timeline.Take(open, history.List, request.Places, own: ResolveGroup(request.Group)?.Content) : null;
		}
	}

	/// <summary>Notes that a capture has read its old state.</summary>
	internal void EndReading(UndoOpenChange capture)
	{
		lock (Gate)
			Timeline.EndReading(capture);
	}

	/// <summary>Frees the places of a capture whose host changed nothing.</summary>
	internal void EndUnchanged(UndoOpenChange capture) => Change(changes => Timeline.Close(capture, changes));

	/// <summary>
	/// Ends a capture whose old state is in the document again, unless something else came over its places, which a
	/// step has to take back with it.
	/// </summary>
	/// <returns>Whether the capture ended.</returns>
	internal bool TryGiveUp(UndoOpenChange capture)
	{
		bool isEnded = true;

		Change(changes =>
		{
			if (ActiveRun is null)
				isEnded = Timeline.TryGiveUp(capture, changes);
			else
				Timeline.Close(capture, changes);
		});

		return isEnded;
	}

	/// <summary>Ends a capture that records nothing although the host may have changed the document.</summary>
	/// <param name="capture">The capture.</param>
	/// <param name="failure">
	/// Why the document can hold a change that the capture could not record, or <see langword="null"/> when the host
	/// gave the capture up.
	/// </param>
	internal void GiveUp(UndoOpenChange capture, string? failure = null)
	{
		Change(changes =>
		{
			if (failure is not null)
				capture.CoveredBy ??= new UndoLoss(UndoDropKind.Barrier, failure);

			// What a playback changes belongs to the running step.
			if (ActiveRun is null)
				Timeline.GiveUp(capture, changes);
			else
				Timeline.Close(capture, changes);
		});
	}

	/// <summary>Records one change into the open group of the flow, or as a step of its own.</summary>
	/// <param name="histories">The histories that the change touched, in the order of their creation.</param>
	/// <param name="entry">The change.</param>
	/// <param name="group">The group that the caller names, or <see langword="null"/> for the ambient one.</param>
	/// <param name="capture">
	/// The capture that the entry commits, or <see langword="null"/> for an entry that no capture made.
	/// </param>
	/// <param name="canMerge">Whether the entry can become one step with the one before it.</param>
	/// <returns>Whether a step or a group holds the change now.</returns>
	internal bool Record(
		IReadOnlyList<UndoHistory> histories,
		IUndoEntry entry,
		UndoGroup? group,
		UndoOpenChange? capture = null,
		bool canMerge = true
	)
	{
		CheckIsOwn(group);

		UndoChange change = new(entry, [.. histories.Select(history => history.List)], ReportFault)
		{
			IsCapture = capture is not null,
			CanMerge = canMerge,
		};

		UndoChangeSet changes = new();
		UndoMergeQuestion? question = null;

		lock (Gate)
		{
			UndoGroup? open = ResolveGroup(group);

			// What a playback records belongs to the running entry, and so does what reaches the group that a playback opened.
			if (ActiveRun is not null || open is { IsBoundToRun: true })
			{
				if (capture is not null)
					Timeline.Close(capture, changes);

				changes.Dispose(change);
			}
			else
				question = Timeline.Record(change, open?.Content, capture, changes);
		}

		bool isHeld = (question is not null && Answer(question, changes)) || !changes.Disposes(change);

		changes.Complete(this);
		return isHeld;
	}

	internal bool TryAmend(UndoHistory history, IUndoEntry entry, UndoGroup? group)
	{
		CheckIsOwn(group);

		// A change that a run of this flow makes belongs to the running entry, so it extends nothing.
		if (ActiveRun is not null)
			return false;

		long bytes = UndoChange.EstimateBytes(entry, fallback: 0, ReportFault);
		UndoChangeSet changes = new();

		lock (Gate)
		{
			// A group that holds nothing of this history leaves its steps as they are, and commits later with a later change.
			if (ResolveGroup(group)?.Content.Changes.FindLast(change => change.IsOn(history.List)) is { } last)
				return ReferenceEquals(last.Entry, entry) && Timeline.TryAmend(last, history.List, bytes);

			// A removed history and a history with no depth hold no step, so the amend finds nothing to extend there.
			if (!Timeline.TryAmend(history.List, entry, bytes, changes))
				return false;
		}

		changes.Complete(this);
		return true;
	}

	/// <summary>Drops a done step with the steps it lies over, and says so where the lists end.</summary>
	internal void Discard(UndoStep step, string description)
	{
		Change(changes =>
		{
			if (step.Node is { IsListed: true, IsDone: true } node)
				Timeline.Discard(node, description, changes);
		});
	}

	/// <summary>
	/// Finds what lies in the way of a step for a call from this flow, whose own group is free to it.
	/// </summary>
	internal UndoStep? FindBlockingStep(UndoStep step)
	{
		lock (Gate)
			return step.Node is { IsListed: true } node ? Timeline.FindBlockingStep(node, OpenGroupContent) : null;
	}

	internal void CloseGroup(UndoGroup group)
	{
		Change(changes =>
		{
			if (group.IsClosed)
				return;

			CloseLocked(group);
			Timeline.Commit(group.Content, changes);
		});
	}

	/// <summary>Ends the recording into a group, which keeps its places until it is committed or taken back.</summary>
	internal void CloseLocked(UndoGroup group)
	{
		group.MarkClosed();

		if (ReferenceEquals(_ambientGroup.Value, group))
			_ambientGroup.Value = null;
	}

	/// <summary>Changes the lists under the lock, and does what that owes once the lock is free.</summary>
	internal void Change(Action<UndoChangeSet> change)
	{
		UndoChangeSet changes = new();

		lock (Gate)
			change(changes);

		changes.Complete(this);
	}

	internal void MarkRun(UndoRun? run) => _currentRun.Value = run;

	/// <summary>
	/// Disposes an entry on its dispatcher, containing a fault so that one entry never keeps
	/// the others from being disposed.
	/// </summary>
	internal void DisposeEntry(IUndoEntry entry, IUiDispatcher? fallback)
	{
		if (entry is IDisposable disposable)
			_ = CallbackContainment.TryRun(() => DisposeOn(entry.Dispatcher ?? fallback, disposable), ReportFault);

		void DisposeOn(IUiDispatcher? dispatcher, IDisposable disposable)
		{
			if (dispatcher is null || dispatcher.CheckAccess())
				disposable.Dispose();
			else
				dispatcher.Post(() => CallbackContainment.TryRun(disposable.Dispose, ReportFault));
		}
	}

	internal void ReportFault(Exception exception) => _reportFault?.Invoke(exception);

	internal async ValueTask<UndoResult> RunAsync(UndoRunRequest request, CancellationToken cancellationToken)
	{
		UndoChangeSet changes = new() { RequestedBy = request.Author?.Name };
		UndoRunner runner = new(tracker: this, request, changes);

		UndoResult result = await runner.RunAsync(cancellationToken).ConfigureAwait(true);

		changes.Complete(this);
		UndoEventContainment.Raise(RunCompleted, sender: this, new RunCompletedEventArgs(request.History, request.IsRedo, result), ReportFault);

		return result;
	}

	private UndoHistory GetOrAdd(object key, UndoHistoryOptions? options, out bool isNew)
	{
		while (true)
		{
			ImmutableDictionary<object, UndoHistory> before = Volatile.Read(ref _histories);

			if (before.TryGetValue(key, out UndoHistory? existing))
			{
				isNew = false;
				return existing;
			}

			UndoHistory history = new(tracker: this, key, options ?? UndoHistoryOptions.Default, sequence: Interlocked.Increment(ref _sequence));

			if (TryReplace(before, before.Add(key, history), static () => { }))
			{
				isNew = true;
				return history;
			}
		}
	}

	/// <summary>
	/// Puts another set of histories in the place of the one that the caller read, unless another call came first.
	/// </summary>
	/// <param name="before">The set that the caller read.</param>
	/// <param name="after">The set that takes its place.</param>
	/// <param name="changeLocked">What changes together with the set.</param>
	private bool TryReplace(ImmutableDictionary<object, UndoHistory> before, ImmutableDictionary<object, UndoHistory> after, Action changeLocked)
	{
		lock (Gate)
		{
			if (!ReferenceEquals(_histories, before))
				return false;

			Volatile.Write(ref _histories, after);
			changeLocked();

			return true;
		}
	}

	/// <summary>
	/// Begins a capture, which leaves no step when it begins in the flow of a run, because what a playback changes belongs to
	/// the running step.
	/// </summary>
	private UndoOpenChange OpenCaptureLocked<TState>(UndoHistory history, UndoCaptureRequest<TState> request)
	{
		UndoOpenChange open = new(request.Description, request.Author);
		Timeline.BeginCapture(open);

		// The run holds the places already, so the capture only notes where it was, for the case that it outlives the run.
		if (ActiveRun is not null)
		{
			open.CoveredBy = new UndoLoss(UndoDropKind.Barrier, "a change of it began inside an undo or a redo");
			open.Taken.Add((history.List, request.Places));
		}

		return open;
	}

	/// <summary>Asks the older entry whether it takes in a record, which is code of the host and runs outside the lock.</summary>
	/// <returns>Whether the older entry stands for both changes now.</returns>
	private bool Answer(UndoMergeQuestion question, UndoChangeSet changes)
	{
		IUndoEntry older = question.Older.Entry;

		// An entry that throws absorbed nothing.
		bool isMerged = CallbackContainment.RunOrDefault(() => older.TryMerge(question.Newer.Entry), fallbackValue: false, ReportFault);
		long bytes = isMerged ? UndoChange.EstimateBytes(older, question.Older.Bytes, ReportFault) : 0;

		lock (Gate)
			Timeline.Answer(question, isMerged, bytes, changes);

		return isMerged;
	}

	private void CheckIsOwn(UndoGroup? group)
	{
		if (group is not null && group.Tracker != this)
			throw new ArgumentException("The group belongs to another tracker.", nameof(group));
	}

	/// <summary>Joins the open group of the flow, or opens one over the changes that the caller holds places for.</summary>
	private UndoGroup BeginGroupLocked(string description, string? author, UndoOpenChange? content = null)
	{
		if (OpenAmbient() is { } outer)
			return outer.Join();

		UndoGroup group = new(this, content ?? new UndoOpenChange(description, author), isBoundToRun: ActiveRun is not null);

		if (content is null)
			Timeline.Open(group.Content);

		_ambientGroup.Value = group;
		return group;
	}

	private UndoGroup? OpenAmbient() => _ambientGroup.Value is { IsClosed: false } open && open.Tracker == this ? open : null;

	/// <summary>
	/// The group that a call records into: the one that it names, or else the one of the flow, while it is open.
	/// </summary>
	private UndoGroup? ResolveGroup(UndoGroup? named) => named is null ? OpenAmbient() : named is { IsClosed: false } ? named.Root : null;

	private void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories, UndoGroup? group, string historiesName)
	{
		if (histories.Count == 0)
			throw new ArgumentException("A spanning entry needs a history.", historiesName);

		if (histories.Any(history => history.Tracker != this))
			throw new ArgumentException("A history belongs to another tracker.", historiesName);

		Record([.. histories.Distinct().OrderBy(history => history.List.Sequence)], entry, group, canMerge: false);
	}

	private void RaiseActiveHistoryChanged() => UndoEventContainment.Raise(ActiveHistoryChanged, sender: this, ReportFault);
}
