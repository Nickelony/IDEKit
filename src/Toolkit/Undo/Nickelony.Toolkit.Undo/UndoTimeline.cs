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
/// A done step that leaves takes the done steps along that it lies over, and an undone step that leaves takes the undone
/// steps along that lie over it.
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
	private readonly List<UndoOpenChange> _open = [];
	private readonly List<UndoPlayback> _running = [];
	private readonly List<UndoNode> _pinned = [];

	private long _number;

	// ---- What lies in the way.

	/// <summary>Finds the step or the change in progress that keeps a step from being undone or redone.</summary>
	/// <param name="node">The step, which is on the lists or stands for changes that no list holds yet.</param>
	/// <param name="own">
	/// The open group that the call comes from, whose places are free to it, or <see langword="null"/> for none.
	/// </param>
	/// <param name="whole">
	/// The step or the group that <paramref name="node"/> is a part of, which is not in its own way, or
	/// <see langword="null"/> for none.
	/// </param>
	internal UndoStep? FindBlockingStep(UndoNode node, UndoOpenChange? own, object? whole = null)
	{
		foreach (UndoStepList list in node.Lists)
		{
			UndoNode? blocking = list.Done.LastOrDefault(other => other != node && other != whole && other.LiesOver(node, list));

			if (!node.IsDone)
				blocking ??= list.Undone.LastOrDefault(other => other != node && node.LiesOver(other, list));

			if (blocking is not null)
				return blocking.StepIn(list);

			UndoPlaces places = node.StepIn(list).Places;

			// The group that the call comes from does not wait for itself, but what it changed over the step lies in the way like a step.
			UndoOpenChange? holder = _open.Find(open =>
				open != whole && (open == own ? open.Changes.Any(change => IsOver(change, node, list)) : open.Holds(list, places))
			);

			if (holder is not null)
				return holder.StepIn(list);
		}

		return null;
	}

	/// <summary>
	/// Holds places for a change that begins, unless another change in progress or a run holds one of them.
	/// </summary>
	/// <param name="open">The change, which is open already or opens with this call.</param>
	/// <param name="list">The history that the places count for.</param>
	/// <param name="places">The places to hold.</param>
	/// <param name="own">
	/// The open group that the call comes from, whose places are free to it, or <see langword="null"/> for none.
	/// </param>
	/// <returns>What holds a place already, or <see langword="null"/> when the change holds the places now.</returns>
	internal UndoStep? Take(UndoOpenChange open, UndoStepList list, UndoPlaces places, UndoOpenChange? own)
	{
		if (_open.Find(other => other != open && other != own && other.Holds(list, places)) is { } holder)
			return holder.StepIn(list);

		if (_running.Find(run => run.Part.IsOn(list) && run.Part.StepIn(list).Places.Overlaps(places)) is { } run)
			return (run.Step ?? run.Part).StepIn(list);

		Hold(open, list, places);
		return null;
	}

	// ---- Changes in progress.

	/// <summary>Holds places for a change that does not ask who else holds them.</summary>
	internal void Hold(UndoOpenChange open, UndoStepList list, UndoPlaces places)
	{
		open.Taken.Add((list, places));

		if (!_open.Contains(open))
			_open.Add(open);
	}

	internal void Open(UndoOpenChange open) => _open.Add(open);

	/// <summary>Begins a capture, whose old state is read next.</summary>
	internal void BeginCapture(UndoOpenChange capture)
	{
		capture.Began = NextNumber();
		capture.IsReading = true;
	}

	/// <summary>Notes that a capture has read the old state, so what was recorded until now lies under it.</summary>
	internal void EndReading(UndoOpenChange capture)
	{
		capture.Began = NextNumber();
		capture.IsReading = false;
	}

	/// <summary>
	/// Frees the places of a change that ended, and tells the histories that it took them in, so a caller that waits for a
	/// place asks again.
	/// </summary>
	internal void Close(UndoOpenChange open, UndoChangeSet changes)
	{
		if (!_open.Remove(open))
			return;

		foreach ((UndoStepList list, _) in open.Taken)
			changes.MarkChanged(list);

		open.Taken.Clear();
	}

	/// <summary>Ends a capture that has nothing to record.</summary>
	/// <remarks>
	/// The host that gives a capture up puts the old state back. When the document changed under that state meanwhile,
	/// nothing tells which of the two it holds now, so the history ends at the places. A capture that began inside this one
	/// can hold a half of the change that the host took back.
	/// </remarks>
	internal void GiveUp(UndoOpenChange capture, UndoChangeSet changes)
	{
		foreach ((UndoStepList list, UndoPlaces places) in capture.Taken)
		{
			if (capture.CoveredBy is { } loss)
				Bar(list, places, capture.Description, loss, changes);

			foreach (UndoOpenChange inner in _open.Where(open => open.Began > capture.Began && open.Holds(list, places)))
				inner.CoveredBy ??= new UndoLoss(UndoDropKind.Barrier, $"\"{capture.Description}\", which it began inside of, was given up");
		}

		Close(capture, changes);
	}

	/// <summary>Makes a group that closed one step of the histories that it touched.</summary>
	internal void Commit(UndoOpenChange group, UndoChangeSet changes)
	{
		Close(group, changes);

		if (group.Changes.Count > 0)
			Enter(group.ToNode(), changes);

		group.Release();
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
		change.Last = NextNumber();
		change.First = capture?.Began ?? change.Last;

		UndoLoss? loss = null;

		if (capture is not null)
		{
			loss = capture.CoveredBy ?? FindTurn(capture);
			Close(capture, changes);
		}

		CoverReaders(change);
		Note(change, changes);

		bool isTaken = LeaveListsWithoutSteps(change, changes);

		// The document keeps such a change for good, so a revert of the group cannot take all of it back.
		if (group is not null && (loss is not null || !isTaken))
			group.DropCause ??= loss?.Cause ?? "a history of it keeps no steps";

		if (!isTaken)
			return null;

		if (loss is not null)
			DropAtOnce(new UndoNode(change), loss, changes);
		else if (group is not null)
			group.Changes.Add(change);
		else if (FindMergeTarget(change, out UndoPlaces? places) is { } target)
			return Ask(target, change, places);
		else
			Enter(new UndoNode(change), changes);

		return null;
	}

	/// <summary>Ends a record with the answer of the older entry.</summary>
	/// <param name="question">The question that the record asked.</param>
	/// <param name="isMerged">Whether the older entry stands for both changes now.</param>
	/// <param name="bytes">What the older entry says that it holds now.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Answer(UndoMergeQuestion question, bool isMerged, long bytes, UndoChangeSet changes)
	{
		(UndoNode step, UndoChange newer, UndoPlaces places, UndoOpenChange open) = question;
		UndoLoss? loss = open.Pin?.IfDone;

		_ = _open.Remove(open);

		if (isMerged)
		{
			foreach (UndoStepList list in newer.Lists)
				list.Fold(newer, question.Older);

			// The entry holds both changes, so what ended one of them ends the other.
			if (loss is not null)
				step.Pin?.Lose(loss);

			Extend(step, question.Older, places, newer.Last, bytes, changes);
			changes.Dispose(newer);
		}
		else if (loss is not null)
			DropAtOnce(new UndoNode(newer), loss, changes);
		else
			Enter(new UndoNode(newer), changes);

		Unpin(step, changes);
	}

	/// <summary>
	/// Extends the last change of a step over a change that continued it, unless the file holds the step or a later change
	/// overlaps it.
	/// </summary>
	/// <returns>Whether a step ended with the entry and now covers the change.</returns>
	internal bool TryAmend(UndoStepList list, IUndoEntry entry, long bytes, UndoChangeSet changes)
	{
		if (list.Done.LastOrDefault(node => !node.IsSpanning && ReferenceEquals(node.Changes[^1].Entry, entry)) is not { Pin: null } step)
			return false;

		UndoChange change = step.Changes[^1];

		if (list.IsSaved(change) || IsFollowed(change, change.Places, list))
			return false;

		Extend(step, change, change.Places, NextNumber(), bytes, changes);
		return true;
	}

	/// <summary>Extends the last change that an open group holds for a history, under the terms of a step.</summary>
	internal bool TryAmend(UndoChange change, UndoStepList list, long bytes)
	{
		if (list.IsSaved(change) || IsFollowed(change, change.Places, list))
			return false;

		change.Last = NextNumber();
		change.Bytes = bytes;

		return true;
	}

	// ---- Runs.

	/// <summary>Holds the places of a run, and keeps its step where it is until the run ended.</summary>
	internal void Begin(UndoPlayback run)
	{
		_running.Add(run);

		if (run.Step is { } step)
			Pin(step);

		if (run.Group is { } group)
			group.Pin = new UndoPin();
	}

	/// <summary>
	/// Notes that the next entry of a run is called now. What was recorded over its change since the run began is under the
	/// run now, and a record in the turn comes after it.
	/// </summary>
	/// <remarks>
	/// The first turn cuts the part of the run off its step, so the rest is a step of the other histories that they can undo
	/// meanwhile.
	/// </remarks>
	internal void BeginTurn(UndoPlayback run, UndoChange change, UndoChangeSet changes)
	{
		if (run.HasTurned)
			Overrun(run, change, changes);
		else
		{
			Cut(run, changes);

			if (!run.IsRedo)
				run.Step?.Pin?.ForgetRedo();
		}

		run.HasTurned = true;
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
			Cover(list, change.Places, before: long.MaxValue, TurnLoss(run));

		run.Turning = null;
	}

	/// <summary>Moves a step whose entries ran to the steps of its new state.</summary>
	/// <param name="run">The run, which ends here.</param>
	/// <param name="canRedo">Whether each entry that was undone can be done again.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Move(UndoPlayback run, bool canRedo, UndoChangeSet changes)
	{
		Cut(run, changes);

		if (run.Step is not { } step)
			return;

		step.IsDone = run.IsRedo;
		step.IsSealed = true;

		TurnChanges(step, changes);

		foreach (UndoStepList list in step.Lists)
		{
			list.Move(step);

			// The run ended what the author did in one go, so the next entry of the author starts a step of its own.
			foreach (string? author in step.Authors)
			{
				if (list.Choose(redo: false, new UndoAuthorKey(author)) is { } newest)
					newest.IsSealed = true;
			}
		}

		changes.Report(step, run.IsRedo ? UndoStepChangeKind.Redone : UndoStepChangeKind.Undone);

		_ = _running.Remove(run);

		Unpin(
			step,
			changes,
			own: step.IsDone || (canRedo && step.HasWayBack) ? null : new UndoLoss(UndoDropKind.RedoEnded, "a step under it cannot be done again")
		);
	}

	/// <summary>Drops the step of a run whose entry answered that it can never run again, and nothing with it.</summary>
	internal void Forget(UndoPlayback run, UndoChangeSet changes)
	{
		Cut(run, changes);
		_ = _running.Remove(run);

		if (run.Step is { } step)
			Unpin(step, changes, own: new UndoLoss(UndoDropKind.Obsolete, "its entry cannot run again") { IsAlone = true });
	}

	/// <summary>Ends the places of a run that failed in each of its histories, because it may have damaged them.</summary>
	internal void Fail(UndoPlayback run, UndoChangeSet changes)
	{
		Cut(run, changes);

		foreach (UndoStepList list in run.Part.Lists)
			Bar(list, run.Part.StepIn(list).Places, $"the failed {run.Name}", UndoDropKind.Failed, changes);

		_ = _running.Remove(run);

		if (run.Step is { } step)
			Unpin(step, changes, own: step.Pin?.IfDone);
	}

	/// <summary>
	/// Ends a run that changed nothing, whose step stays as it was, and tells the histories that its places are free again.
	/// </summary>
	internal void Abandon(UndoPlayback run, UndoChangeSet changes)
	{
		_ = _running.Remove(run);

		foreach (UndoStepList list in run.Part.Lists)
			changes.MarkChanged(list);

		if (run.Step is not { } step)
			return;

		// The rest is a step again with the part only while nobody touched it, because another flow can have taken it back meanwhile.
		if (run.Rest.Length > 0 && run.Rest.All(part => part is { IsListed: true, IsDone: true, Pin: null }))
		{
			UndoNode whole = UndoNode.Whole([step, .. run.Rest]);
			Exchange([step, .. run.Rest], [whole], changes);
			step = whole;
		}

		Unpin(step, changes);
	}

	/// <summary>Ends a group whose entries were taken back, or were not and stay as the step that a commit makes.</summary>
	internal void EndRevert(UndoPlayback run, UndoOutcome outcome, UndoChangeSet changes)
	{
		if (run.Group is not { } group)
			return;

		if (outcome == UndoOutcome.Failed)
			Fail(run, changes);

		_ = _running.Remove(run);
		UndoLoss? loss = outcome == UndoOutcome.Applied ? new UndoLoss(UndoDropKind.RedoEnded, "a change under it was taken back") : group.Pin?.IfDone;

		group.Pin = null;

		if (loss is null)
		{
			Commit(group, changes);
			return;
		}

		Close(group, changes);

		if (outcome == UndoOutcome.Applied)
		{
			run.Part.IsDone = false;
			TurnChanges(run.Part, changes);
		}
		else
			group.DropCause ??= loss.Cause;

		Leave([run.Part], loss, changes);
		group.Release();
	}

	// ---- Steps that leave.

	/// <summary>
	/// Drops a step at the wish of the host, and lets its histories say so where their lists then end.
	/// </summary>
	internal void Discard(UndoNode node, string description, UndoChangeSet changes)
	{
		Leave([node], new UndoLoss(UndoDropKind.Discarded, $"a history ended at {description}") { BarrierDescription = description }, changes);
	}

	/// <summary>Drops the steps that a history shares with no other, and nothing with them.</summary>
	internal void ClearOwnEntries(UndoStepList list, UndoChangeSet changes)
	{
		UndoLoss loss = new(UndoDropKind.Cleared, "a history forgot its own steps") { IsAlone = true };

		Leave([.. list.Done.Concat(list.Undone).Where(node => !node.IsSpanning)], loss, changes);
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Ends the steps that a change without a way back overlaps, and what open groups hold of its places.
	/// </summary>
	/// <param name="list">The history that the change was made in.</param>
	/// <param name="places">What it changed.</param>
	/// <param name="description">What happened, which the history shows once its undo list is empty.</param>
	/// <param name="kind">What the event of the history reports for the steps that leave.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Bar(UndoStepList list, UndoPlaces places, string description, UndoDropKind kind, UndoChangeSet changes)
	{
		Bar(list, places, description, new UndoLoss(kind, $"a history ended at {description}") { BarrierDescription = description }, changes);
	}

	/// <summary>Drops every step of a history and what open groups hold of it.</summary>
	internal void Clear(UndoStepList list, UndoChangeSet changes)
	{
		UndoLoss loss = new(UndoDropKind.Cleared, "a history was cleared");

		UndoNode[] held = [.. _open.Select(open => TakeOut(open, change => change.IsOn(list), loss)).OfType<UndoNode>()];

		Leave([.. list.Done, .. list.Undone, .. held], loss, changes);

		list.BarrierDescription = null;
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Notes that the file holds the document as it is now, which says nothing while the entries of a run or a capture change
	/// the document, because the file can then hold a half of the change.
	/// </summary>
	internal void Save(UndoStepList list, UndoChangeSet changes)
	{
		bool isChanging = _running.Exists(run => run.HasTurned && run.Part.IsOn(list)) || _open.Exists(open => open.IsCapture && open.Taken.Exists(taken => taken.List == list));

		list.Save(isExact: !isChanging);
		changes.MarkChanged(list);
	}

	private static bool IsOver(UndoChange change, UndoNode node, UndoStepList list) =>
		change.IsOn(list) && node.Changes.Any(below => below.IsOn(list) && change.LiesOver(below));

	private static UndoLoss TurnLoss(UndoPlayback run) =>
		new(UndoDropKind.Barrier, $"the {run.Name} changed the same place in the meantime") { BarrierDescription = $"the {run.Name}" };

	/// <summary>
	/// Takes a change off the histories that keep no steps, where the document holds it for good.
	/// </summary>
	/// <returns>
	/// Whether a history is left that keeps the change; without one, the entry of the change is to dispose.
	/// </returns>
	private static bool LeaveListsWithoutSteps(UndoChange change, UndoChangeSet changes)
	{
		foreach (UndoStepList list in change.Lists.Where(list => !list.TakesSteps))
		{
			list.Leave(change);
			changes.MarkChanged(list);
		}

		UndoStepList[] left = [.. change.Lists.Where(list => list.TakesSteps)];

		if (left.Length > 0)
			change.Lists = left;
		else
			changes.Dispose(change);

		return left.Length > 0;
	}

	/// <summary>Notes in the histories of a change that the document holds it now.</summary>
	private static void Note(UndoChange change, UndoChangeSet changes)
	{
		foreach (UndoStepList list in change.Lists)
		{
			bool wasDirty = list.IsDirty;
			list.Turn(change);

			if (list.IsDirty != wasDirty)
				changes.MarkChanged(list);
		}
	}

	private static void TurnChanges(UndoNode node, UndoChangeSet changes)
	{
		foreach (UndoChange change in node.Changes)
		{
			foreach (UndoStepList list in change.Lists)
			{
				list.Turn(change);
				changes.MarkChanged(list);
			}
		}
	}

	/// <summary>Ends the merges into the steps of a history, because an entry merged now would reach under a change that stays.</summary>
	private static void Seal(UndoStepList list)
	{
		foreach (UndoNode node in list.Done)
			node.IsSealed = true;
	}

	private static void Remove(UndoNode node, UndoDropKind kind, UndoChangeSet changes)
	{
		if (node.IsListed)
		{
			node.IsListed = false;

			foreach (UndoStepList list in node.Lists)
				list.Drop(node);

			changes.Report(node, UndoStepChangeKind.Dropped, kind);
		}

		foreach (UndoChange change in node.Changes)
		{
			foreach (UndoStepList list in change.Lists)
			{
				list.Leave(change);
				changes.MarkChanged(list);
			}

			changes.Dispose(change, node.IsDone);
		}

		node.Release();
	}

	private long NextNumber() => ++_number;

	/// <summary>Puts a new step on its lists, after its changes were noted.</summary>
	private void Enter(UndoNode node, UndoChangeSet changes)
	{
		EndRedo(node, changes);
		Put(Join(node, changes), changes);
	}

	private void Put(UndoNode node, UndoChangeSet changes)
	{
		foreach (UndoStepList list in node.Lists)
		{
			list.Add(node);
			changes.MarkChanged(list);
		}

		node.IsListed = true;
		changes.Report(node, UndoStepChangeKind.Recorded);

		foreach (UndoStepList list in node.Lists)
			KeepLimits(list, changes);
	}

	/// <summary>Makes one step of a step and every done step that lies over it and under it at once.</summary>
	/// <returns>The joined step, which is on no list yet, or the step itself when it joins none.</returns>
	private static UndoNode Join(UndoNode node, UndoChangeSet changes)
	{
		HashSet<UndoNode> circle = UndoCircle.Find(node);

		if (circle.Count == 0)
			return node;

		UndoNode[] members = [.. circle, node];

		foreach (UndoNode member in members.Where(member => member.IsListed))
		{
			foreach (UndoStepList list in member.Lists)
			{
				list.Remove(member);
				changes.MarkChanged(list);
			}

			member.IsListed = false;
			changes.Report(member, UndoStepChangeKind.Joined);
			member.Release();
		}

		return UndoNode.Join(members);
	}

	/// <summary>Cuts the part of a run off its step, which leaves the rest as a step of the other histories.</summary>
	private void Cut(UndoPlayback run, UndoChangeSet changes)
	{
		if (run.Step is not { } whole || whole == run.Part)
			return;

		run.Rest = [.. whole.Partition().Where(set => !set.Any(run.Part.Lists.Contains)).Select(whole.PartOn)];
		Exchange([whole], [run.Part, .. run.Rest], changes);

		run.Step = run.Part;

		if (run.Part.Pin?.IfDone is { } loss)
			Leave(run.Rest, loss, changes);
	}

	/// <summary>Puts steps in the place of others that hold the same changes, for which hosts keep the same steps.</summary>
	private void Exchange(UndoNode[] before, UndoNode[] after, UndoChangeSet changes)
	{
		foreach (UndoNode old in before)
		{
			foreach (UndoStepList list in old.Lists)
			{
				list.Remove(old);
				changes.MarkChanged(list);
			}

			old.IsListed = false;
		}

		foreach (UndoNode node in after)
		{
			foreach (UndoNode old in before)
				node.Adopt(old);

			foreach (UndoStepList list in node.Lists)
				list.Add(node);

			node.IsListed = true;
		}

		// The first of each side is the one that the run uses.
		after[0].Pin = before[0].Pin;
		before[0].Pin = null;

		_ = _pinned.Remove(before[0]);
		_pinned.Add(after[0]);
	}

	private void EndRedo(UndoNode node, UndoChangeSet changes)
	{
		IEnumerable<UndoNode> ended = node.Lists.SelectMany(list =>
			list.Undone.Concat(UndoneNow(list)).Where(undone => undone.Authors.Any(node.Authors.Contains) || undone.Overlaps(node, list))
		);

		Leave([.. ended], new UndoLoss(UndoDropKind.RedoEnded, "a new step ended the redo under it"), changes);

		// A step whose undo runs is undone for the rule already, although the list holds it as done until the run ended.
		IEnumerable<UndoNode> UndoneNow(UndoStepList list) =>
			_running.Where(run => !run.IsRedo && run.Part.IsOn(list)).Select(run => run.Step).OfType<UndoNode>();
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

		// A capture that began before the older entry holds the older state of the two, which the merge would throw away.
		if (!older.CanMerge || newer.First < older.Last)
			return null;

		places = UndoPlaces.Union([older.Places, newer.Places]);

		return list.IsSaved(older) || IsFollowed(older, places, list) ? null : newest;
	}

	private UndoMergeQuestion Ask(UndoNode step, UndoChange newer, UndoPlaces places)
	{
		UndoOpenChange open = new(newer.Description, newer.Author) { Pin = new UndoPin() };

		open.Changes.Add(newer);
		Hold(open, newer.Lists[0], places);
		Pin(step);

		return new UndoMergeQuestion(step, newer, places, open);
	}

	/// <summary>Whether another change of the places came after a change began, so the change can take in no more.</summary>
	private bool IsFollowed(UndoChange change, UndoPlaces places, UndoStepList list)
	{
		return list.Since(change.First).SelectMany(node => node.Changes).Any(Follows)
			|| _open.Exists(open => open.Changes.Exists(Follows) || (open.IsCapture && open.Holds(list, places)));

		bool Follows(UndoChange other) => other != change && other.Last > change.First && other.IsOn(list) && other.Places.Overlaps(places);
	}

	private void Extend(UndoNode node, UndoChange change, UndoPlaces places, long last, long bytes, UndoChangeSet changes)
	{
		long bytesBefore = node.Bytes;

		node.Extend(change, places, last, bytes);
		EndRedo(node, changes);

		foreach (UndoStepList list in node.Lists)
		{
			list.Update(node, bytesBefore);
			changes.MarkChanged(list);
		}

		changes.Report(node, UndoStepChangeKind.Extended);

		foreach (UndoStepList list in node.Lists)
			KeepLimits(list, changes);
	}

	private void Pin(UndoNode node)
	{
		node.Pin = new UndoPin();
		_pinned.Add(node);
	}

	/// <summary>
	/// Ends the use of a step by a run or a merge, and does what the rules decided for the step meanwhile: it leaves, or it
	/// joins the steps that came to lie over it and under it.
	/// </summary>
	/// <param name="node">The step.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <param name="own">Why the use itself ends the step, or <see langword="null"/> when it does not.</param>
	private void Unpin(UndoNode node, UndoChangeSet changes, UndoLoss? own = null)
	{
		UndoLoss? loss = own ?? (node.IsDone ? node.Pin?.IfDone : node.Pin?.IfUndone);

		_ = _pinned.Remove(node);
		node.Pin = null;

		// What other flows decided was not asked for by the call that used the step.
		if (own is null)
			changes.RequestedBy = null;

		if (loss is not null)
			Leave([node], loss, changes);
		else if (node.IsDone && Join(node, changes) is { } joined && joined != node)
			Put(joined, changes);

		foreach (UndoStepList list in node.Lists)
			KeepLimits(list, changes);
	}

	/// <summary>
	/// Drops steps with everything that depends on them, and lets the histories of the steps say what ended there when the
	/// loss has a text for it.
	/// </summary>
	private void Leave(IReadOnlyCollection<UndoNode> nodes, UndoLoss loss, UndoChangeSet changes)
	{
		Queue<(UndoNode Node, bool WasListed)> leaving = new();

		Drop(nodes);

		while (leaving.TryDequeue(out (UndoNode Node, bool WasListed) next))
		{
			(UndoNode node, bool wasListed) = next;

			foreach (UndoStepList list in node.Lists)
			{
				if (node.IsDone)
					Cover(list, node.StepIn(list).Places, before: node.Last, loss);

				if (loss.IsAlone)
				{
					Seal(list);
					continue;
				}

				Drop(node.IsDone ? list.Done.Where(other => node.LiesOver(other, list)) : list.Undone.Where(other => other.LiesOver(node, list)));

				// A change that no list held came and left at once, so it also ends the redo that it contradicts.
				if (node.IsDone && !wasListed)
					Drop(list.Undone.Where(other => other.Overlaps(node, list)));
			}

			if (!node.IsDone)
				continue;

			EndUses(node, loss);

			if (!loss.IsAlone)
				Drop(TakeOutUnder(node, loss));
		}

		if (loss.BarrierDescription is { } description)
		{
			foreach (UndoStepList list in nodes.Where(node => node.Pin is null).SelectMany(node => node.Lists))
				list.BarrierDescription = description;
		}

		void Drop(IEnumerable<UndoNode> steps)
		{
			foreach (UndoNode step in steps.Distinct().ToArray())
			{
				if (step.Pin is { } pin)
				{
					pin.Lose(loss);
					continue;
				}

				bool wasListed = step.IsListed;

				Remove(step, loss.Kind, changes);
				leaving.Enqueue((step, wasListed));
			}
		}
	}

	private void Bar(UndoStepList list, UndoPlaces places, string description, UndoLoss loss, UndoChangeSet changes)
	{
		Leave([new UndoNode(UndoChange.CreateBarrier(list, places, description, NextNumber()))], loss, changes);
		Seal(list);

		list.LoseSavedState();
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Drops a change of an author that leaves no step, which ends the redo of the author as every record does.
	/// </summary>
	private void DropAtOnce(UndoNode node, UndoLoss loss, UndoChangeSet changes)
	{
		EndRedo(node, changes);
		Leave([node], loss, changes);
	}

	/// <summary>Notes that a step left for good in what runs and merges use of the changes under it.</summary>
	/// <remarks>
	/// The list holds a step as undone while its redo runs, although the document holds it already. Under a step that left
	/// alone only the entries can tell what still holds, and a run asked them before.
	/// </remarks>
	private void EndUses(UndoNode node, UndoLoss loss)
	{
		IEnumerable<UndoPin?> pins =
		[
			.. _pinned.Where(node.LiesOver).Select(under => under.Pin),
			.. _open.Where(open => open.Changes.Exists(node.LiesOver)).Select(open => open.Pin),
		];

		foreach (UndoPin? pin in pins)
			pin?.Lose(loss);
	}

	/// <summary>
	/// Takes what a step lies over out of the open groups, because the step stays in the document for good.
	/// </summary>
	/// <returns>What the open groups lost, each as a step that leaves at once.</returns>
	private UndoNode[] TakeOutUnder(UndoNode node, UndoLoss loss) =>
		[.. _open.Select(open => TakeOut(open, node.LiesOver, loss)).OfType<UndoNode>()];

	/// <summary>Takes changes out of an open group.</summary>
	/// <returns>
	/// The changes as a step that leaves at once, which then takes the changes along that it lies over, or
	/// <see langword="null"/> when the group keeps all.
	/// </returns>
	private static UndoNode? TakeOut(UndoOpenChange open, Func<UndoChange, bool> isLost, UndoLoss loss)
	{
		HashSet<UndoChange> lost = [.. open.Changes.Where(isLost)];

		if (lost.Count == 0)
			return null;

		if (open.Pin is { } pin)
		{
			pin.Lose(loss);
			return null;
		}

		_ = open.Changes.RemoveAll(lost.Contains);
		open.DropCause ??= loss.Cause;

		return new UndoNode(open.Description, [open.Author], lost, isGroup: true);
	}

	/// <summary>
	/// Marks the open captures at some places whose old state is older than a change that stays there for good.
	/// </summary>
	/// <param name="list">The history of the places.</param>
	/// <param name="places">What the change touched.</param>
	/// <param name="before">The number of the change.</param>
	/// <param name="loss">Why the capture leaves no step.</param>
	private void Cover(UndoStepList list, UndoPlaces places, long before, UndoLoss loss)
	{
		foreach (UndoOpenChange open in _open)
		{
			if (open.Began < before && open.Holds(list, places))
				open.CoveredBy ??= loss;
		}
	}

	/// <summary>
	/// Marks the captures that read their old state at this moment on another thread, because nothing tells whether the state
	/// holds a change that was recorded meanwhile.
	/// </summary>
	private void CoverReaders(UndoChange change)
	{
		foreach (UndoOpenChange open in _open)
		{
			if (open.IsReading && open.ReadingThread != Environment.CurrentManagedThreadId && change.Lists.Any(list => open.Holds(list, change.Places)))
				open.CoveredBy ??= new UndoLoss(UndoDropKind.Barrier, "another change of the same place came while it began");
		}
	}

	/// <summary>Finds the run whose entry changes a place of a capture at this moment, which leaves the capture no step.</summary>
	private UndoLoss? FindTurn(UndoOpenChange capture)
	{
		return _running.Find(run => run.Turning is { } turning && turning.Lists.Any(list => capture.Holds(list, turning.Places))) is { } run
			? TurnLoss(run)
			: null;
	}

	/// <summary>
	/// Ends what was recorded over a change that an entry of a run is about to change, because the entry writes over it.
	/// </summary>
	private void Overrun(UndoPlayback run, UndoChange change, UndoChangeSet changes)
	{
		UndoLoss loss = TurnLoss(run);

		UndoNode[] over =
		[
			.. change.Lists.SelectMany(list => list.Done).Distinct().Where(node => node != run.Step && node.LiesOver(change)),
			.. _open.Where(open => open != run.Group).Select(open => TakeOut(open, other => other.LiesOver(change), loss)).OfType<UndoNode>(),
		];

		if (over.Length > 0)
			Leave([.. over, .. run.Step is { } step ? [step] : Array.Empty<UndoNode>()], loss, changes);
	}

	/// <summary>
	/// Drops the oldest steps of each author who has too many, and the oldest ones beyond the byte budget, once no run or
	/// merge uses a step of the history.
	/// </summary>
	private void KeepLimits(UndoStepList list, UndoChangeSet changes)
	{
		if (_pinned.Exists(node => node.Lists.Contains(list)))
			return;

		UndoLoss loss = new(UndoDropKind.LimitReached, "a later step over it left the history");

		foreach (UndoAuthorKey author in list.Authors.Where(author => list.DepthOf(author) > list.Options.MaxDepth).ToArray())
		{
			while (list.DepthOf(author) > list.Options.MaxDepth)
				Leave([list.DoneBy(author).First()], loss, changes);
		}

		while (list.Bytes > list.Options.MaxEstimatedBytes && Oldest() is { } oldest)
			Leave([oldest], loss, changes);

		// The step with the last change stays even when it alone is larger than the budget.
		UndoNode? Oldest() => list.Done.SkipLast(1).Take(1).Concat(list.Undone).MinBy(node => node.Last);
	}
}
