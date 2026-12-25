using System.Diagnostics;

namespace Nickelony.Toolkit.Undo;

/// <summary>
/// The rules of the lists: which step may be undone or redone, which steps a new one ends, which steps leave together and
/// which steps become one.
/// </summary>
/// <remarks>
/// <para>
/// One timeline numbers the changes of all histories of a tracker. A step <em>lies over</em> another one when, in one
/// history, one of its changes came later than a change of the other and their places overlap. Every rule asks that one
/// question:
/// </para>
/// <list type="number">
/// <item><description>A done step can be undone when no done step lies over it.</description></item>
/// <item>
/// <description>
/// An undone step can be redone when it lies over no other undone step and no done step lies over it.
/// </description>
/// </item>
/// <item>
/// <description>
/// A record ends the undone steps of its author, and those of others that it overlaps, in the histories it is on.
/// </description>
/// </item>
/// <item>
/// <description>
/// A done step that leaves takes the steps along that it lies over, done or undone, because the document keeps its change.
/// An undone step that leaves takes the undone steps along that lie over it. A step that leaves alone keeps the done ones
/// under it, but no undone ones, whose redo would write over what it leaves behind.
/// </description>
/// </item>
/// <item><description>Steps that lie over each other in a circle become one step.</description></item>
/// <item><description>A failure ends every step that it overlaps, and the saved point.</description></item>
/// </list>
/// <para>
/// Whatever the timeline is told takes effect in that call, so the lists are always the order of everything told so far. The
/// caller holds the lock of the tracker, no method here calls code of the host, and the change set collects what is to
/// dispose, to announce and to report once the lock is released.
/// </para>
/// </remarks>
internal sealed class UndoTimeline
{
	private readonly UndoLedger _ledger;

	private long _number;

	internal UndoTimeline() => _ledger = new UndoLedger(Activity);

	/// <summary>What is in progress, whose places the caller takes and frees there.</summary>
	internal UndoActivity Activity { get; } = new();

	// ---- What lies in the way.

	/// <summary>
	/// Finds the step to undo or to redo first before a step can be undone or redone, or the change in progress to wait for.
	/// </summary>
	/// <remarks>
	/// What lies in the way can wait for another step itself, also in another history, so the answer is the end of that way:
	/// a step that nothing keeps from running, something in progress, or a step that nothing makes ready again.
	/// </remarks>
	/// <param name="node">The step, which is on the lists or stands for changes that no list holds yet.</param>
	/// <param name="caller">What the call has open itself, whose places are free to it.</param>
	/// <param name="whole">
	/// The step or the group that <paramref name="node"/> is a part of, which is not in its own way, or
	/// <see langword="null"/> for none.
	/// </param>
	internal UndoStep? FindBlockingStep(UndoNode node, UndoCallContext caller, object? whole = null)
	{
		UndoStep? blocking = FindNextBlockingStep(node, caller, whole);
		HashSet<UndoNode> passed = [node];

		while (blocking?.Node is { ForgottenIn: null } next && passed.Add(next) && FindNextBlockingStep(next, caller, whole) is { } further)
		{
			// Two steps can lie over each other while the entries of one are in use, so the way can come around.
			if (further.Node is { } reached && passed.Contains(reached))
				break;

			blocking = further;
		}

		return blocking;
	}

	/// <summary>Finds what lies directly in the way of a step.</summary>
	private UndoStep? FindNextBlockingStep(UndoNode node, UndoCallContext caller, object? whole)
	{
		// Nothing that somebody runs first helps while the host lets nothing run there.
		if (Activity.FindBlock(node, caller) is { } block)
			return block.ToStep();

		foreach (UndoStepList list in node.Lists)
		{
			IEnumerable<UndoNode> over = list.DoneSince(node.First).Where(other => other != node && other != whole && other.LiesOver(node, list));

			// A redo in use leaves at the end of the use, once a record ended it.
			Debug.Assert(node is { IsDone: true } or { Pin.IfUndone: not null } || !over.Any(), "A record ends the redo of the steps under it.");

			UndoNode? blocking = node.IsDone ? Choose(over) : list.Undone.LastOrDefault(other => other != node && node.LiesOver(other, list));

			if (blocking is not null)
				return blocking.ShownNear(list);

			if (Activity.FindHolder(node, list, caller, whole) is { } holder)
				return holder.StepIn(list);
		}

		return null;

		// One that never runs again is the news, because the others in the way do not help.
		static UndoNode? Choose(IEnumerable<UndoNode> steps)
		{
			UndoNode? first = null;

			foreach (UndoNode step in steps)
			{
				if (step.ForgottenIn is not null)
					return step;

				first ??= step;
			}

			return first;
		}
	}

	// ---- Changes in progress.

	/// <summary>Begins a block, which a removed history needs no more.</summary>
	internal void Begin(UndoBlock block, UndoChangeSet changes)
	{
		if (block.List.IsRemoved)
			return;

		Activity.Begin(block);
		MarkBlocked(block, changes);
	}

	/// <summary>Ends a block, unless it ended already.</summary>
	internal void End(UndoBlock block, UndoChangeSet changes)
	{
		if (Activity.End(block))
			MarkBlocked(block, changes);
	}

	/// <summary>Tells every history that shows a step of the block that the step can run now, or that it cannot.</summary>
	private static void MarkBlocked(UndoBlock block, UndoChangeSet changes)
	{
		changes.MarkChanged(block.List);

		foreach (UndoNode node in block.List.Done.Concat(block.List.Undone).Where(block.Holds))
			Array.ForEach(node.Lists, changes.MarkChanged);
	}

	/// <summary>Begins a capture, whose old state is read next.</summary>
	internal void BeginCapture(UndoOpenChange capture)
	{
		capture.Began = NextNumber();
		capture.Reader = Environment.CurrentManagedThreadId;
	}

	/// <summary>Notes that a capture has read the old state, so what was recorded until now lies under it.</summary>
	internal void EndReading(UndoOpenChange capture)
	{
		capture.Began = NextNumber();
		capture.Reader = null;
	}

	/// <summary>
	/// Notes that a capture reads the state at its end now. It holds its places until <see cref="Close"/>, so a change
	/// that is put back in between cannot pass as one that it did not see.
	/// </summary>
	internal static void BeginEnd(UndoOpenChange capture)
	{
		capture.Reader = Environment.CurrentManagedThreadId;
		capture.IsEnding = true;
	}

	/// <summary>
	/// Frees the places of a change that ended, and tells the histories that it took them in, so a caller that waits for a
	/// place asks again.
	/// </summary>
	internal void Close(UndoOpenChange open, UndoChangeSet changes)
	{
		if (!Activity.Close(open))
			return;

		foreach ((UndoStepList list, _) in open.Taken)
			changes.MarkChanged(list);

		open.ReleaseTaken();
	}

	/// <summary>
	/// Ends a capture whose old state is in the document again. A save that read the document meanwhile can hold a half
	/// of it.
	/// </summary>
	internal void EndEqual(UndoOpenChange capture, UndoChangeSet changes)
	{
		foreach ((UndoStepList list, _) in capture.Taken)
			list.Touch();

		Close(capture, changes);
	}

	/// <summary>
	/// Ends the history at the places of a capture whose change is in the document and leaves no step, as a barrier does.
	/// </summary>
	/// <param name="capture">The capture.</param>
	/// <param name="group">The group that the change belongs to, or <see langword="null"/> for none.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void EndFailed(UndoOpenChange capture, UndoOpenChange? group, UndoChangeSet changes)
	{
		UndoLoss loss = EndAt(capture, FindLoss(capture));

		foreach ((UndoStepList list, UndoPlaces places) in capture.Taken)
			Bar(list, places, capture.Description, loss, changes);

		group?.Lose(loss, capture.Taken.Select(taken => taken.List));
		Close(capture, changes);
	}

	/// <summary>
	/// Whether something else came over the places of a capture since it began, so its old state in the document does
	/// not show that the capture changed nothing. A capture that began inside and is still open counts, because its old
	/// state can hold a half of this change, and so does one that another thread reads a state for at this moment.
	/// </summary>
	internal bool IsTouched(UndoOpenChange capture) =>
		FindLoss(capture) is not null
		|| capture is not { Began: { } began }
		|| capture.Taken.Any(taken =>
			ChangesSince(taken.List.DoneSince(began), taken.List, taken.Places, began).Any() || Activity.HasCaptureSince(taken.List, taken.Places, began)
		);

	/// <summary>
	/// Makes a group that closed one step of the histories that it touched. A step leaves as a whole, so what a group still
	/// holds of an action that lost a part leaves here as well.
	/// </summary>
	internal void Commit(UndoOpenChange group, UndoChangeSet changes)
	{
		Close(group, changes);

		if (group.TakeOutBroken() is { } broken)
			Enter(broken.Step, broken.Loss);

		if (group.Changes.Count > 0)
			Enter(group.ToNode(), loss: null);

		group.Release();

		void Enter(UndoNode step, UndoLoss? loss)
		{
			_ledger.EndRedo(step, extended: null, changes);
			_ledger.Enter(step, loss, changes);
		}
	}

	// ---- New changes.

	/// <summary>Takes in one change that was made, as a step of its own or into an open group.</summary>
	/// <param name="change">The change, on the lists of every history that it touched, which gets its number here.</param>
	/// <param name="group">The group that collects it, or <see langword="null"/> for a step of its own.</param>
	/// <param name="capture">The capture that the change ends, or <see langword="null"/> for none.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <returns>
	/// The question that the entry of the host has to answer before the record is done, or <see langword="null"/> for none.
	/// </returns>
	internal UndoMergeQuestion? Record(UndoChange change, UndoOpenChange? group, UndoOpenChange? capture, UndoChangeSet changes)
	{
		if (capture is not null && FindLoss(capture) is not null)
		{
			EndFailed(capture, group, changes);
			changes.Dispose(change);

			return null;
		}

		change.Last = NextNumber();
		change.First = capture?.Began ?? change.Last;

		if (capture is not null)
			Close(capture, changes);

		// A removed history takes no part any more, so the others say what becomes of the change.
		UndoStepList[] lists = [.. change.Lists.Where(list => !list.IsRemoved)];

		if (lists.Length > 0)
			change.Lists = lists;

		Activity.CoverReaders(change);
		Note(change, changes);

		if (lists.Length == 0)
		{
			UndoLoss loss = new(UndoDropKind.Cleared, "a history of it was removed");

			group?.Lose(loss, change.Lists);
			_ledger.Leave([new UndoNode(change)], loss, changes);

			return null;
		}

		if (group is not null)
		{
			group.Collect(change);
			return null;
		}

		UndoNode step = new(change);
		UndoNode? target = FindMergeTarget(change, out UndoPlaces places);

		_ledger.EndRedo(step, extended: null, changes);

		if (target is not null)
			return Ask(target, change, places);

		_ledger.Enter(step, loss: null, changes);
		return null;
	}

	/// <summary>Ends a record with the answer of the older entry.</summary>
	/// <param name="question">The question that the record asked.</param>
	/// <param name="merged">
	/// What the older entry says about itself now that it stands for both changes, or <see langword="null"/> when it
	/// does not.
	/// </param>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <returns>The change that stands for the record now, which can have left with its step.</returns>
	internal UndoChange Answer(UndoMergeQuestion question, UndoEntryDescriptor? merged, UndoChangeSet changes)
	{
		(UndoNode step, UndoChange newer, UndoPlaces places, UndoOpenChange open) = question;
		UndoLoss? loss = open.Pin?.IfDone;

		_ = Activity.Close(open);

		if (merged is not null)
		{
			foreach (UndoStepList list in newer.Lists)
				list.Fold(newer);

			question.Older.DoubtIn(newer.BlindIn);

			// The entry holds both changes, so what ended one of them ends the other.
			if (loss is not null)
				step.Pin?.Lose(loss);

			_ledger.Extend(step, question.Older, places, newer.Last, merged, changes);
			changes.Dispose(newer);
		}
		else if (loss is not null)
			_ledger.Leave([new UndoNode(newer)], loss, changes);
		else
			_ledger.Enter(new UndoNode(newer), loss: null, changes);

		_ledger.EndUse(step, changes);
		return merged is null ? newer : question.Older;
	}

	/// <summary>
	/// Lets the last change of a step or of an open group take in one that continued it, unless the last save holds the
	/// change or a later one overlaps it.
	/// </summary>
	/// <param name="list">The history that the change went on in.</param>
	/// <param name="group">The group that would collect it, or <see langword="null"/> for a step of its own.</param>
	/// <param name="entry">The entry that takes it in.</param>
	/// <param name="changes">The changes that the caller completes after <see cref="EndAmend"/>.</param>
	/// <returns>
	/// The change in progress, which <see cref="EndAmend"/> ends, or <see langword="null"/> when everything stays as it was.
	/// </returns>
	internal UndoAmendment? BeginAmend(UndoStepList list, UndoOpenChange? group, IUndoEntry entry, UndoChangeSet changes)
	{
		// A group that holds nothing of this history leaves its steps as they are, and commits later with a later change. A
		// removed history and one with no depth hold no step, so nothing is found there.
		UndoChange? change = group?.Changes.LastOrDefault(one => one.IsOn(list));
		UndoNode? step = change is null ? list.Done.LastOrDefault(node => !node.IsSpanning && ReferenceEquals(node.Changes[^1].Entry, entry)) : null;

		change ??= step?.Changes[^1];

		if (change is null || !ReferenceEquals(change.Entry, entry) || change.IsExtending || step?.Pin is not null || !CanGrow(change))
			return null;

		UndoOpenChange open = new(change.Description, change.Author) { IsAmendment = true };

		foreach (UndoStepList one in change.Lists)
			Activity.Hold(open, one, change.Places);

		if (step is not null)
		{
			Activity.Pin(step);
			_ledger.EndRedo(step, change, changes);
		}

		change.IsExtending = true;
		Touch(change);

		return new UndoAmendment(change, NextNumber(), step, step is null ? group : null, open);
	}

	/// <summary>Ends an amendment with what the entry says about itself now that it stands for both changes.</summary>
	internal void EndAmend(UndoAmendment amendment, UndoEntryDescriptor descriptor, UndoChangeSet changes)
	{
		(UndoChange change, long last, UndoNode? step, UndoOpenChange? group, UndoOpenChange open) = amendment;
		_ = Activity.Close(open);
		change.IsExtending = false;

		// The group of the change can have become a step meanwhile, and a barrier can have taken the change out of it.
		if ((step ?? FindDone(change)) is { } holder)
			_ledger.Extend(holder, change, change.Places, last, descriptor, changes);
		else
			change.Extend(change.Places, last, descriptor);

		group?.Update(change);

		if (change.OwesDisposal)
			changes.Dispose(change);

		if (step is not null)
			_ledger.EndUse(step, changes);
	}

	// ---- Runs.

	/// <summary>Holds the places of a run, and keeps its step where it is until the run ended.</summary>
	internal void Begin(UndoPlayback run)
	{
		Activity.Begin(run);

		if (run.Step is { } step)
			Activity.Pin(step);

		if (run.Group is { } group)
			group.Pin = new UndoPin();
	}

	/// <summary>
	/// Notes that the next entry of a run is called now. What was recorded over its change since the run began is under the
	/// run now, and a record in the turn comes after it.
	/// </summary>
	/// <remarks>
	/// The first turn cuts the part of the run off its step, so the rest is a step of the other histories that they can undo
	/// meanwhile. The histories of the run have unsaved changes from there on.
	/// </remarks>
	/// <param name="run">The run.</param>
	/// <param name="change">The change whose entry is called.</param>
	/// <param name="changes">The changes, which the caller completes before it calls the entry.</param>
	internal void BeginTurn(UndoPlayback run, UndoChange change, UndoChangeSet changes)
	{
		_ = run.Ahead.Dequeue();

		if (run.HasTurned)
			Overrun(run, change, changes);
		else
		{
			foreach (UndoStepList list in run.Part.Lists.Where(list => !IsDirty(list)))
				changes.MarkChanged(list);

			Cut(run, changes);
			run.FreeUntil = NextNumber();
		}

		run.Turning = change;
	}

	/// <summary>
	/// Notes that the entry ended, which leaves the open captures at its places with an old state that nothing leads back to.
	/// </summary>
	internal void EndTurn(UndoPlayback run)
	{
		if (run.Turning is not { } change)
			return;

		foreach (UndoStepList list in change.Lists)
			Activity.Cover(list, change.Places, before: long.MaxValue, () => TurnLoss(run));

		run.Turning = null;
	}

	/// <summary>Notes how the last run of a step ended, for a host that offers a way past a refused undo.</summary>
	internal static void NoteRun(UndoStep step, bool isRefusedUndo)
	{
		if (step.Node is { } node)
			node.WasRefused = isRefusedUndo;
	}

	/// <summary>Moves a step whose entries ran to the steps of its new state.</summary>
	/// <param name="run">The run, which ends here.</param>
	/// <param name="gone">The changes that did not run, because their entries can never run again.</param>
	/// <param name="canRedo">Whether each entry that was undone can be done again.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Move(UndoPlayback run, IReadOnlySet<UndoChange> gone, bool canRedo, UndoChangeSet changes)
	{
		if (run.Step is not { } step)
			return;

		if (gone.Count > 0)
			run.Step = step = _ledger.Reduce(step, gone, UndoLoss.OfGone(gone), changes);

		step.IsDone = run.IsRedo;

		TurnChanges(step, changes);

		foreach (UndoStepList list in step.Lists)
		{
			list.Move(step);

			// The run ended what each author did in one go. A step under the newest one can become the newest later.
			list.Seal(step.Authors);
		}

		changes.Report(step, run.IsRedo ? UndoStepChangeKind.Redone : UndoStepChangeKind.Undone);

		End(run, changes, own: step.IsDone || (canRedo && step.HasWayBack) ? null : new UndoLoss(UndoDropKind.RedoEnded, "a step under it cannot be done again"));
	}

	/// <summary>Drops the step of a run whose entries can all never run again, and nothing with it.</summary>
	internal void Drop(UndoPlayback run, UndoChangeSet changes)
	{
		Cut(run, changes);
		End(run, changes, own: UndoLoss.OfGone(run.Part.Changes));
	}

	/// <summary>Ends the places of a run that failed in each of its histories, because it may have damaged them.</summary>
	internal void Fail(UndoPlayback run, UndoChangeSet changes)
	{
		Cut(run, changes);

		string description = $"the failed {run.Name}";
		UndoLoss loss = EndAt(run.Part.Lists, description, UndoDropKind.Failed);

		foreach (UndoStepList list in run.Part.Lists)
			Bar(list, run.Part.StepIn(list).Places, description, loss, changes);

		End(run, changes, own: run.Step?.Pin?.IfDone);
	}

	/// <summary>
	/// Ends a run that changed nothing, whose step stays as it was, and tells the histories that its places are free again.
	/// </summary>
	internal void Abandon(UndoPlayback run, UndoChangeSet changes)
	{
		foreach (UndoStepList list in run.Part.Lists)
			changes.MarkChanged(list);

		// The parts are one step again only while nobody touched one of them. Another flow can have taken the rest back meanwhile, and a
		// history that forgot its own steps forgot the part alone, which must not take the rest along.
		if (
			run is { Step: { Pin.IfDone: not { IsAlone: true } } step, Rest.Length: > 0 }
			&& run.Rest.All(part => part is { IsListed: true, IsDone: true, Pin: null })
		)
		{
			run.Step = UndoNode.Whole([step, .. run.Rest]);
			_ledger.Exchange([step, .. run.Rest], [run.Step], changes);
			run.Rest = [];
		}

		End(run, changes);
	}

	/// <summary>Ends a group whose entries were taken back, or were not and stay as the step that a commit makes.</summary>
	/// <param name="run">The run.</param>
	/// <param name="outcome">How it ended.</param>
	/// <param name="gone">The changes that leave the group, because their entries can never run again.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void EndRevert(UndoPlayback run, UndoOutcome outcome, IReadOnlySet<UndoChange> gone, UndoChangeSet changes)
	{
		if (run.Group is not { } group)
			return;

		if (outcome == UndoOutcome.Failed)
			Fail(run, changes);

		Activity.End(run);
		UndoLoss? loss = outcome == UndoOutcome.Applied ? new UndoLoss(UndoDropKind.RedoEnded, "a change under it was taken back") : group.Pin?.IfDone;

		group.Pin = null;

		if (gone.Count > 0)
		{
			UndoLoss end = UndoLoss.OfGone(gone);

			if (group.TakeOut(gone.Contains, end, since: 0) is { } left)
				_ledger.Leave([left], end, changes);
		}

		if (loss is null)
		{
			Commit(group, changes);
			return;
		}

		Close(group, changes);

		UndoNode part = run.Part.Without(gone);

		if (outcome == UndoOutcome.Applied)
		{
			part.IsDone = false;
			TurnChanges(part, changes);
		}
		else
			group.Lose(loss, part.Lists);

		_ledger.Leave([part], loss, changes);
		group.Release();
	}

	// ---- Steps that leave.

	/// <summary>
	/// Drops a step at the wish of the host, and lets its histories say so where their lists then end.
	/// </summary>
	internal void Discard(UndoNode node, string description, UndoChangeSet changes) =>
		_ledger.Leave([node], EndAt(node.Lists, description, UndoDropKind.Discarded), changes);

	/// <summary>Changes how many steps of each author a history keeps.</summary>
	internal void ChangeDepth(UndoStepList list, int maxDepth, UndoChangeSet changes)
	{
		if (list.MaxDepth != maxDepth)
			_ledger.ChangeDepth(list, maxDepth, changes);
	}

	/// <summary>Drops the steps that a history shares with no other, and nothing with them.</summary>
	/// <remarks>
	/// A run on its way writes over what lies over the rest of its changes, whatever the history forgets, so these steps end
	/// here as they would when the entries are called.
	/// </remarks>
	internal void ClearOwnEntries(UndoStepList list, UndoChangeSet changes)
	{
		foreach (UndoPlayback run in Activity.RunningOn(list))
		{
			changes.RequestedBy = run.RequestedBy;

			foreach (UndoChange change in run.Ahead)
				Overrun(run, change, changes);

			changes.RequestedBy = null;
		}

		UndoLoss loss = new(UndoDropKind.Cleared, "a history forgot its own steps") { IsAlone = true, IsForgotten = true };

		_ledger.Leave([.. list.Done.Concat(list.Undone).Where(node => !node.IsSpanning)], loss, changes);
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Takes in a change without a way back, which ends the steps that it overlaps and what open groups hold of its places.
	/// </summary>
	/// <param name="list">The history that the change was made in.</param>
	/// <param name="places">What it changed.</param>
	/// <param name="description">What happened, which the history shows once its undo list is empty.</param>
	/// <param name="group">The group that the change belongs to, or <see langword="null"/> for none.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Bar(UndoStepList list, UndoPlaces places, string description, UndoOpenChange? group, UndoChangeSet changes)
	{
		UndoLoss loss = EndAt([list], description, UndoDropKind.Barrier);
		UndoNode? own = group?.Bar(new UndoBarrierDescriptor(list, description), loss, change => change.Touches(places, list));

		if (own is not null)
			_ledger.Leave([own], loss, changes);

		Bar(list, places, description, loss, changes);
	}

	/// <summary>
	/// Drops every step of a history and what open groups hold of it. The document can be another one from now on, so no
	/// open capture leads back, and a save that is on its way holds the old one.
	/// </summary>
	internal void Clear(UndoStepList list, UndoChangeSet changes)
	{
		UndoLoss loss = new UndoLoss(UndoDropKind.Cleared, "a history was cleared") { IsCleared = true }.At([list], description: null);

		_ledger.Leave([.. list.Done, .. list.Undone, .. Activity.TakeOutCleared(list, loss)], loss, changes);
		Activity.Cover(list, UndoPlaces.Everything, before: long.MaxValue, () => loss);

		if (list.PendingSave is not null || Activity.IsChanging(list))
			list.LoseSavedState();

		list.BarrierDescription = null;
		changes.MarkChanged(list);
	}

	// ---- What the file holds.

	/// <summary>
	/// Notes that the file holds the document as it is now, which says nothing while the entries of a run or a capture change
	/// the document, because the file can then hold a half of the change, and nothing while another save writes the file.
	/// </summary>
	internal void Save(UndoStepList list, UndoChangeSet changes)
	{
		list.Save(isExact: list.PendingSave is null && !Activity.IsChanging(list));
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Whether the document of a history can hold anything else than the file: other changes are done, a save is on its way
	/// or the entries of a run work.
	/// </summary>
	internal bool IsDirty(UndoStepList list) => list.IsDirty || Activity.IsRunning(list);

	/// <summary>Whether a history holds a step, or something in progress has a part in it.</summary>
	/// <remarks>A save holds the places of the history only while the host reads, and it is in progress until the file is written.</remarks>
	internal bool IsInUse(UndoStepList list) =>
		list.Done.Count > 0 || list.Undone.Count > 0 || list.PendingSave is not null || Activity.IsInUse(list);

	/// <summary>Begins a save, which holds everything while the host reads the document.</summary>
	/// <returns>What is in progress in the history, or <see langword="null"/> when the save began.</returns>
	internal UndoStep? BeginSave(UndoSaveState save, UndoCallContext caller, UndoChangeSet changes)
	{
		UndoStepList list = save.List;

		if (list.PendingSave is { } other)
			return other.ToStep();

		if (Activity.Take(save.Content, list, UndoPlaces.Everything, caller) is { } holder)
			return holder;

		if (!IsDirty(list))
			changes.MarkChanged(list);

		list.PendingSave = save;
		return null;
	}

	/// <summary>
	/// Takes the state that the host has read as the saved one, unless something changed the document meanwhile, and
	/// frees the history.
	/// </summary>
	internal void EndReading(UndoSaveState save, UndoChangeSet changes)
	{
		if (!save.IsReading)
			return;

		save.IsReading = false;

		save.List.Save(isExact: save.List.Revision == save.Revision && !Activity.IsChanging(save.List));
		Close(save.Content, changes);
	}

	/// <summary>Ends a save, whose state is only the saved one when the file was written.</summary>
	internal void EndSave(UndoSaveState save, bool isWritten, UndoChangeSet changes)
	{
		UndoStepList list = save.List;

		if (list.PendingSave != save)
			return;

		EndReading(save, changes);

		if (!isWritten)
			list.LoseSavedState();

		list.PendingSave = null;
		changes.MarkChanged(list);
	}

	/// <summary>The loss of what leaves because its histories end at something, which they then name.</summary>
	private static UndoLoss EndAt(IEnumerable<UndoStepList> lists, string description, UndoDropKind kind) =>
		new UndoLoss(kind, $"a history ended at {description}").At(lists, description);

	/// <summary>
	/// The loss of the steps that a capture lies over which leaves no step. It is the capture that ends its histories there,
	/// except where something that ended over the capture before has a text of its own.
	/// </summary>
	private static UndoLoss EndAt(UndoOpenChange capture, UndoLoss? covering)
	{
		IEnumerable<UndoStepList> lists = capture.Taken.Select(taken => taken.List);
		string? barrier = lists.Select(list => covering?.BarrierDescriptions.GetValueOrDefault(list)).FirstOrDefault(text => text is not null);
		string failed = $"\"{capture.Description}\"";

		return new UndoLoss(UndoDropKind.Barrier, covering?.Cause ?? $"{failed} could not be recorded").At(
			lists,
			barrier ?? $"{failed}, which could not be recorded"
		);
	}

	private static UndoLoss TurnLoss(UndoPlayback run) =>
		new UndoLoss(UndoDropKind.Barrier, $"the {run.Name} changed the same place in the meantime").At(run.Part.Lists, $"the {run.Name}");

	/// <summary>
	/// Notes in the histories of a change that the document holds it now. An entry that works at its places can write
	/// before or after it, so nothing tells what the document holds there.
	/// </summary>
	private void Note(UndoChange change, UndoChangeSet changes)
	{
		foreach (UndoStepList list in change.Lists)
		{
			bool wasDirty = list.IsDirty;
			list.Turn(change);

			if (Activity.IsWorkedOn(list, change.Places))
			{
				change.BlindTo(list);
				list.LoseSavedState();
			}

			if (list.IsDirty != wasDirty)
				changes.MarkChanged(list);
		}
	}

	/// <summary>Notes that a change went on in the document of each of its histories.</summary>
	private static void Touch(UndoChange change)
	{
		foreach (UndoStepList list in change.Lists)
			list.Touch();
	}

	/// <summary>Notes that the entries of a step ran, whose state says in which direction.</summary>
	private void TurnChanges(UndoNode node, UndoChangeSet changes)
	{
		foreach (UndoChange change in node.Changes)
		{
			foreach (UndoStepList list in change.Lists)
			{
				list.Turn(change);
				changes.MarkChanged(list);

				// The file can hold what the document held there before, and the lists describe another state.
				if (change.Settle(list))
					list.LoseSavedState();

				if (!node.IsDone && change.BlindIn.Contains(list))
					DoubtUnder(change, list);
			}
		}
	}

	/// <summary>
	/// Notes that the undo of a change wrote a state that may not be the one which the changes under it had left.
	/// </summary>
	private void DoubtUnder(UndoChange change, UndoStepList list)
	{
		foreach (UndoChange under in list.Done.SelectMany(node => node.Changes).Concat(Activity.OpenChanges).Where(change.LiesOver))
			under.DoubtIn([list]);
	}

	private long NextNumber() => ++_number;

	/// <summary>Finds the done step that holds a change.</summary>
	private static UndoNode? FindDone(UndoChange change) =>
		change.Lists.SelectMany(list => list.DoneSince(change.First - 1)).FirstOrDefault(node => node.Changes.Contains(change));

	/// <summary>
	/// Finds why the old state of a capture leads nowhere, or <see langword="null"/> while it leads back.
	/// </summary>
	private UndoLoss? FindLoss(UndoOpenChange capture) => capture.CoveredBy ?? (Activity.FindTurn(capture) is { } run ? TurnLoss(run) : null);

	/// <summary>
	/// Finds the changes of some places that came after a number, in the given steps and in the open groups.
	/// </summary>
	private IEnumerable<UndoChange> ChangesSince(IEnumerable<UndoNode> steps, UndoStepList list, UndoPlaces places, long number) => steps
		.SelectMany(node => node.Changes)
		.Where(change => change.Last > number)
		.Concat(Activity.OpenChangesSince(number))
		.Where(change => change.Touches(places, list));

	/// <summary>Cuts the part of a run off its step, which leaves the rest as a step of the other histories.</summary>
	private void Cut(UndoPlayback run, UndoChangeSet changes)
	{
		if (run.Step is not { } whole || whole == run.Part)
			return;

		// The part runs now, and nobody has asked for the rest alone.
		whole.WasRefused = false;

		run.Rest = [.. whole.Partition().Where(set => !set.Any(run.Part.Lists.Contains)).Select(whole.PartOn)];
		_ledger.Exchange([whole], [run.Part, .. run.Rest], changes);

		run.Step = run.Part;

		if (run.Part.Pin?.IfDone is { } loss)
			_ledger.Leave(run.Rest, loss, changes);
	}

	/// <summary>
	/// Finds the step that a new change could merge into: the newest one of its author, unless a later change overlaps what
	/// the step would then hold.
	/// </summary>
	private UndoNode? FindMergeTarget(UndoChange newer, out UndoPlaces places)
	{
		UndoStepList list = newer.Lists[0];
		places = newer.Places;

		if (!newer.CanMerge || list.Choose(redo: false, new UndoAuthorKey(newer.Author)) is not { IsGroup: false, IsSealed: false, Pin: null } newest)
			return null;

		UndoChange older = newest.Changes[0];

		// A merge into an entry under a change that stays without a step would reach under that change. A capture that began before the older
		// entry holds the older state of the two, which the merge would throw away.
		if (!older.CanMerge || older.IsCovered || newer.First < older.Last)
			return null;

		places = UndoPlaces.Union([older.Places, newer.Places]);

		return list.IsSaved(older) || IsFollowed(older, places, list) ? null : newest;
	}

	private UndoMergeQuestion Ask(UndoNode step, UndoChange newer, UndoPlaces places)
	{
		UndoOpenChange open = new(newer.Description, newer.Author) { Pin = new UndoPin() };

		open.Collect(newer);
		Activity.Hold(open, newer.Lists[0], places);
		Activity.Pin(step);

		return new UndoMergeQuestion(step, newer, places, open);
	}

	/// <summary>Whether a change can stand for one that continues it at the same places.</summary>
	private bool CanGrow(UndoChange change) =>
		!change.IsCovered && change.Lists.All(list => !list.IsSaved(change) && !IsFollowed(change, change.Places, list));

	/// <summary>Whether another change of the places came after a change began, so the change can take in no more.</summary>
	private bool IsFollowed(UndoChange change, UndoPlaces places, UndoStepList list) =>
		Activity.IsCaptured(list, places) || ChangesSince(list.Since(change.First), list, places, change.First).Any(other => other != change);

	/// <summary>Ends a run, and brings its step and what it cut off it under the rules of the lists again.</summary>
	/// <param name="run">The run.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <param name="own">Why the run itself ends its step, or <see langword="null"/> when it does not.</param>
	private void End(UndoPlayback run, UndoChangeSet changes, UndoLoss? own = null)
	{
		Activity.End(run);

		if (run.Step is { } step)
			_ledger.EndUse(step, changes, own);

		foreach (UndoNode rest in run.Rest)
			_ledger.Settle(rest, changes);
	}

	/// <summary>Whether something that came after a number lies over a change of a run.</summary>
	private bool IsUnder(UndoPlayback run, long since) => run.Part.Lists.Any(list =>
		list.DoneSince(since).Any(node => node != run.Step && node.LiesOver(run.Part, list))
		|| Activity.OpenChangesSince(since).Any(change => run.Part.LiesUnder(change, list))
	);

	private void Bar(UndoStepList list, UndoPlaces places, string description, UndoLoss loss, UndoChangeSet changes)
	{
		_ledger.Leave([new UndoNode(UndoChange.CreateBarrier(list, places, description, NextNumber()))], loss, changes);

		// An entry merged now would reach under the change that stays.
		list.Seal();

		list.LoseSavedState();
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Ends what was recorded over a change that an entry of a run is about to change, because the entry writes over it. The
	/// step of the run lies under that, so it leaves with it.
	/// </summary>
	/// <param name="run">The run.</param>
	/// <param name="change">The change.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	private void Overrun(UndoPlayback run, UndoChange change, UndoChangeSet changes)
	{
		long free = run.FreeUntil ?? throw new InvalidOperationException("The run called no entry yet.");

		// The whole run is asked first and only when something is new, because a step of thousands has as many turns.
		run.IsUnder = run.IsUnder || (_number > free && IsUnder(run, since: free));

		if (!run.IsUnder)
		{
			run.FreeUntil = _number;
			return;
		}

		UndoLoss loss = TurnLoss(run);

		UndoNode[] over =
		[
			.. change.Lists.SelectMany(list => list.DoneSince(free)).Distinct().Where(node => node != run.Step && node.LiesOver(change)),
			.. Activity.TakeOut(other => other.LiesOver(change) && change.Covers(other), loss with { IsWrittenOver = true }, free, except: run.Group),
			.. Activity.TakeOut(other => other.LiesOver(change), loss, free, except: run.Group),
		];

		// What only goes along is still in the document, because the entry changes none of its places.
		_ledger.Leave(over, loss with { Cause = $"the {run.Name} wrote over a change that came after it" }, changes);
	}
}
