using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The undo list and the redo list of one context, such as a document, a tree or a level, with its saved point.
/// </summary>
/// <remarks>
/// <para>
/// A tracker creates a history under a key. Recording an entry ends the redo that it contradicts,
/// and the history keeps at most <see cref="MaxDepth"/> steps of each author by dropping the oldest.
/// An undo or a redo returns an <see cref="UndoResult"/> and never throws for a canceled token. A run waits for the run
/// before it on the same history, and a run on another history does not wait. A call from inside a run that holds the
/// history, or a history that its next step spans, is refused instead of waiting, as
/// <see cref="UndoAsync(CancellationToken)"/> describes.
/// </para>
/// <para>
/// Several authors can work in one history. A step that names its author and its places (<see cref="IUndoEntry.Author"/>,
/// <see cref="IUndoEntry.Places"/>) depends on the steps that changed the same places and on no other, so
/// <see cref="ForAuthor"/> takes back the work of one author under the later work of the others. A step lies over another
/// one when it changed one of its places later. Without authors and places, every step lies over the ones before it, which
/// is a plain undo list and redo list.
/// </para>
/// <para>
/// The members are safe to call from any thread, because a file operation finishes on a pool thread and records there.
/// Whatever the history is told takes effect in the call, also while a run moves a step, so the lists show the order of the
/// changes. The history calls no code of the host under its lock.
/// </para>
/// </remarks>
public sealed class UndoHistory
{
	private const string OverloadJustification =
		"The overloads differ in the step that comes before the one optional token, so a call binds to one of them.";

	private object _key;

	internal UndoHistory(UndoTracker tracker, object key, UndoHistoryOptions options, long sequence)
	{
		Tracker = tracker;
		List = new UndoStepList(options, sequence, history: this);

		_key = key;
	}

	/// <summary>
	/// Raised after the lists or <see cref="IsDirty"/> changed, and after a group that <see cref="TryBeginGroup"/> opened or
	/// a capture let go of its places.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A caller that a change in progress kept out asks again when it is raised.
	/// </para>
	/// <para>
	/// It is raised on the thread that changed the lists, outside the lock and in the execution context that the tracker
	/// was made in. A handler that throws is contained and reported to <c>reportFault</c> of the tracker that created the
	/// history, and the handlers after it still run.
	/// </para>
	/// </remarks>
	public event EventHandler? Changed;

	/// <summary>
	/// Raised for each step that was recorded, extended, undone, redone, joined or dropped, so a host keeps a journal or a
	/// list of activity.
	/// </summary>
	/// <remarks>
	/// <para>
	/// It is raised before <see cref="Changed"/>, on the same thread and in the same context, and a handler that throws is
	/// contained in the same way. The events come in the order in which the steps changed. Two threads that change the
	/// history raise it at the same time and in any order, and the lists can already show a later state than the event tells
	/// about, so a journal says what happened and <see cref="UndoSteps"/> says what is so now.
	/// </para>
	/// <para>
	/// A handler or the disposal of an entry can change a history of the tracker itself, such as a validator that undoes a
	/// bad step. That call changes the lists at once and returns before its own events and disposals, which come on the same
	/// thread after those of the change that the handler hears of. So every handler hears of the bad step before its undo. A
	/// handler that shows a dialog keeps all of it back until the dialog closes, <see cref="UndoTracker.RunCompleted"/> too.
	/// </para>
	/// <para>
	/// A step that left holds nothing of its entries any more, so a journal can keep it.
	/// </para>
	/// <para>
	/// It tells about steps, and <see cref="UndoTracker.RunCompleted"/> tells about calls: a refused undo changes no step
	/// and raises only the latter.
	/// </para>
	/// </remarks>
	public event EventHandler<StepChangedEventArgs>? StepChanged;

	/// <summary>The key that the tracker finds this history under.</summary>
	public object Key => Volatile.Read(ref _key);

	/// <summary>
	/// What messages call the history, such as the name of its document, or <see langword="null"/> when they say "another
	/// history".
	/// </summary>
	/// <remarks>
	/// The message of a refused undo names a history only when the step in the way lies in another one than the call.
	/// </remarks>
	public string? DisplayName { get; set; }

	/// <summary>
	/// The largest number of steps that the undo list keeps for each author, which starts as
	/// <see cref="UndoHistoryOptions.MaxDepth"/> and can change while the history is in use, as a setting of the user does.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The assigned value is negative.</exception>
	/// <remarks>
	/// A smaller value drops the oldest steps at once, by the rules of <see cref="UndoHistoryOptions.MaxDepth"/>, and a larger
	/// one brings none back. Zero drops every step that no other history shows, with the older ones that it lies over. The
	/// history hides the others and shows them again once it has a depth.
	/// </remarks>
	public int MaxDepth
	{
		get
		{
			lock (Gate)
				return List.MaxDepth;
		}

		set
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			Tracker.Change(changes => Timeline.ChangeDepth(List, value, changes));
		}
	}

	/// <summary>
	/// The step that <see cref="UndoAsync(CancellationToken)"/> takes back, or <see langword="null"/> when none waits.
	/// </summary>
	/// <remarks>
	/// It is the newest done step, which is one that no other step of this history lies over.
	/// </remarks>
	public UndoStep? NextUndo => Next(redo: false, author: null);

	/// <summary>
	/// The step that <see cref="RedoAsync(CancellationToken)"/> does again, or <see langword="null"/> when none waits.
	/// </summary>
	public UndoStep? NextRedo => Next(redo: true, author: null);

	/// <summary>The steps that can be undone, in the order in which repeated undo calls take them.</summary>
	public IReadOnlyList<UndoStep> UndoSteps => Steps(redo: false, author: null);

	/// <summary>The steps that can be done again, in the order in which repeated redo calls take them.</summary>
	public IReadOnlyList<UndoStep> RedoSteps => Steps(redo: true, author: null);

	/// <summary>Whether a step waits for an undo, and no <see cref="BlockUndo"/> holds it.</summary>
	/// <remarks>
	/// The step can still have something else in its way, which can go at any moment, so a menu stays enabled and explains the
	/// refusal. <see cref="UndoStep.FindBlockingStep"/> of <see cref="NextUndo"/> answers what it is, and which block holds the
	/// step.
	/// </remarks>
	public bool CanUndo => Tracker.CanRun(List, redo: false, author: null);

	/// <summary>Whether a step waits for a redo, and no <see cref="BlockUndo"/> holds it.</summary>
	public bool CanRedo => Tracker.CanRun(List, redo: true, author: null);

	/// <summary>
	/// Whether the history has unsaved changes: other steps are done than at the last save.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The saved point is a set of done steps, so an undo back to it reports no unsaved changes and a redo past it
	/// reports some, whatever the order. A change of an open group counts as soon as it is recorded. A barrier loses
	/// the point, and so does a step that leaves the lists in another state than the saved one, such as a saved step
	/// whose redo a record ended, a save that failed and one in the middle of a change. This stays
	/// <see langword="true"/> until the next save.
	/// </para>
	/// <para>
	/// It is also <see langword="true"/> while a save of <see cref="TryBeginSave"/> is on its way, and from the first entry
	/// of an undo, a redo or a revert to its end, because the document then holds neither the state before nor the one
	/// after. A run that is refused or canceled leaves it as it was.
	/// </para>
	/// <para>
	/// An open capture does not count, because nothing tells whether its host changed anything until it ends. A host that
	/// asks before it closes a document ends the capture first.
	/// </para>
	/// <para>
	/// A document history follows the store, whose content comparison stays the authority for a document.
	/// </para>
	/// <para>
	/// A history that keeps no steps (<see cref="MaxDepth"/> of zero) has unsaved changes from the first
	/// record of its own after a save until the next save.
	/// </para>
	/// </remarks>
	public bool IsDirty
	{
		get
		{
			lock (Gate)
				return Timeline.IsDirty(List);
		}
	}

	/// <summary>
	/// The description of the barrier that bounds an empty undo list, such as "permanent delete",
	/// or <see langword="null"/> when no barrier does.
	/// </summary>
	/// <remarks>
	/// <para>
	/// A host shows it as "Nothing to undo after" and this text when <see cref="CanUndo"/> is <see langword="false"/>,
	/// and needs no <see cref="CanUndo"/> guard, because the value is <see langword="null"/> while the undo list holds
	/// a step. A new history has none. <see cref="RecordBarrier(string)"/> sets it, and so does a run that failed, as
	/// the failed undo or redo of its step (<c>the failed undo of "Rename symbol"</c>), on every history that the step
	/// was on, and so does <see cref="Discard"/> when it drops a step, on every history of that step. A capture whose
	/// state could not be read at its end names itself. A later barrier replaces it. A barrier that named its places
	/// can leave steps of other places, and the text then shows once those are undone too.
	/// </para>
	/// <para>
	/// <see cref="Clear"/>, <see cref="UndoTracker.Clear"/> and the removal of the history forget it. So does a step
	/// that leaves the oldest end of the undo list without running, because the list then ends at a loss
	/// that the barrier did not cause: a step beyond a limit, a spanning step that another history dropped,
	/// a <see cref="ClearOwnEntries"/> call and an obsolete step that was dropped. A record, an undo,
	/// a redo and a save leave it, so a barrier that newer steps sit above shows again once an undo has taken
	/// them back.
	/// </para>
	/// <para>
	/// Every change of it comes with <see cref="Changed"/>, which is raised after the value is set,
	/// so a host that shows a tooltip for a disabled undo refreshes it from the handler. The read is safe from any thread.
	/// </para>
	/// </remarks>
	public string? BarrierDescription
	{
		get
		{
			lock (Gate)
				return List.BarrierDescription;
		}
	}

	/// <summary>
	/// The tracker that created the history, which an entry asks for <see cref="UndoTracker.EntriesAhead"/> while it is checked.
	/// </summary>
	public UndoTracker Tracker { get; }

	/// <summary>The steps of the history and what the file holds of them, which the lock of the tracker guards.</summary>
	internal UndoStepList List { get; }

	/// <summary>
	/// The run that has the history to itself, which the lock of the tracker guards, or <see langword="null"/> for none.
	/// </summary>
	internal UndoRun? Holder { get; set; }

	private object Gate => Tracker.Gate;

	private UndoTimeline Timeline => Tracker.Timeline;

	/// <summary>Gets the steps of one author, whose undo and redo leave the steps of the others alone.</summary>
	/// <param name="author">
	/// The author, compared as an ordinal string, or <see langword="null"/> for the one that has no name, which made every
	/// step without an author.
	/// </param>
	/// <returns>A view of this history, which holds nothing itself, so a call for each question costs little.</returns>
	/// <exception cref="ArgumentException"><paramref name="author"/> is empty or whitespace-only.</exception>
	public UndoAuthorHistory ForAuthor(string? author)
	{
		UndoAuthorKey.ThrowIfBlank(author);
		return new UndoAuthorHistory(this, author);
	}

	/// <summary>Records one change that was made, as a step of this history.</summary>
	/// <param name="entry">The change.</param>
	/// <param name="group">
	/// The group to join, or <see langword="null"/> for the ambient group of the calling flow.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="entry"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="group"/> belongs to another tracker.</exception>
	/// <remarks>
	/// A recorder that the ambient group does not reach, such as a timer that started before the group opened,
	/// passes the group it took from the code that started the work. A closed group collects nothing, so the entry then goes
	/// to the group that the closed one had joined, or is recorded on its own when that one is closed too. A call made while
	/// an undo or a redo runs in the same async flow records nothing, because what the playback of an entry does belongs to
	/// that entry. A handler that the history calls meanwhile makes a step, as at any other time. No record is ever refused,
	/// because the change was made.
	/// </remarks>
	public void Record(IUndoEntry entry, UndoGroup? group = null)
	{
		ArgumentNullException.ThrowIfNull(entry);
		Tracker.Record([this], entry, group);
	}

	/// <summary>Opens a group that holds places of this history, unless another change in progress holds one of them.</summary>
	/// <param name="description">
	/// The name of the step, such as "Rename symbol", which a host shows as "Undo Rename symbol".
	/// </param>
	/// <param name="places">What the group is going to change in this history.</param>
	/// <param name="group">
	/// The group, as <see cref="UndoTracker.BeginGroup"/> returns it, or <see langword="null"/> when nothing opened.
	/// </param>
	/// <param name="holder">
	/// The change in progress or the running step that holds one of the places, or <see langword="null"/> when the group
	/// opened.
	/// </param>
	/// <param name="author">
	/// Who makes the step, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author that has
	/// no name.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the group opened; <see langword="false"/> when <paramref name="holder"/> holds a place.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="places"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The question and the claim are one call, so two authors never both hear that a place is free. The group holds the
	/// places until it closes: an undo or a redo of others there is refused, and a record is not, because it reports what
	/// already happened. A caller that was kept out waits with <see cref="BeginGroupAsync"/>, or asks again after
	/// <see cref="Changed"/>.
	/// </para>
	/// <para>
	/// A nested call joins the open group, or opens one of its own, as a nested <see cref="UndoTracker.BeginGroup"/>
	/// does. It holds its places until its own group is disposed, whatever becomes of the outer one, so an action takes
	/// places in several histories with a call for each. The places that the flow holds with groups of the same author are
	/// free to it. Those of a group of another author around it are not, and neither are those of a nested group in another
	/// flow. To an entry of an undo, a redo or a revert, the places of its own run are free as well.
	/// </para>
	/// <para>
	/// An <c>async</c> method that opens the group and returns it leaves its caller outside, so the caller enters it with
	/// <see cref="UndoGroup.Enter"/>.
	/// </para>
	/// </remarks>
	public bool TryBeginGroup(
		string description,
		UndoPlaces places,
		[NotNullWhen(true)] out UndoGroup? group,
		[NotNullWhen(false)] out UndoStep? holder,
		string? author = null
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(places);
		UndoAuthorKey.ThrowIfBlank(author);

		holder = Tracker.TakeGroup(this, description, author, places, out group);
		return group is not null;
	}

	/// <summary>
	/// Opens a group that takes the places it is about to change, as <see cref="TryBeginGroup"/> does, once no other
	/// change in progress holds one of them.
	/// </summary>
	/// <param name="description">The name of the step, such as "Light room 3".</param>
	/// <param name="places">What the group is about to change in this history.</param>
	/// <param name="author">
	/// Who makes the step, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author that has
	/// no name.
	/// </param>
	/// <param name="cancellationToken">A token that ends the wait.</param>
	/// <returns>
	/// The open group, which the flow that awaits the call is in; or a canceled task when the token ended the wait.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="places"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The group takes all of its places at once, in the moment in which the last of them becomes free, and the first
	/// of those who wait for the same places gets them first. A caller that gives up cancels the token and does not
	/// drop the task, because a group that nobody disposes keeps its places.
	/// </para>
	/// <para>
	/// Two callers can wait for each other for good when each of them holds a place already, and so can a group and the
	/// work that it waits for when another author does that work. An entry that waits here keeps the history of its run, so
	/// a holder of the place that undoes or reverts there waits for the entry in turn. An action therefore names all of its
	/// places in one call, or it passes a token with a time limit.
	/// </para>
	/// <para>
	/// A method of the host that passes the call on returns the task and is not <c>async</c> itself. The caller of an
	/// <c>async</c> method enters the group that it gets with <see cref="UndoGroup.Enter"/>.
	/// </para>
	/// </remarks>
	public Task<UndoGroup> BeginGroupAsync(string description, UndoPlaces places, string? author = null, CancellationToken cancellationToken = default)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(places);
		UndoAuthorKey.ThrowIfBlank(author);

		return Tracker.AwaitGroupAsync(this, description, author, places, cancellationToken);
	}

	/// <summary>
	/// Refuses every undo, redo and revert at some places until the returned value is disposed, as for a window that works on
	/// what it read and stays open while the user goes on.
	/// </summary>
	/// <param name="description">
	/// What the host does meanwhile, such as "Edit trigger 7", which a refusal names.
	/// </param>
	/// <param name="places">The places, or <see langword="null"/> for the whole history.</param>
	/// <returns>The value whose disposal ends the block, from any thread; a second disposal does nothing.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// <para>
	/// It holds back the calls of every flow, also of the one that made it. <see cref="CanUndo"/> and <see cref="CanRedo"/> are
	/// <see langword="false"/> meanwhile when it holds the next step, <see cref="NextUndo"/> still names that step, and
	/// <see cref="UndoResult.BlockingStep"/> and <see cref="UndoStep.FindBlockingStep"/> name the block as a change in progress
	/// that nobody made. Several blocks can hold one place, and the step runs once all of them ended.
	/// </para>
	/// <para>
	/// Only what would run a step meets it. Records, groups, captures, barriers and saves go on, and the block makes no step and
	/// leaves <see cref="IsDirty"/> as it is. Its begin and its end raise <see cref="Changed"/>, also of the histories that share
	/// a step with it.
	/// </para>
	/// <para>
	/// An undo or a redo that was called before the block ends as if there were none, also one that still waits for its turn.
	/// So a host that reads the document right after this call and has slow undos reads it again when <see cref="StepChanged"/>
	/// reports such a step. A call made while the block is there is refused when it has its turn and the block did not end by
	/// then.
	/// </para>
	/// <para>
	/// <see cref="Clear"/> and <see cref="ClearOwnEntries"/> leave the block, because the window is still open, and
	/// <see cref="UndoTracker.RemoveHistory"/> ends it.
	/// </para>
	/// </remarks>
	public IDisposable BlockUndo(string description, UndoPlaces? places = null)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		return Tracker.Block(this, description, places ?? UndoPlaces.Everything);
	}

	/// <summary>Reads the state before a change, so the change can record one entry that swaps the states.</summary>
	/// <typeparam name="TState">The state that the change replaces.</typeparam>
	/// <param name="request">Says how to read, apply and check the state, and which places it is in.</param>
	/// <returns>The handle that records the entry when the change is done.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/>, a required delegate or the places of it are <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <see cref="UndoCaptureRequest{TState}.Description"/> is <see langword="null"/>, empty or whitespace-only,
	/// <see cref="UndoCaptureRequest{TState}.Author"/> is empty or whitespace-only,
	/// <see cref="UndoCaptureRequest{TState}.Group"/> belongs to another tracker, or
	/// <see cref="UndoCaptureRequest{TState}.ApplyState"/> is an <c>async</c> method.
	/// </exception>
	/// <remarks>
	/// The capture holds its places until it is committed or disposed, because its old state is already taken: an undo or a
	/// redo there is refused meanwhile. The call asks nobody, so one that comes while an undo or a redo changes the same
	/// places reads a state that the run has not finished, and its commit then leaves no step. A host with several flows or
	/// authors asks who holds the places first, with <see cref="TryBeginCapture"/>.
	/// </remarks>
	public UndoCaptureHandle<TState> BeginCapture<TState>(UndoCaptureRequest<TState> request)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Description);
		UndoAuthorKey.ThrowIfBlank(request.Author);

		ArgumentNullException.ThrowIfNull(request.CaptureState);
		ArgumentNullException.ThrowIfNull(request.ApplyState);
		ArgumentNullException.ThrowIfNull(request.Places);

		UndoDelegateEntry.ThrowIfAsyncVoid(request.ApplyState, nameof(request));

		return Capture(request, Tracker.BeginCapture(this, request));
	}

	/// <summary>
	/// Reads the state before a change, as <see cref="BeginCapture"/> does, unless another change in progress holds one of
	/// the places.
	/// </summary>
	/// <typeparam name="TState">The state that the change replaces.</typeparam>
	/// <param name="request">Says how to read, apply and check the state, and which places it is in.</param>
	/// <param name="capture">
	/// The handle that records the entry when the change is done, or <see langword="null"/> when nothing began.
	/// </param>
	/// <param name="holder">
	/// The change in progress or the running step that holds one of the places, or <see langword="null"/> when the capture
	/// began.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the capture began; <see langword="false"/> when <paramref name="holder"/> holds a place.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/>, a required delegate or the places of it are <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <see cref="UndoCaptureRequest{TState}.Description"/> is <see langword="null"/>, empty or whitespace-only,
	/// <see cref="UndoCaptureRequest{TState}.Author"/> is empty or whitespace-only,
	/// <see cref="UndoCaptureRequest{TState}.Group"/> belongs to another tracker, or
	/// <see cref="UndoCaptureRequest{TState}.ApplyState"/> is an <c>async</c> method.
	/// </exception>
	/// <remarks>
	/// The question and the claim are one call, as for <see cref="TryBeginGroup"/>.
	/// </remarks>
	public bool TryBeginCapture<TState>(
		UndoCaptureRequest<TState> request,
		[NotNullWhen(true)] out UndoCaptureHandle<TState>? capture,
		[NotNullWhen(false)] out UndoStep? holder
	)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentException.ThrowIfNullOrWhiteSpace(request.Description);
		UndoAuthorKey.ThrowIfBlank(request.Author);

		ArgumentNullException.ThrowIfNull(request.CaptureState);
		ArgumentNullException.ThrowIfNull(request.ApplyState);
		ArgumentNullException.ThrowIfNull(request.Places);

		UndoDelegateEntry.ThrowIfAsyncVoid(request.ApplyState, nameof(request));

		holder = Tracker.TakeCapture(this, request, out UndoOpenChange open);
		capture = holder is null ? Capture(request, open) : null;

		return capture is not null;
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
	/// Both lists are emptied and the saved point is lost, because an undo of an older step
	/// would act on a state that is gone. A spanning step leaves every history it was on, and takes the older steps along
	/// that it lies over there. What an open group holds of this history is dropped with the steps, including a child that
	/// touches other histories too. The remarks of <see cref="RecordBarrier(string, UndoPlaces)"/> say what becomes of the
	/// rest of the group.
	/// </remarks>
	public void RecordBarrier(string description) => RecordBarrier(description, UndoPlaces.Everything);

	/// <summary>
	/// Records a change that cannot be reverted, which ends the steps that touched the same places and leaves the others.
	/// </summary>
	/// <param name="description">
	/// What happened, such as "permanent delete"; the history says "Nothing to undo after" and this text when the list
	/// ends there.
	/// </param>
	/// <param name="places">What the change touched.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only.
	/// </exception>
	/// <exception cref="ArgumentNullException"><paramref name="places"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// The steps that a dropped step lies over leave with it, and so does what an open group or an open capture holds of
	/// the places. The saved point is lost, and nothing merges into a step from before the barrier, whatever its places. As
	/// every record, it is never refused. A step that an undo or a redo runs at that moment leaves when the run ends.
	/// <para>
	/// A group that is open in the flow of the caller counts the change as its own. What it holds of other places stays a
	/// step, whose <see cref="UndoStep.PartWithoutUndo"/> names the barrier. Any other open group that loses a change is no
	/// whole action any more, so the rest of it leaves as well when it commits.
	/// </para>
	/// </remarks>
	public void RecordBarrier(string description, UndoPlaces places)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		ArgumentNullException.ThrowIfNull(places);

		Tracker.RecordBarrier(history: this, description, places);
	}

	/// <summary>
	/// Forgets every step and any barrier, as a host does when it closes the folder or replaces the level
	/// that the history belongs to.
	/// </summary>
	/// <remarks>
	/// The saved point stays where it was, so a host that shows another document marks it with <see cref="MarkSaved"/>
	/// or <see cref="MarkUnsaved"/>. The point is lost where <see cref="MarkSaved"/> would lose it: while an entry of an
	/// undo or a redo works on the history, while a capture is open there or an entry is extended, and while a save is on its
	/// way. A capture that is open leaves no step, because its old state belongs to the document before. An open group with a
	/// change of the history keeps only what it does afterward.
	/// </remarks>
	public void Clear() => Tracker.Change(changes => Timeline.Clear(List, changes));

	/// <summary>
	/// Forgets the steps that sit on this history alone and keeps the spanning ones, as a host does when the last
	/// view of a document closes.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The steps of the undo list and the redo list that no other history shares are disposed, and no other step leaves with
	/// them, except an undone one that was made over one of them, whose redo could never run. The changes stay in the
	/// document without a step, so an undo of an older step at the same places would write over them. It is refused with a
	/// message, and the part of the step in another history is still undone with <see cref="UndoHereOnlyAsync"/>. A step whose
	/// entries compare the content themselves (<see cref="IUndoEntry.ChecksContent"/>) stays and runs in both cases.
	/// </para>
	/// <para>
	/// The document keeps its state, so a history that is at its saved point stays there, and one that dropped a change
	/// which the file does not hold loses the point. Nothing merges into an entry under a change that lost its step. A
	/// capture during which a step was recorded that left commits no step, because its old state is older than that step.
	/// </para>
	/// </remarks>
	public void ClearOwnEntries() => Tracker.Change(changes => Timeline.ClearOwnEntries(List, changes));

	/// <summary>Records the current state as the one that the file holds.</summary>
	/// <remarks>
	/// <para>
	/// Nothing merges into a step that the file holds, so the saved state stays one undo away for every author. That
	/// stays so when the history loses the saved point later.
	/// </para>
	/// <para>
	/// The call is for a host that wrote the file and knows that nothing changed the document since it read it, such as
	/// one whose document store saves. Any other host saves with <see cref="TryBeginSave"/>, which keeps the history in
	/// step with a write that takes time or fails.
	/// </para>
	/// <para>
	/// A document that is read in the middle of a change can hold a half of it. So a call while an entry of an undo or a redo
	/// works on the history, while a capture is open there, while <see cref="TryAmendNewest"/> extends an entry there or while
	/// another save is on its way loses the saved point, and <see cref="IsDirty"/> stays <see langword="true"/> until the
	/// next save.
	/// </para>
	/// </remarks>
	public void MarkSaved() => Tracker.Change(changes => Timeline.Save(List, changes));

	/// <summary>
	/// Begins to save the document, unless a change or another save is in progress. The save counts as failed until
	/// <see cref="UndoSaveHandle.Complete"/> says that the file was written.
	/// </summary>
	/// <param name="description">What another caller hears who is kept out meanwhile, such as "Save".</param>
	/// <param name="save">The save, or <see langword="null"/> when nothing began.</param>
	/// <param name="holder">
	/// The change, the run or the save that is in progress, or <see langword="null"/> when the save began.
	/// </param>
	/// <param name="author">
	/// Who saves, as <see cref="IUndoEntry.Author"/> describes, or <see langword="null"/> for the author that has no name.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the save began; <see langword="false"/> when <paramref name="holder"/> is in progress.
	/// </returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="description"/> is <see langword="null"/>, empty or whitespace-only, or <paramref name="author"/> is
	/// empty or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The save holds everything in the history until <see cref="UndoSaveHandle.EndReading"/>, as a group of
	/// <see cref="TryBeginGroup"/> over <see cref="UndoPlaces.Everything"/> does, so the host reads no half of a change. The
	/// groups that are open in the flow of the caller do not keep it out, whoever opened them. A caller that was kept out
	/// asks again after <see cref="Changed"/>.
	/// </remarks>
	public bool TryBeginSave(
		string description,
		[NotNullWhen(true)] out UndoSaveHandle? save,
		[NotNullWhen(false)] out UndoStep? holder,
		string? author = null
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		UndoAuthorKey.ThrowIfBlank(author);

		holder = Tracker.BeginSave(this, description, author, out save);
		return save is not null;
	}

	/// <summary>Forgets the saved point, as a host does for a document that has no file yet.</summary>
	public void MarkUnsaved()
	{
		Tracker.Change(changes =>
		{
			List.LoseSavedState();
			changes.MarkChanged(List);
		});
	}

	/// <summary>
	/// Extends an entry that the history holds over a change that continued it, so the change adds no step of its own.
	/// </summary>
	/// <param name="entry">
	/// The entry that the change continued: the entry of a step, the last child of a group that holds this history alone, or
	/// the last child of the group that the change is recorded into.
	/// </param>
	/// <param name="extend">
	/// Makes the entry stand for the change as well. It runs once, before the call returns, and only when the history agreed,
	/// because a declined entry must stay as it was.
	/// </param>
	/// <param name="group">
	/// The group that the change is recorded into, as for <see cref="Record"/>, or <see langword="null"/> for the group
	/// that the calling flow has open. The call looks at the steps of the history when no group would receive the change, as
	/// for a closed group.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the entry now covers the change; <see langword="false"/> when the history left
	/// everything as it was, did not call <paramref name="extend"/>, and the caller records the change as an entry of its own.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="entry"/> or <paramref name="extend"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="group"/> belongs to another tracker, or <paramref name="extend"/> is an <c>async</c> method.
	/// </exception>
	/// <remarks>
	/// <para>
	/// It is the amendment that <see cref="IUndoEntry.TryMerge"/> makes for a plain entry,
	/// or for one that cannot merge because its group closed. The change stays inside the places that the history read from
	/// the entry.
	/// </para>
	/// <para>
	/// After <paramref name="extend"/>, the history reads the <see cref="IUndoEntry.Description"/> and the
	/// <see cref="IUndoEntry.EstimatedBytes"/> of the entry again, so the step shows the new text and counts the new size. An
	/// exception that <paramref name="extend"/> throws reaches the caller, and the step then counts as extended, because the
	/// document holds the change. Until the end of the call, the places are held as those of a change in progress.
	/// </para>
	/// <para>
	/// A call made while an undo or a redo runs in the calling flow returns <see langword="false"/>, because the change
	/// belongs to the running entry, and so does a call for a group that a running entry opened. When the open group holds a
	/// child for this history, only the last of them can be extended, and each history of that child is asked. The call
	/// declines in these cases:
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A later change overlaps the places of the entry, whether its step is done, undone or dropped alone, or an open capture
	/// holds one of them, so the entry is not the newest there.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The last save holds the entry as it is, so the saved state stays one undo away. A save that failed or lost its
	/// point counts too.
	/// </description>
	/// </item>
	/// <item>
	/// <description>The history is removed, or its <see cref="MaxDepth"/> is <c>0</c>.</description>
	/// </item>
	/// <item><description>An undo, a merge or another amend uses the entry at this moment.</description></item>
	/// <item>
	/// <description>The step of the entry spans several histories, or no step ends with the entry.</description>
	/// </item>
	/// </list>
	/// </remarks>
	public bool TryAmendNewest(IUndoEntry entry, Action extend, UndoGroup? group = null)
	{
		ArgumentNullException.ThrowIfNull(entry);
		ArgumentNullException.ThrowIfNull(extend);
		UndoDelegateEntry.ThrowIfAsyncVoid(extend, nameof(extend));

		return Tracker.TryAmend(this, entry, extend, group);
	}

	/// <summary>Takes back the newest step, or the newest spanning step across every history it sits on.</summary>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <remarks>
	/// <para>
	/// No finished step of this history lies in the way of the newest one. A spanning step also needs that nothing lies over
	/// it in the other histories, and any step waits for a change in progress that holds one of its places. Otherwise, the
	/// result is <see cref="UndoOutcome.Refused"/> and <see cref="UndoResult.BlockingStep"/> names what is in the way, and
	/// the host chooses between <see cref="UndoHereOnlyAsync"/>, <see cref="Discard"/> and undoing that step first.
	/// </para>
	/// <para>
	/// What lies in the way is asked again when the first entry starts, so a step that another flow recorded while the
	/// entries were checked refuses the call. A change that another flow records at the same places while an entry works
	/// counts as made after it. One that it recorded between two entries of the step is written over by the next one, so it
	/// leaves the history, and the step with it. A flow that takes its places with <see cref="TryBeginGroup"/> or
	/// <see cref="TryBeginCapture"/> before it changes them never meets a run there.
	/// </para>
	/// <para>
	/// A call from inside a run that holds this history, such as one that its entry or its check makes, or that a
	/// handler of an event raised by the entry makes, is refused at once with <see cref="UndoOutcome.Refused"/> and no
	/// entry runs, because it would wait for the run that waits for it. So is a call for a history whose
	/// next step spans a history that such a run holds, and a call from inside a run that such a run started. The
	/// refusal comes before the token is looked at, so a canceled token does not turn it into
	/// <see cref="UndoOutcome.Canceled"/>. A call that the run starts and does not await is refused too, and is not
	/// queued: a flow that does not carry the run, such as one that started under
	/// <see cref="ExecutionContext.SuppressFlow"/>, queues behind the run instead. A call from inside a run for another
	/// history, which another run holds, is refused as well when the two runs could wait for each other, whichever tracker
	/// the history belongs to.
	/// </para>
	/// <para>
	/// The calls on one history run in their order. A call whose step spans several histories waits until all of them are
	/// free, and what is asked of these histories later waits behind it.
	/// </para>
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public ValueTask<UndoResult> UndoAsync(CancellationToken cancellationToken = default) =>
		Tracker.RunAsync(new UndoRunRequest(this, IsRedo: false), cancellationToken);

	/// <summary>Takes back one step that the host chose, under the later steps that touched other places.</summary>
	/// <param name="step">A step of <see cref="UndoSteps"/> of this history.</param>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>
	/// What the call did: <see cref="UndoOutcome.Refused"/> when a later step lies over the step, and
	/// <see cref="UndoOutcome.NothingToApply"/> when the step is undone already or left the history. It never throws for a
	/// token that was canceled.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="step"/> belongs to another history.</exception>
	/// <remarks>
	/// A call from inside a run is refused as <see cref="UndoAsync(CancellationToken)"/> describes.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public ValueTask<UndoResult> UndoAsync(UndoStep step, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(step);
		CheckIsOwn(step);

		return Tracker.RunAsync(new UndoRunRequest(this, IsRedo: false) { Step = step }, cancellationToken);
	}

	/// <summary>Does the step that was undone last again.</summary>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	/// <returns>What the call did; it never throws for a token that was canceled.</returns>
	/// <remarks>
	/// <para>
	/// A spanning step also needs that nothing is in its way in the other histories: no done step that lies over it, and no
	/// undone step that it lies over, which must be redone first.
	/// </para>
	/// <para>
	/// A call from inside a run that holds this history, or whose next redo step spans a history that such a run
	/// holds, is refused at once, before the token is looked at, as <see cref="UndoAsync(CancellationToken)"/> describes.
	/// </para>
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public ValueTask<UndoResult> RedoAsync(CancellationToken cancellationToken = default) =>
		Tracker.RunAsync(new UndoRunRequest(this, IsRedo: true), cancellationToken);

	/// <summary>Does one undone step that the host chose again.</summary>
	/// <param name="step">A step of <see cref="RedoSteps"/> of this history.</param>
	/// <param name="cancellationToken">A token that can cancel the redo.</param>
	/// <returns>
	/// What the call did: <see cref="UndoOutcome.Refused"/> when the step lies over another undone step or a done step lies
	/// over it, and <see cref="UndoOutcome.NothingToApply"/> when the step is done already or left the history. It never
	/// throws for a token that was canceled.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="step"/> belongs to another history.</exception>
	/// <remarks>
	/// A call from inside a run is refused as <see cref="UndoAsync(CancellationToken)"/> describes.
	/// </remarks>
	[SuppressMessage("ApiDesign", "RS0026:Do not add multiple public overloads with optional parameters", Justification = OverloadJustification)]
	public ValueTask<UndoResult> RedoAsync(UndoStep step, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(step);
		CheckIsOwn(step);

		return Tracker.RunAsync(new UndoRunRequest(this, IsRedo: true) { Step = step }, cancellationToken);
	}

	/// <summary>
	/// Undoes the part of a step that belongs to this history and leaves the rest to the other histories.
	/// </summary>
	/// <param name="step">
	/// A step of <see cref="UndoSteps"/> of this history, such as <see cref="UndoResult.Step"/> of an undo that was refused.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the undo.</param>
	/// <returns>
	/// What the call did: <see cref="UndoOutcome.Refused"/> when a later step lies over the part, and
	/// <see cref="UndoOutcome.NothingToApply"/> when the step is undone already or left the history. It never throws for a
	/// token that was canceled.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="step"/> belongs to another history.</exception>
	/// <remarks>
	/// <para>
	/// It is available for a group in which no child ties this history to another history. The other children
	/// stay as a step of each other history, below the steps that blocked them, and a child that touches
	/// several histories keeps them together. A group that ties this history to another through a child is refused,
	/// and so is any other spanning step, because its change cannot be cut.
	/// </para>
	/// <para>
	/// A call from inside a run that holds this history, or a history that the step spans, is refused at once, before the
	/// token is looked at, as <see cref="UndoAsync(CancellationToken)"/> describes.
	/// </para>
	/// </remarks>
	public ValueTask<UndoResult> UndoHereOnlyAsync(UndoStep step, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(step);
		CheckIsOwn(step);

		return Tracker.RunAsync(new UndoRunRequest(this, IsRedo: false) { Step = step, IsHereOnly = true }, cancellationToken);
	}

	/// <summary>
	/// Drops a step from every history it spans without running it, so the document keeps what it changed, and describes the
	/// loss where the lists then end.
	/// </summary>
	/// <param name="step">
	/// A step of <see cref="UndoSteps"/> of this history, such as <see cref="UndoResult.Step"/> of an undo that was refused.
	/// </param>
	/// <param name="description">What the host did, which <see cref="BarrierDescription"/> then answers.</param>
	/// <exception cref="ArgumentNullException"><paramref name="step"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="step"/> belongs to another history, or <paramref name="description"/> is <see langword="null"/>, empty
	/// or whitespace-only.
	/// </exception>
	/// <remarks>
	/// The older steps that it lies over leave too, because they were made for the state it changed: every older step when
	/// no step names its places. The steps above it stay, and the redo list stays. The call does nothing when the step is
	/// undone already, left the history or is still in progress.
	/// </remarks>
	public void Discard(UndoStep step, string description)
	{
		ArgumentNullException.ThrowIfNull(step);
		ArgumentException.ThrowIfNullOrWhiteSpace(description);
		CheckIsOwn(step);

		Tracker.Discard(step, description);
	}

	internal void SetKeyLocked(object key) => Volatile.Write(ref _key, key);

	internal UndoStep? Next(bool redo, UndoAuthorKey? author)
	{
		lock (Gate)
			return List.Choose(redo, author)?.StepIn(List);
	}

	internal IReadOnlyList<UndoStep> Steps(bool redo, UndoAuthorKey? author)
	{
		lock (Gate)
			return [.. List.List(redo, author).Select(node => node.StepIn(List))];
	}

	internal void RaiseChanged() => Tracker.Host.Raise(Changed, sender: this);

	internal void RaiseStepChanged(StepChangedEventArgs args) => Tracker.Host.Raise(StepChanged, sender: this, args);

	private void CheckIsOwn(UndoStep step)
	{
		if (step.History != this)
			throw new ArgumentException("The step belongs to another history.", nameof(step));
	}

	// The places are held before the state is read, so no other change in progress can slip between the two.
	private UndoCaptureHandle<TState> Capture<TState>(UndoCaptureRequest<TState> request, UndoOpenChange open)
	{
		try
		{
			TState before = request.CaptureState();
			Tracker.EndReading(open);

			return new UndoCaptureHandle<TState>(this, request, open, before);
		}
		catch
		{
			Tracker.EndUnchanged(open);
			throw;
		}
	}
}
