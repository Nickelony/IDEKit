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
/// <para>
/// The handlers of its events run in the execution context that the tracker was made in, and so do the merges, the
/// disposals and <c>reportFault</c>. A host makes the tracker as it starts, so they never run as an author.
/// </para>
/// </remarks>
public sealed class UndoTracker
{
	// The histories of all trackers have one order, because a run in one of them can start a run in another one.
	private static long s_sequence;

	private readonly AsyncLocal<UndoGroupFrame?> _frames = new();

	// A value that is replaced and never changed, because a lookup calls the comparer of the host, which must not run under the lock.
	private ImmutableDictionary<object, UndoHistory> _histories;

	private UndoHistory? _active;

	/// <param name="options">
	/// The comparer of the history keys; <see cref="UndoTrackerOptions.Default"/> when <see langword="null"/>.
	/// </param>
	/// <param name="reportFault">
	/// Receives the exception of an entry whose disposal, merge, <see cref="IUndoEntry.CanRedo"/> or
	/// <see cref="IUndoEntry.EstimatedBytes"/> threw, of an exception whose message threw, and of a handler of
	/// <see cref="RunCompleted"/>, <see cref="ActiveHistoryChanged"/>, <see cref="UndoHistory.Changed"/> or
	/// <see cref="UndoHistory.StepChanged"/> that threw, on the thread that ran it; the tracker contains the fault and goes
	/// on. A <see langword="null"/> action drops the fault. What the action throws itself is dropped as well, because nobody
	/// is left to hear of it, and the change that raised the fault still has to reach the history.
	/// </param>
	public UndoTracker(UndoTrackerOptions? options = null, Action<Exception>? reportFault = null)
	{
		_histories = ImmutableDictionary.Create<object, UndoHistory>((options ?? UndoTrackerOptions.Default).KeyComparer);
		Host = new UndoHostCalls(reportFault);
	}

	/// <summary>
	/// Raised after the history that has the focus changed, which includes the removal of that history.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread that set <see cref="ActiveHistory"/> or called <see cref="RemoveHistory"/>, in the
	/// execution context that the tracker was made in. A handler that throws is contained and reported to
	/// <c>reportFault</c> of the constructor, and the handlers after it still run.
	/// </remarks>
	public event EventHandler? ActiveHistoryChanged;

	/// <summary>
	/// Raised for every undo and redo that ends, with its result, so a host hears of a refusal that no command
	/// run reports.
	/// </summary>
	/// <remarks>
	/// It is raised on the thread that finished the run, after the lists changed and the lock was released, in the
	/// execution context that the tracker was made in. A handler that throws is contained and reported to
	/// <c>reportFault</c> of the constructor, so it neither reaches the caller of the undo or the redo nor keeps the
	/// handlers after it from running. It tells about calls, and <see cref="UndoHistory.StepChanged"/> tells about steps.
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
	/// A flow that the run forked answers <see langword="null"/> once the run ended. So does a handler of an event of the
	/// tracker or a history, because what it changes is no part of the entry, and its records are steps also while a run
	/// is in flight.
	/// </remarks>
	public IUndoEntry? RunningEntry => ActiveRun?.CurrentEntry;

	/// <summary>
	/// The entries of the same step that will run before <see cref="RunningEntry"/>, in the order they run, while that entry is
	/// checked, and none at any other time.
	/// </summary>
	/// <remarks>
	/// The checks of a step all run before its first entry does. An entry that compares what it finds with what it left asks
	/// here whether another entry will change the same thing first, and then judges by what that entry will leave. One check
	/// of a step has one list, which grows from entry to entry, so a class whose entries are many in a step can keep with the
	/// list what it made of the entries in it.
	/// </remarks>
	public IReadOnlyList<IUndoEntry> EntriesAhead => ActiveRun?.EntriesAhead ?? [];

	/// <summary>
	/// The innermost open group of the calling async flow, which a change that is recorded now joins, or
	/// <see langword="null"/> when none is open.
	/// </summary>
	/// <remarks>
	/// A recorder that learns of a change later than it was made asks it when the change is made, because another
	/// group can be open when the change is recorded.
	/// </remarks>
	public UndoGroup? CurrentGroup => OpenAmbient();

	internal object Gate { get; } = new();

	/// <summary>Calls the handlers, the entries that nobody runs and the reporter of the faults.</summary>
	internal UndoHostCalls Host { get; }

	/// <summary>The rules of the lists of every history, which <see cref="Gate"/> guards.</summary>
	internal UndoTimeline Timeline { get; } = new();

	/// <summary>The calls that wait for a history, which <see cref="Gate"/> guards.</summary>
	internal UndoLaneGate Lanes { get; } = new();

	/// <summary>
	/// The run of this tracker whose entry the async flow belongs to while it is in flight, or <see langword="null"/> once it
	/// ended and in a handler, which belongs to no entry.
	/// </summary>
	internal UndoRun? ActiveRun =>
		UndoRun.OfFlow.Value is { IsHostCall: false } mark && mark.Run.FindOf(this) is { IsEnded: false } run ? run : null;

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
	/// step of its other histories, which know nothing of what happens here. What an open group did before the
	/// call leaves as with <see cref="UndoHistory.Clear"/>, and the group commits no step at all once it records an entry of
	/// this history alone afterward, because that is a part without a step.
	/// </remarks>
	public void RemoveHistory(object key)
	{
		ArgumentNullException.ThrowIfNull(key);
		_ = TryRemoveHistory(key, onlyEmpty: false);
	}

	/// <summary>
	/// Removes the history under a key when nothing would be lost, as a host does after the last view of a document closed.
	/// </summary>
	/// <param name="key">What the host knows the context by.</param>
	/// <returns>
	/// <see langword="true"/> when no history is under the key any more; <see langword="false"/> when the history stays, because
	/// it has a step, or a group, a capture, a save or a run in progress has a part in it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="key"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// A host that reads the lists and then calls <see cref="RemoveHistory"/> loses what an open group did in the history,
	/// because no list shows that yet.
	/// </remarks>
	public bool TryRemoveEmptyHistory(object key)
	{
		ArgumentNullException.ThrowIfNull(key);
		return TryRemoveHistory(key, onlyEmpty: true);
	}

	private bool TryRemoveHistory(object key, bool onlyEmpty)
	{
		UndoChangeSet changes = new();
		UndoHistory? history;
		ImmutableDictionary<object, UndoHistory> before;
		bool wasActive = false;
		bool isKept = false;

		do
		{
			before = Volatile.Read(ref _histories);

			if (!before.TryGetValue(key, out history))
				return true;
		} while (!TryReplace(before, before.Remove(key), RemoveLocked, unless: IsKeptLocked) && !isKept);

		if (isKept)
			return false;

		changes.Complete(this);

		if (wasActive)
			RaiseActiveHistoryChanged();

		return true;

		bool IsKeptLocked() => isKept = onlyEmpty && Timeline.IsInUse(history.List);

		void RemoveLocked()
		{
			history.List.IsRemoved = true;
			Timeline.Clear(history.List, changes);
			Timeline.Activity.EndBlocks(history.List);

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
	/// The group, which commits as one step when it is disposed; or one that joined the group that is open in this flow
	/// already.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// <para>
	/// A nested call joins the open group, which keeps its description and its author. When the outer group ends first,
	/// what is recorded later goes to the nested one, as a step of its own.
	/// </para>
	/// <para>
	/// A nested call that names another author than the open group opens a group of that author, which is a step of its
	/// own, so an author whose work a command of another one started works as itself. A nested call without an author
	/// joins, because a helper need not know who calls it.
	/// </para>
	/// <para>
	/// A group that opens while an undo or a redo runs in the same flow adds no step while the run lasts, because what a
	/// playback records belongs to the running entry.
	/// </para>
	/// <para>
	/// The group is ambient: it joins the entries recorded in the async flow of the caller. That value reaches work
	/// that a dispatcher runs after a post, and it misses work that was queued before the group opened, code that
	/// suppressed the flow of the execution context, and input that a nested dispatcher frame handles. A recorder that
	/// can be in one of these cases takes the group from the code that started the work and passes it to
	/// <see cref="UndoHistory.Record"/> or, for an entry over several histories, to
	/// <see cref="RecordSpanning(IUndoEntry, IReadOnlyList{UndoHistory}, UndoGroup)"/>, or it enters the group with
	/// <see cref="UndoGroup.Enter"/>. An <c>async</c> method that opens a group and returns it leaves its caller
	/// outside, so the caller enters the group too.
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
		{
			UndoGroup group = CreateGroup(description, author);

			Timeline.Activity.Open(group.Content);
			EnterFlow(group);

			return group;
		}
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
	/// names the group here. A closed group and a call made while an undo or a redo runs in the same async flow count as they
	/// do for <see cref="UndoHistory.Record"/>.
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
			UndoGroup opened = CreateGroup(description, author);
			UndoStep? holder = Timeline.Activity.Take(opened.Content, history.List, places, FindCallerBy(opened.Author));

			group = holder is null ? opened : null;

			if (holder is null)
				EnterFlow(opened);

			return holder;
		}
	}

	/// <summary>
	/// Opens a group that takes places of a history as soon as nothing else in progress holds one of them.
	/// </summary>
	/// <remarks>
	/// The flow of the caller is in the group when this returns, also while the group waits, because nothing that is
	/// set after the first wait reaches the caller. The group collects nothing before it is open.
	/// </remarks>
	internal Task<UndoGroup> AwaitGroupAsync(UndoHistory history, string description, string? author, UndoPlaces places, CancellationToken cancellationToken)
	{
		if (cancellationToken.IsCancellationRequested)
			return Task.FromCanceled<UndoGroup>(cancellationToken);

		UndoPendingGroup pending = Change(() =>
		{
			UndoGroup group = CreateGroup(description, author);
			UndoPendingGroup waiting = new(group, history.List, places, FindCallerBy(group.Author), cancellationToken);

			group.MarkPending();
			EnterFlow(group);
			Timeline.Activity.Await(waiting);

			return waiting;
		});

		return AwaitAnswerAsync(pending.Opened, cancellationToken);
	}

	/// <summary>Waits for an answer that the end of a change gives, now or in another flow.</summary>
	/// <remarks>
	/// Whatever waits looks at its token itself each time it is asked, so a cancellation is a change like any other and lets
	/// those behind it move up.
	/// </remarks>
	/// <param name="answered">The answer, which comes under the lock of the tracker.</param>
	/// <param name="cancellationToken">The token that the one who waits looks at.</param>
	internal async Task<TAnswer> AwaitAnswerAsync<TAnswer>(Task<TAnswer> answered, CancellationToken cancellationToken)
	{
		if (answered.IsCompleted)
			return await answered.ConfigureAwait(true);

		using (cancellationToken.UnsafeRegister(_ => Change(static () => { }), state: null))
			return await UndoHostCalls.LeaveLockAsync(answered).ConfigureAwait(true);
	}

	/// <summary>Begins a save, unless a change or another save is in progress in the history.</summary>
	/// <returns>What is in progress, or <see langword="null"/> when the save began.</returns>
	internal UndoStep? BeginSave(UndoHistory history, string description, string? author, out UndoSaveHandle? save)
	{
		UndoStep? holder = null;
		UndoSaveHandle? begun = null;

		Change(changes =>
		{
			UndoSaveState pending = new(history.List, new UndoOpenChange(description, author));
			holder = Timeline.BeginSave(pending, FindFlow(), changes);

			if (holder is null)
				begun = new UndoSaveHandle(tracker: this, pending);
		});

		save = begun;
		return holder;
	}

	/// <summary>Puts the calling flow into a group until the handle is disposed.</summary>
	internal IDisposable EnterGroup(UndoGroup group)
	{
		FlowEntry entry = new(this);
		_ = EnterFlow(group, entry);

		return entry;
	}

	/// <summary>Finds what the calling flow has open, whose places are free to it.</summary>
	/// <param name="named">
	/// The group that the call names, or <see langword="null"/> for the one of the flow, as for a group that has ended.
	/// </param>
	internal UndoCallContext FindCaller(UndoGroup? named = null)
	{
		UndoCallContext caller = FindCallerBy((named?.FindOpen() ?? OpenAmbient())?.Author);
		return named is null ? caller : caller.With(named.OpenContents());
	}

	/// <summary>
	/// Finds everything that the calling flow has open, whoever opened it, for a save and a revert. The flow stands
	/// still in these groups meanwhile, and neither call changes what they did.
	/// </summary>
	internal UndoCallContext FindFlow() => FindContext(author: null);

	/// <summary>Holds the places of a capture that begins, whoever else holds them.</summary>
	internal UndoOpenChange BeginCapture<TState>(UndoHistory history, UndoCaptureRequest<TState> request)
	{
		CheckIsOwn(request.Group, nameof(request));

		lock (Gate)
		{
			UndoOpenChange open = OpenCaptureLocked(request);
			Timeline.Activity.Hold(open, history.List, request.Places);

			return open;
		}
	}

	/// <summary>Holds the places of a capture that begins, unless another change in progress holds one of them.</summary>
	/// <returns>What holds a place, or <see langword="null"/> when the capture may begin.</returns>
	internal UndoStep? TakeCapture<TState>(UndoHistory history, UndoCaptureRequest<TState> request, out UndoOpenChange open)
	{
		CheckIsOwn(request.Group, nameof(request));

		lock (Gate)
		{
			open = OpenCaptureLocked(request);
			return Timeline.Activity.Take(open, history.List, request.Places, FindCaller(request.Group));
		}
	}

	/// <summary>Notes that a capture has read its old state.</summary>
	internal void EndReading(UndoOpenChange capture)
	{
		lock (Gate)
			Timeline.EndReading(capture);
	}

	/// <summary>Notes that a capture reads the state at its end now.</summary>
	internal void BeginEnd(UndoOpenChange capture)
	{
		lock (Gate)
			UndoTimeline.BeginEnd(capture);
	}

	/// <summary>Frees the places of a capture whose host changed nothing.</summary>
	internal void EndUnchanged(UndoOpenChange capture) => Change(changes => Timeline.Close(capture, changes));

	/// <summary>
	/// Ends a capture whose old state is in the document again, unless something else came over its places, which a
	/// step has to take back with it.
	/// </summary>
	/// <returns>Whether the capture ended.</returns>
	internal bool TryEndEqual(UndoOpenChange capture)
	{
		bool isEnded = false;

		// What a playback changes belongs to the running step, so nothing that came over it needs a step.
		Change(changes =>
		{
			isEnded = ActiveRun is not null || !Timeline.IsTouched(capture);

			if (isEnded)
				Timeline.EndEqual(capture, changes);
		});

		return isEnded;
	}

	/// <summary>Ends a capture whose change is in the document and could not be recorded.</summary>
	/// <param name="capture">The capture.</param>
	/// <param name="named">The group that its request names, or <see langword="null"/> for the ambient one.</param>
	internal void EndFailed(UndoOpenChange capture, UndoGroup? named)
	{
		Change(changes =>
		{
			// A group of another tracker, which can be what failed, takes no part here.
			UndoGroup? open = ResolveGroup(named?.Tracker == this ? named : null);

			if (BelongsToRun(open))
				Timeline.Close(capture, changes);
			else
				Timeline.EndFailed(capture, open?.Content, changes);
		});
	}

	/// <summary>Records a change without a way back, which the open group of the flow can then not take back either.</summary>
	internal void RecordBarrier(UndoHistory history, string description, UndoPlaces places) =>
		Change(changes => Timeline.Bar(history.List, places, description, ResolveGroup(named: null)?.Content, changes));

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

		UndoChange change = new(entry, [.. histories.Select(history => history.List)], Host.ReportFault)
		{
			IsCapture = capture is not null,
			CanMerge = canMerge,
		};

		UndoChangeSet changes = new();

		if (Change(() => RecordLocked(change, group, capture, changes)) is { } question)
			change = Answer(question, changes);

		bool isHeld = !changes.Disposes(change);

		changes.Complete(this);
		return isHeld;
	}

	/// <summary>Extends an entry over a change that continued it, which the caller does outside the lock.</summary>
	/// <returns>Whether the caller extended the entry.</returns>
	internal bool TryAmend(UndoHistory history, IUndoEntry entry, Action extend, UndoGroup? group)
	{
		CheckIsOwn(group);
		UndoChangeSet changes = new();

		if (Change(BeginLocked) is not { } amendment)
			return false;

		// The host can change the lists while it extends the entry, and what the begin ended came before that.
		changes.Complete(this);
		changes = new UndoChangeSet();

		try
		{
			extend();
		}
		finally
		{
			// The change is in the document, whatever became of the entry, so the step stands for it.
			UndoEntryDescriptor descriptor = Host.Describe(amendment.Change);

			Change(() => Timeline.EndAmend(amendment, descriptor, changes));
			changes.Complete(this);
		}

		return true;

		UndoAmendment? BeginLocked()
		{
			UndoGroup? open = ResolveGroup(group);
			return BelongsToRun(open) ? null : Timeline.BeginAmend(history.List, open?.Content, entry, changes);
		}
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
	/// Finds what lies in the way of a step for a call from this flow, whose own group is free to it. Nothing that goes first
	/// helps a step that is refused for good.
	/// </summary>
	internal UndoStep? FindBlockingStep(UndoStep step)
	{
		lock (Gate)
			return step.Node is { IsListed: true, ForgottenIn: null } node ? Timeline.FindBlockingStep(node, FindCaller()) : null;
	}

	internal bool IsPermanentlyRefused(UndoStep step)
	{
		lock (Gate)
			return step.Node is { IsListed: true, ForgottenIn: not null };
	}

	internal bool WasRefused(UndoStep step)
	{
		lock (Gate)
			return step.Node is { IsListed: true, WasRefused: true };
	}

	/// <summary>Whether a step waits for an undo or a redo that no block of the host keeps from it.</summary>
	internal bool CanRun(UndoStepList list, bool redo, UndoAuthorKey? author)
	{
		lock (Gate)
			return list.Choose(redo, author) is { } node && Timeline.Activity.FindBlock(node, FindCaller()) is null;
	}

	internal UndoBlock Block(UndoHistory history, string description, UndoPlaces places)
	{
		UndoBlock block = new(history.List, places, description);
		Change(changes => Timeline.Begin(block, changes));

		return block;
	}

	internal void Unblock(UndoBlock block) => Change(changes => Timeline.End(block, changes));

	internal bool CanRedo(UndoStep step)
	{
		UndoChange[] changes;

		lock (Gate)
			changes = step.Node is { IsListed: true, HasWayBack: true } node ? [.. node.Changes] : [];

		// The entries are code of the host, which runs outside the lock.
		return changes.Length > 0 && Array.TrueForAll(changes, change => change.CanRedo(Host.ReportFault));
	}

	internal void CloseGroup(UndoGroup group)
	{
		Change(changes =>
		{
			if (!group.IsOpen)
				return;

			CloseLocked(group);
			Timeline.Commit(group.Content, changes);
		});
	}

	/// <summary>Ends the recording into a group, which keeps its places until it is committed or taken back.</summary>
	internal void CloseLocked(UndoGroup group)
	{
		group.MarkClosed();

		if (_frames.Value is { } frame && frame.Group == group)
			_frames.Value = frame.SkipClosed();
	}

	/// <summary>Changes the lists under the lock, and does what that owes once the lock is free.</summary>
	internal void Change(Action<UndoChangeSet> change)
	{
		UndoChangeSet changes = new();

		Change(() => change(changes));
		changes.Complete(this);
	}

	/// <summary>
	/// Makes one whole change under the lock, after which the waiting groups open whose places it left free, and the waiting
	/// runs start whose next step can have changed.
	/// </summary>
	/// <remarks>
	/// Whatever can free a place goes through here, so neither a group nor a run begins in the middle of a change.
	/// </remarks>
	internal void Change(Action change)
	{
		_ = Change<object?>(() =>
		{
			change();
			return null;
		});
	}

	/// <summary>Makes one whole change as the overload without an answer does, and returns what it answers.</summary>
	internal TAnswer Change<TAnswer>(Func<TAnswer> change)
	{
		lock (Gate)
		{
			TAnswer answer = change();

			Timeline.Activity.OpenPending();
			Lanes.Advance();

			return answer;
		}
	}

	internal ValueTask<UndoResult> RunAsync(UndoRunRequest request, CancellationToken cancellationToken) =>
		new UndoRunner(tracker: this, request).RunAsync(cancellationToken);

	/// <summary>Reports the end of a run, which <see cref="UndoChangeSet"/> owes together with what the run changed.</summary>
	internal void RaiseRunCompleted(RunCompletedEventArgs args) => Host.Raise(RunCompleted, sender: this, args);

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

			UndoHistory history = new(tracker: this, key, options ?? UndoHistoryOptions.Default, sequence: Interlocked.Increment(ref s_sequence));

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
	/// <param name="unless">Whether the set stays as it is after all, or <see langword="null"/> to replace it always.</param>
	private bool TryReplace(
		ImmutableDictionary<object, UndoHistory> before,
		ImmutableDictionary<object, UndoHistory> after,
		Action changeLocked,
		Func<bool>? unless = null
	)
	{
		return Change(() =>
		{
			if (!ReferenceEquals(_histories, before) || unless?.Invoke() == true)
				return false;

			Volatile.Write(ref _histories, after);
			changeLocked();

			return true;
		});
	}

	/// <summary>
	/// Begins a capture, which leaves no step when it begins in the flow of a run, because what a playback changes belongs to
	/// the running step.
	/// </summary>
	private UndoOpenChange OpenCaptureLocked<TState>(UndoCaptureRequest<TState> request)
	{
		UndoOpenChange open = new(request.Description, request.Author);
		Timeline.BeginCapture(open);

		if (ActiveRun is not null)
			open.Cover(new UndoLoss(UndoDropKind.Barrier, "a change of it began inside an undo or a redo"));

		return open;
	}

	/// <summary>Asks the older entry whether it takes in a record, which is code of the host and runs outside the lock.</summary>
	/// <returns>The change that stands for the record now: the older one that took it in, or the newer one itself.</returns>
	private UndoChange Answer(UndoMergeQuestion question, UndoChangeSet changes)
	{
		UndoEntryDescriptor? merged = Host.AskToMerge(question.Older, question.Newer);
		return Change(() => Timeline.Answer(question, merged, changes));
	}

	/// <summary>Takes a change into the group that it belongs to, or onto the lists.</summary>
	/// <returns>What the older entry has to answer first, or <see langword="null"/> for nothing.</returns>
	private UndoMergeQuestion? RecordLocked(UndoChange change, UndoGroup? named, UndoOpenChange? capture, UndoChangeSet changes)
	{
		UndoGroup? open = ResolveGroup(named);

		if (!BelongsToRun(open))
			return Timeline.Record(change, open?.Content, capture, changes);

		if (capture is not null)
			Timeline.Close(capture, changes);

		changes.Dispose(change);
		return null;
	}

	/// <summary>
	/// Whether a change belongs to a running entry and is no step: one that the flow of a run makes, and one that reaches the
	/// group that a run opened.
	/// </summary>
	/// <param name="open">The group that would collect the change, or <see langword="null"/> for none.</param>
	private bool BelongsToRun(UndoGroup? open) => ActiveRun is not null || open is { ActiveRun: not null };

	private void CheckIsOwn(UndoGroup? group, string argument = "group")
	{
		if (group is not null && group.Tracker != this)
			throw new ArgumentException("The group belongs to another tracker.", argument);
	}

	/// <summary>
	/// Creates the group of a call, which joins the open one of the flow unless the call names another author or comes
	/// from another run than that group.
	/// </summary>
	private UndoGroup CreateGroup(string description, string? author)
	{
		UndoRun? run = ActiveRun;
		UndoGroup? outer = OpenAmbient();
		UndoOpenChange content = new(description, author ?? outer?.Author);

		return new UndoGroup(this, content, outer?.Author == content.Author && outer?.ActiveRun == run ? outer : null, run);
	}

	/// <summary>
	/// Finds what the calling flow has open with the groups of an author, whose places are free to the work of that author.
	/// </summary>
	private UndoCallContext FindCallerBy(string? author) => FindContext(new UndoAuthorKey(author));

	/// <summary>
	/// Finds what is free to the calling flow: the groups that it works in, those of one author or, without one, those of
	/// all, and what is free inside the run that made the call.
	/// </summary>
	private UndoCallContext FindContext(UndoAuthorKey? author)
	{
		UndoRun? run = ActiveRun;

		return new UndoCallContext([.. _frames.Value?.OpenContents(author) ?? [], .. run?.Caller.Open ?? []], run)
		{
			Blocks = run?.Caller.Blocks ?? Timeline.Activity.Blocks,
		};
	}

	private UndoGroupFrame EnterFlow(UndoGroup group, object? entry = null) =>
		_frames.Value = new UndoGroupFrame(group, _frames.Value?.SkipClosed(), entry);

	private UndoGroup? OpenAmbient() => _frames.Value?.FindOpen();

	/// <summary>
	/// The group that a call records into: the one that it names, or else the one of the flow, while it is open.
	/// </summary>
	private UndoGroup? ResolveGroup(UndoGroup? named) => (named ?? OpenAmbient())?.FindCollector();

	private void RecordSpanning(IUndoEntry entry, IReadOnlyList<UndoHistory> histories, UndoGroup? group, string historiesName)
	{
		if (histories.Count == 0)
			throw new ArgumentException("A spanning entry needs a history.", historiesName);

		if (histories.Any(history => history.Tracker != this))
			throw new ArgumentException("A history belongs to another tracker.", historiesName);

		Record([.. histories.Distinct().OrderBy(history => history.List.Sequence)], entry, group, canMerge: false);
	}

	private void RaiseActiveHistoryChanged() => Host.Announce(() => Host.Raise(ActiveHistoryChanged, sender: this));

	/// <summary>Takes the calling flow out of the group that it entered.</summary>
	/// <remarks>A disposal in another flow finds nothing to leave there, and does not use the handle up.</remarks>
	private sealed class FlowEntry(UndoTracker tracker) : IDisposable
	{
		public void Dispose() => tracker._frames.Value = tracker._frames.Value?.Leave(this)?.SkipClosed();
	}
}
