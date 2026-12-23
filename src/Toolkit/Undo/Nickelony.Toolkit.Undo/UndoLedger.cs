namespace Nickelony.Toolkit.Undo;

/// <summary>
/// Puts steps on the lists and takes them off: what a new step ends, what becomes one step with it, and what leaves together
/// with a step.
/// </summary>
/// <remarks>
/// A step that is in use stays where it is, and what happened to it takes effect at the end of the use. The caller holds the
/// lock of the tracker, and the change set collects what is to dispose, to announce and to report once it is released.
/// </remarks>
/// <param name="activity">What is in progress, which holds steps in use and changes that no list holds yet.</param>
internal sealed class UndoLedger(UndoActivity activity)
{
	/// <summary>Puts a new step on its lists.</summary>
	internal void Enter(UndoNode node, UndoChangeSet changes)
	{
		EndRedo(node, extended: null, changes);
		Put(Join(node, changes), changes);
	}

	/// <summary>
	/// Drops a change of an author that leaves no step, which ends the redo of the author as every record does.
	/// </summary>
	internal void DropAtOnce(UndoNode node, UndoLoss loss, UndoChangeSet changes)
	{
		EndRedo(node, extended: null, changes);
		Leave([node], loss, changes);
	}

	/// <summary>Makes a change of a step stand for a later one as well.</summary>
	internal void Extend(UndoNode node, UndoChange change, UndoPlaces places, long last, UndoEntryDescriptor descriptor, UndoChangeSet changes)
	{
		long bytesBefore = node.Bytes;

		node.Extend(change, places, last, descriptor);
		EndRedo(node, change, changes);

		foreach (UndoStepList list in node.Lists)
		{
			list.Update(node, bytesBefore);
			changes.MarkChanged(list);
		}

		changes.Report(node, UndoStepChangeKind.Extended);
		Settle(node, changes);
	}

	/// <summary>Puts steps in the place of others that hold the same changes, for which hosts keep the same steps.</summary>
	/// <remarks>The first step of each side is the one in use.</remarks>
	internal void Exchange(UndoNode[] before, UndoNode[] after, UndoChangeSet changes)
	{
		foreach (UndoNode old in before)
			TakeOff(old, changes);

		foreach (UndoNode node in after)
		{
			foreach (UndoNode old in before)
				node.Adopt(old);

			foreach (UndoStepList list in node.Lists)
				list.Add(node);

			node.IsListed = true;
		}

		activity.MovePin(from: before[0], to: after[0]);
	}

	/// <summary>
	/// Ends the use of a step by a run or a merge, and does what the rules decided for the step meanwhile: it leaves, or it
	/// takes its place among the others.
	/// </summary>
	/// <param name="node">The step.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <param name="own">Why the use itself ends the step, or <see langword="null"/> when it does not.</param>
	internal void EndUse(UndoNode node, UndoChangeSet changes, UndoLoss? own = null)
	{
		UndoLoss? meanwhile = activity.Unpin(node);

		// What other flows decided was not asked for by the call that used the step.
		if (own is null)
			changes.RequestedBy = null;

		// The use says why the step leaves, and what ended it meanwhile still says where its histories end.
		if (own is not null && meanwhile is not null)
			own = own with { BarrierDescriptions = meanwhile.Then(own).BarrierDescriptions };

		if ((own ?? meanwhile) is { } loss)
			Leave([node], loss, changes);

		Settle(node, changes);
	}

	/// <summary>
	/// Brings a step under the rules of the lists again, whatever changed it where it is: it joins the steps that lie over
	/// it and under it by now, and its histories keep their limits.
	/// </summary>
	/// <remarks>Nothing happens to a step in use, which comes here at the end of the use.</remarks>
	internal void Settle(UndoNode node, UndoChangeSet changes)
	{
		if (node is { IsListed: true, IsDone: true, Pin: null } && Join(node, changes) is { } joined && joined != node)
			Put(joined, changes);

		KeepLimits(node.Lists, changes);
	}

	/// <summary>
	/// Drops steps with everything that depends on them, and lets the histories in which the loss happened say what ended
	/// there.
	/// </summary>
	internal void Leave(IReadOnlyCollection<UndoNode> nodes, UndoLoss loss, UndoChangeSet changes)
	{
		Queue<UndoNode> leaving = new();
		Dictionary<UndoStepList, (UndoNode? Oldest, UndoPin[] Beside)> ends = [];

		Drop(nodes, loss);

		while (leaving.TryDequeue(out UndoNode? node))
		{
			foreach (UndoStepList list in node.Lists)
			{
				foreach (UndoChange change in node.Changes.Where(change => node.IsDone && change.IsOn(list)))
					activity.Cover(list, change.Places, before: change.Last, loss);

				if (loss.IsAlone)
				{
					// What an undone step changed is not in the document, so nothing stays there that a later merge would reach under.
					if (node.IsDone)
						StayAlone(node, list);

					continue;
				}

				Drop(
					node.IsDone
						? list.Done.Concat(list.Undone).Where(other => node.LiesOver(other, list))
						: list.Undone.Where(other => other.LiesOver(node, list)),
					loss.ForOthers()
				);
			}

			if (!node.IsDone)
				continue;

			activity.EndUsesUnder(node, loss);

			if (!loss.IsAlone)
				Drop(activity.TakeOut(node.LiesOver, loss.ForOthers()), loss.ForOthers());
		}

		foreach (UndoStepList list in nodes.Where(node => node.Pin is null).SelectMany(node => node.Lists))
		{
			if (loss.BarrierDescriptions.TryGetValue(list, out string? description))
				EndAt(list, description);
		}

		void Drop(IEnumerable<UndoNode> steps, UndoLoss cause)
		{
			foreach (UndoNode step in steps.Distinct().ToArray())
			{
				if (step.Pin is { } pin)
				{
					pin.Lose(cause);
					continue;
				}

				if (step is { IsListed: true, IsDone: true })
					EndLists(step);

				Remove(step, cause, changes);
				leaving.Enqueue(step);
			}
		}

		// A list ends at this loss once its oldest step leaves, and no longer at the last barrier. A loss that did not happen in
		// this history has no text for it. Which step is the oldest one is asked before the first of them leaves.
		void EndLists(UndoNode step)
		{
			foreach (UndoStepList list in step.Lists.Where(list => list.KeepsSteps))
			{
				if (!ends.TryGetValue(list, out (UndoNode? Oldest, UndoPin[] Beside) end))
					ends.Add(list, end = FindEnd(list));

				if (end.Oldest != step)
					continue;

				if (loss.BarrierDescriptions.TryGetValue(list, out string? description))
				{
					EndAt(list, description);
					continue;
				}

				list.BarrierDescription = null;

				foreach (UndoPin pin in end.Beside)
					pin.EndAt(list, description: null);
			}
		}
	}

	/// <summary>
	/// Finds the oldest step of a history and, among what is in use, everything that would not take the step along.
	/// </summary>
	private (UndoNode? Oldest, UndoPin[] Beside) FindEnd(UndoStepList list) =>
		list.List(redo: false, author: null).LastOrDefault() is { } oldest ? (oldest, activity.FindPinsBeside(oldest, list)) : (null, []);

	/// <summary>
	/// Notes in a history that the changes of a step stay in the document without the step: no entry under them can cover
	/// more, and none that is left takes in a newer one.
	/// </summary>
	private void StayAlone(UndoNode node, UndoStepList list)
	{
		foreach (UndoChange under in list.Done.SelectMany(other => other.Changes).Concat(activity.OpenChanges).Where(node.LiesOver))
			under.IsCovered = true;

		list.Seal();
	}

	/// <summary>Lets a history name what its undo list ends at, whatever ended a step in use there before.</summary>
	private void EndAt(UndoStepList list, string? description)
	{
		list.BarrierDescription = description;
		activity.EndAt(list, description);
	}

	private static void Remove(UndoNode node, UndoLoss loss, UndoChangeSet changes)
	{
		if (node.IsListed)
		{
			node.IsListed = false;

			foreach (UndoStepList list in node.Lists)
				list.Remove(node);

			changes.Report(node, UndoStepChangeKind.Dropped, loss.Kind);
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

	/// <summary>Takes a step off its lists, where another one replaces it.</summary>
	private static void TakeOff(UndoNode node, UndoChangeSet changes)
	{
		foreach (UndoStepList list in node.Lists)
		{
			list.Remove(node);
			changes.MarkChanged(list);
		}

		node.IsListed = false;
	}

	/// <summary>Makes one step of a step and every done step that lies over it and under it at once.</summary>
	/// <returns>The joined step, which is on no list yet, or the step itself when it joins none.</returns>
	private static UndoNode Join(UndoNode node, UndoChangeSet changes)
	{
		HashSet<UndoNode> circle = UndoStepWalker.FindCircle(node);

		if (circle.Count == 0)
			return node;

		UndoNode[] members = [.. circle, node];

		foreach (UndoNode member in members.Where(member => member.IsListed))
		{
			TakeOff(member, changes);
			changes.Report(member, UndoStepChangeKind.Joined);
			member.Release();
		}

		return UndoNode.Join(members);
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
		KeepLimits(node.Lists, changes);
	}

	/// <summary>Drops the undone steps that a record contradicts.</summary>
	/// <param name="node">The step that holds what was recorded.</param>
	/// <param name="extended">
	/// The change of the step that alone took in something new, or <see langword="null"/> when the whole step is new.
	/// </param>
	/// <param name="changes">The changes that the caller completes.</param>
	private void EndRedo(UndoNode node, UndoChange? extended, UndoChangeSet changes)
	{
		IEnumerable<UndoNode> ended = (extended?.Lists ?? node.Lists).SelectMany(list =>
		{
			UndoPlaces places = extended?.Places ?? node.StepIn(list).Places;

			return list.Undone
				.Concat(activity.UndoneNow(list))
				.Where(undone => undone.Authors.Any(node.Authors.Contains) || undone.StepIn(list).Places.Overlaps(places));
		});

		Leave([.. ended], new UndoLoss(UndoDropKind.RedoEnded, "a new step ended the redo under it"), changes);
	}

	/// <summary>
	/// Drops the oldest steps of each author who has too many, and the oldest ones beyond the byte budget, once no run or
	/// merge uses a step of the history and as long as the newest steps stay.
	/// </summary>
	private void KeepLimits(IEnumerable<UndoStepList> lists, UndoChangeSet changes)
	{
		UndoLoss loss = new(UndoDropKind.LimitReached, "a later step over it left the history");

		foreach (UndoStepList list in lists)
		{
			while (!activity.UsesStepOf(list) && list.FindStepBeyondLimits(activity.OpenChanges) is { } oldest)
				Leave([oldest], loss, changes);
		}
	}
}
