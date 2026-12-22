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
/// The places of a change in progress are held until it ends, and only its own flow runs a step there. The caller holds
/// the lock of the tracker, and the change set collects what is to dispose and to announce once the lock is released.
/// </para>
/// </remarks>
internal sealed class UndoTimeline(Action<Exception> reportFault)
{
	private readonly List<UndoOpenChange> _open = [];
	private readonly List<UndoNode> _running = [];

	private long _number;

	internal long NextNumber() => ++_number;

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

		if (_running.Find(node => node.Lists.Contains(list) && node.StepIn(list).Places.Overlaps(places)) is { } running)
			return running.StepIn(list);

		Hold(open, list, places);
		return null;
	}

	/// <summary>Holds places for a change that does not ask who else holds them.</summary>
	internal void Hold(UndoOpenChange open, UndoStepList list, UndoPlaces places)
	{
		open.Taken.Add((list, places));

		if (!_open.Contains(open))
			_open.Add(open);
	}

	internal void Open(UndoOpenChange open) => _open.Add(open);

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
	}

	internal void BeginRun(UndoNode node) => _running.Add(node);

	/// <summary>Frees the places of a run, after which its step can move and leave.</summary>
	internal void EndRun(UndoNode node) => _running.Remove(node);

	/// <summary>Drops a step that a change of the lists took along while a run used its entries.</summary>
	internal void Settle(UndoNode node, UndoChangeSet changes)
	{
		if (node.IsListed && node.TakenBy is { } loss)
			Leave([node], loss, changes);
	}

	/// <summary>
	/// Gives the changes of a group back that a revert did not run, and drops them when a change of the lists took one along
	/// meanwhile.
	/// </summary>
	internal void Settle(UndoOpenChange group, UndoChangeSet changes)
	{
		group.IsReverting = false;

		if (group.TakenBy is { } loss && TakeOut(group, _ => true, loss) is { } lost)
			Leave([lost], loss, changes);
	}

	/// <summary>
	/// Cuts a running step into the parts that its changes do not tie together, and goes on with the part of one history.
	/// </summary>
	/// <returns>The part that runs now, which no other history shares.</returns>
	internal UndoNode Cut(UndoNode whole, UndoStepList own, UndoChangeSet changes)
	{
		UndoNode[] parts = [.. whole.Partition().Select(whole.PartOn)];
		UndoNode running = parts.Single(part => part.Lists.Contains(own));

		whole.IsListed = false;

		foreach (UndoNode part in parts)
		{
			part.Replace(whole);

			foreach (UndoStepList list in part.Lists)
			{
				list.Replace(whole, part);
				changes.MarkChanged(list);
			}
		}

		EndRun(whole);
		BeginRun(running);

		foreach (UndoNode part in parts.Where(part => part != running))
			Settle(part, changes);

		return running;
	}

	/// <summary>The name of an author, where a blank one says no more than none.</summary>
	internal static string? NameOf(string? author) => string.IsNullOrWhiteSpace(author) ? null : author;

	/// <summary>Takes in one change that was made, as a step of its own or into an open group.</summary>
	/// <param name="change">The change, on the lists of every history that it touched.</param>
	/// <param name="group">The group that collects it, or <see langword="null"/> for a step of its own.</param>
	/// <param name="capture">The capture that the change ends, or <see langword="null"/> for none.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Record(UndoChange change, UndoOpenChange? group, UndoOpenChange? capture, UndoChangeSet changes)
	{
		// The change takes the places over, as a step or in its group, so there is nothing to tell.
		if (capture is not null)
			_ = _open.Remove(capture);

		if (change.WhereTaken() is not { } taken)
		{
			changes.Dispose(change);
			return;
		}

		if (capture?.CoveredBy is { } loss)
		{
			UndoNode covered = new(change.Entry.Description, [NameOf(change.Entry.Author)], [taken], isGroup: false);

			Note(taken, changes);
			EndRedo(covered, changes);
			Leave([covered], loss, changes);

			if (group is not null)
				group.DropCause ??= loss.Cause;
		}
		else if (group is not null)
		{
			Note(taken, changes);
			group.Changes.Add(taken);
		}
		else if (!TryMerge(taken, changes))
		{
			// The entry is read before the lists change, so one that faults leaves them as they were.
			UndoNode step = new(change.Entry.Description, [NameOf(change.Entry.Author)], [taken], isGroup: false);

			Note(taken, changes);
			Enter(step, changes);
		}
	}

	/// <summary>Puts a new step on its lists, after its changes were noted.</summary>
	internal void Enter(UndoNode node, UndoChangeSet changes)
	{
		EndRedo(node, changes);
		node = Join(node, changes);

		foreach (UndoStepList list in node.Lists)
		{
			list.Add(node);
			changes.MarkChanged(list);
		}

		node.IsListed = true;
		changes.Report(node, UndoStepChangeKind.Recorded);

		foreach (UndoStepList list in node.Lists)
			KeepLimits(list, node.Authors, changes);
	}

	/// <summary>
	/// Extends the last change of a step over a change that continued it, unless the file holds the step or a later change
	/// overlaps it.
	/// </summary>
	/// <returns>Whether a step ended with the entry and now covers the change.</returns>
	internal bool TryAmend(UndoStepList list, IUndoEntry entry, UndoChangeSet changes)
	{
		if (list.Done.LastOrDefault(node => !node.IsSpanning && ReferenceEquals(node.Changes[^1].Entry, entry)) is not { } step)
			return false;

		UndoChange change = step.Changes[^1];

		if (list.IsSaved(change) || IsFollowed(change, change.Places, list))
			return false;

		Extend(step, change, change.Places, NextNumber(), changes);
		return true;
	}

	/// <summary>Extends the last change that an open group holds for a history, under the terms of a step.</summary>
	internal bool TryAmend(UndoChange change, UndoStepList list)
	{
		if (list.IsSaved(change) || IsFollowed(change, change.Places, list))
			return false;

		change.Last = NextNumber();
		return true;
	}

	/// <summary>Moves a step whose entries ran to the steps of its new state.</summary>
	internal void Move(UndoNode node, bool redo, UndoChangeSet changes)
	{
		node.IsDone = redo;
		node.IsSealed = true;

		TurnChanges(node, changes);

		foreach (UndoStepList list in node.Lists)
		{
			list.Move(node);

			// The run ended what the author did in one go, so the next entry of the author starts a step of its own.
			foreach (string? author in node.Authors)
			{
				if (list.Choose(redo: false, new UndoAuthorKey(author)) is { } newest)
					newest.IsSealed = true;
			}
		}

		changes.Report(node, redo ? UndoStepChangeKind.Redone : UndoStepChangeKind.Undone);

		if (!redo && !node.CanRedo)
			Leave([node], new UndoLoss(UndoDropKind.RedoEnded, "a step under it cannot be done again"), changes);
	}

	/// <summary>
	/// Ends an open group whose entries were taken back, which leaves nothing that a later step was made for.
	/// </summary>
	internal void Revert(UndoOpenChange group, UndoNode node, UndoChangeSet changes)
	{
		Close(group, changes);

		node.IsDone = false;
		TurnChanges(node, changes);

		Leave([node], new UndoLoss(UndoDropKind.RedoEnded, "a change under it was taken back"), changes);
	}

	/// <summary>Drops steps with everything that depends on them.</summary>
	internal void Leave(IEnumerable<UndoNode> nodes, UndoLoss loss, UndoChangeSet changes)
	{
		Queue<UndoNode> leaving = new();

		void Drop(IEnumerable<UndoNode> steps)
		{
			foreach (UndoNode step in steps.Distinct().ToArray())
			{
				// The entries of a step that runs are in use, so it leaves when its run ends.
				if (_running.Contains(step))
				{
					step.TakenBy ??= loss;
					continue;
				}

				Remove(step, loss.Kind, changes);
				leaving.Enqueue(step);
			}
		}

		Drop(nodes);

		while (leaving.TryDequeue(out UndoNode? node))
		{
			foreach (UndoStepList list in node.Lists)
			{
				if (!node.IsDone)
				{
					Drop(list.Undone.Where(other => other.LiesOver(node, list)));
					continue;
				}

				Drop(list.Done.Where(other => node.LiesOver(other, list)));

				// A change that no list held enters and leaves at once, so it also ends the redo that it contradicts.
				if (!node.WasListed)
					Drop(list.Undone.Where(other => other.Overlaps(node, list)));
			}

			if (node.IsDone)
			{
				Cover(node, loss);
				Drop(TakeOutUnder(node, loss));
			}
		}
	}

	/// <summary>
	/// Drops steps and nothing with them, because the document changed outside the history and only the checks of the
	/// remaining entries can tell what still holds.
	/// </summary>
	internal static void LeaveAlone(IEnumerable<UndoNode> nodes, UndoDropKind kind, UndoChangeSet changes)
	{
		foreach (UndoNode node in nodes.ToArray())
		{
			Remove(node, kind, changes);

			// An entry merged now would reach under a change that stays.
			foreach (UndoNode kept in node.Lists.SelectMany(list => list.Done))
				kept.IsSealed = true;
		}
	}

	/// <summary>Drops the steps that a history shares with no other, and nothing with them.</summary>
	internal void ClearOwnEntries(UndoStepList list, UndoChangeSet changes)
	{
		UndoNode[] own = [.. list.Done.Concat(list.Undone).Where(node => !node.IsSpanning)];

		foreach (UndoNode node in own.Where(node => node.IsDone))
			Cover(node, new UndoLoss(UndoDropKind.Cleared, "a history forgot its own steps"));

		LeaveAlone(own, UndoDropKind.Cleared, changes);
		changes.MarkChanged(list);
	}

	/// <summary>
	/// Ends the steps that a change without a way back overlaps, and what open groups hold of its places.
	/// </summary>
	/// <param name="list">The history that the change was made in.</param>
	/// <param name="places">What it changed.</param>
	/// <param name="description">What happened, which the history shows once its undo list is empty.</param>
	/// <param name="kind">What the event of the history reports for the steps that leave.</param>
	/// <param name="now">
	/// The number of the moment at which it happened, after which a change can have come before the lists take it in.
	/// </param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Bar(UndoStepList list, UndoPlaces places, string description, UndoDropKind kind, long now, UndoChangeSet changes)
	{
		IUndoEntry entry = UndoEntryFactory.CreateWithoutRedo(description, () => { });

		UndoNode barrier = new(description, [null], [new UndoChange(entry, [list], places, now, now)], isGroup: false);

		Leave([barrier], new UndoLoss(kind, $"a history ended at {description}"), changes);

		list.LoseSavedState();
		list.BarrierDescription = description;

		changes.MarkChanged(list);
	}

	/// <summary>Drops every step of a history and what open groups hold of it.</summary>
	internal void Clear(UndoStepList list, UndoChangeSet changes)
	{
		UndoLoss loss = new(UndoDropKind.Cleared, "a history was cleared");

		IEnumerable<UndoNode> held = _open
			.Select(open => TakeOut(open, change => change.IsOn(list), loss))
			.OfType<UndoNode>();

		Leave([.. list.Done, .. list.Undone, .. held], loss, changes);

		list.BarrierDescription = null;
		changes.MarkChanged(list);
	}

	/// <summary>Notes in the histories of a change that the document holds it now.</summary>
	private static void Note(UndoChange change, UndoChangeSet changes)
	{
		foreach (UndoStepList list in change.Lists)
		{
			bool wasDirty = list.IsDirty;
			list.Enter(change);

			if (list.IsDirty != wasDirty)
				changes.MarkChanged(list);
		}
	}

	/// <summary>
	/// Merges a new entry into the newest step of its author, unless a later change overlaps what the step would then hold.
	/// </summary>
	private bool TryMerge(UndoChange newer, UndoChangeSet changes)
	{
		if (!newer.CanMerge)
			return false;

		UndoStepList list = newer.Lists[0];
		UndoAuthorKey author = new(NameOf(newer.Entry.Author));

		if (list.Choose(redo: false, author) is not { IsGroup: false, IsSealed: false } newest)
			return false;

		UndoChange older = newest.Changes[0];

		// A capture that began before the older entry holds the older state of the two, which the merge would throw away.
		if (!older.CanMerge || newer.First < older.Last)
			return false;

		UndoPlaces places = UndoPlaces.Union([older.Places, newer.Places]);

		if (list.IsSaved(older) || IsFollowed(older, places, list))
			return false;

		// The older entry is code of the host, and one that throws absorbed nothing.
		if (!CallbackContainment.TryRun(() => older.Entry.TryMerge(newer.Entry), reportFault, out bool merged) || !merged)
			return false;

		Extend(newest, older, places, newer.Last, changes);
		changes.Dispose(newer);

		return true;
	}

	private static bool IsOver(UndoChange change, UndoNode node, UndoStepList list) =>
		change.IsOn(list) && node.Changes.Any(below => below.IsOn(list) && change.LiesOver(below));

	/// <summary>Whether another change of the places came after a change began, so the change can take in no more.</summary>
	private bool IsFollowed(UndoChange change, UndoPlaces places, UndoStepList list)
	{
		return list.Since(change.First).SelectMany(node => node.Changes).Any(Follows)
			|| _open.Exists(open => open.Changes.Exists(Follows) || (open.Began is not null && open.Holds(list, places)));

		bool Follows(UndoChange other) => other != change && other.Last > change.First && other.IsOn(list) && other.Places.Overlaps(places);
	}

	private void Extend(UndoNode node, UndoChange change, UndoPlaces places, long last, UndoChangeSet changes)
	{
		long bytesBefore = node.Bytes;

		node.Extend(change, places, last);
		EndRedo(node, changes);

		foreach (UndoStepList list in node.Lists)
		{
			list.Update(node, bytesBefore);
			changes.MarkChanged(list);
		}

		changes.Report(node, UndoStepChangeKind.Extended);

		foreach (UndoStepList list in node.Lists)
			KeepLimits(list, node.Authors, changes);
	}

	private void EndRedo(UndoNode node, UndoChangeSet changes)
	{
		IEnumerable<UndoNode> ended = node.Lists.SelectMany(list =>
			list.Undone.Where(undone => undone.Authors.Any(node.Authors.Contains) || undone.Overlaps(node, list))
		);

		Leave([.. ended], new UndoLoss(UndoDropKind.RedoEnded, "a new step ended the redo under it"), changes);
	}

	/// <summary>Makes one step of a new step and every done step that lies over it and under it at once.</summary>
	private static UndoNode Join(UndoNode node, UndoChangeSet changes)
	{
		// A circle needs a step that lies over the new one, and nothing came later than most new steps.
		if (node.Lists.All(list => list.LastChange < node.First))
			return node;

		HashSet<UndoNode> knot = Reach(node, (other, reached, list) => other.LiesOver(reached, list));
		knot.IntersectWith(Reach(node, (other, reached, list) => reached.LiesOver(other, list)));

		if (knot.Count == 0)
			return node;

		foreach (UndoNode member in knot)
		{
			foreach (UndoStepList list in member.Lists)
			{
				list.Remove(member);
				changes.MarkChanged(list);
			}

			member.IsListed = false;
			changes.Report(member, UndoStepChangeKind.Joined);
		}

		return UndoNode.Join([.. knot, node]);
	}

	/// <summary>Finds the done steps that a relation connects to a new step, over any number of steps.</summary>
	private static HashSet<UndoNode> Reach(UndoNode node, Func<UndoNode, UndoNode, UndoStepList, bool> connects)
	{
		HashSet<UndoNode> found = [];
		Queue<UndoNode> open = new([node]);

		while (open.TryDequeue(out UndoNode? reached))
		{
			foreach (UndoStepList list in reached.Lists)
			{
				foreach (UndoNode other in list.Done)
				{
					if (other != reached && !found.Contains(other) && connects(other, reached, list))
					{
						_ = found.Add(other);
						open.Enqueue(other);
					}
				}
			}
		}

		return found;
	}

	/// <summary>Drops the oldest step beyond the depth of an author, and the oldest ones beyond the byte budget.</summary>
	private void KeepLimits(UndoStepList list, IReadOnlyList<string?> authors, UndoChangeSet changes)
	{
		UndoLoss loss = new(UndoDropKind.LimitReached, "a later step over it left the history");

		// A new step adds one to the depth of each of its authors, so one step each brings the depth back.
		foreach (string? author in authors)
		{
			if (list.DepthOf(author) > list.Options.MaxDepth)
				Leave([list.DoneBy(author).First()], loss, changes);
		}

		while (list.Bytes > list.Options.MaxEstimatedBytes && Oldest() is { } oldest)
			Leave([oldest], loss, changes);

		// The step with the last change stays even when it alone is larger than the budget. A step that runs leaves only when
		// its run ends, so the next record brings the budget back.
		UndoNode? Oldest() =>
			list.Done.SkipLast(1).Where(IsIdle).Take(1).Concat(list.Undone.Where(IsIdle)).MinBy(node => node.Last);

		bool IsIdle(UndoNode node) => !_running.Contains(node);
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

	private static void Remove(UndoNode node, UndoDropKind kind, UndoChangeSet changes)
	{
		if (node.IsListed)
		{
			node.IsListed = false;
			node.WasListed = true;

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
	}

	/// <summary>
	/// Takes what a step lies over out of the open groups, because the step stays in the document for good.
	/// </summary>
	/// <returns>What the open groups lost, each as a step that leaves at once.</returns>
	private UndoNode[] TakeOutUnder(UndoNode node, UndoLoss loss) =>
		[.. _open.Select(open => TakeOut(open, node.LiesOver, loss)).OfType<UndoNode>()];

	/// <summary>
	/// Marks the open captures that began before a step at one of its places, because their old state does not hold the step,
	/// which stays in the document for good.
	/// </summary>
	private void Cover(UndoNode node, UndoLoss loss)
	{
		foreach (UndoOpenChange open in _open)
		{
			if (open.Began < node.Last && node.Lists.Any(list => open.Holds(list, node.StepIn(list).Places)))
				open.CoveredBy ??= loss;
		}
	}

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

		// The entries of a group that a revert runs are in use, so they leave when the revert ends.
		if (open.IsReverting)
		{
			open.TakenBy ??= loss;
			return null;
		}

		_ = open.Changes.RemoveAll(lost.Contains);
		open.DropCause ??= loss.Cause;

		return new UndoNode(open.Description, [open.Author], lost, isGroup: true);
	}
}
