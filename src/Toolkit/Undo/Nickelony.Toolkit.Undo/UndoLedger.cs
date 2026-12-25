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
	private static readonly UndoLoss s_limit = new(UndoDropKind.LimitReached, "a later step over it left the history");
	private static readonly UndoLoss s_noSteps = new(UndoDropKind.Barrier, "a history of it keeps no steps");

	/// <summary>Puts a new step on its lists.</summary>
	/// <remarks>
	/// Whoever records a change ends the redo with <see cref="EndRedo"/> in that call, and not here, because an answer of
	/// the host can lie between the two.
	/// </remarks>
	/// <param name="node">The step.</param>
	/// <param name="loss">
	/// What ended a part of the step, so it leaves at once as a whole and counts against no limit, or <see langword="null"/>
	/// for a step that stays.
	/// </param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void Enter(UndoNode node, UndoLoss? loss, UndoChangeSet changes)
	{
		// A history without steps ends at the step that it does not keep, and no longer at the barrier before it.
		foreach (UndoStepList list in node.Lists.Where(list => !list.KeepsSteps))
			list.BarrierDescription = null;

		if (DropHidden([node], loss ?? s_noSteps, changes))
			return;

		UndoNode joined = Join(node, changes);

		EndRefusals(joined);
		List(joined, changes);

		if (loss is not null)
			Leave([joined], loss, changes);
		else
			KeepLimits(joined.Lists, changes);
	}

	/// <summary>
	/// Changes the depth of a history that has steps already, and drops the oldest ones that are too many now.
	/// </summary>
	/// <remarks>
	/// Without depth, a history keeps no step of its own, also not the newest. It hides the steps that it shares with others
	/// and shows them again once it has a depth, so its events say so.
	/// </remarks>
	internal void ChangeDepth(UndoStepList list, int maxDepth, UndoChangeSet changes)
	{
		bool wasShown = list.KeepsSteps;

		if (wasShown && maxDepth == 0)
		{
			if (list.Done.Count > 0)
				list.BarrierDescription = null;

			foreach (UndoNode node in list.Done.Concat(list.Undone))
				changes.Report(node, list, UndoStepChangeKind.Dropped, UndoDropKind.LimitReached);
		}

		list.MaxDepth = maxDepth;
		changes.MarkChanged(list);

		_ = DropHidden([.. list.Done, .. list.Undone], s_limit, changes);

		if (!wasShown && maxDepth > 0)
		{
			foreach (UndoNode node in list.Done.Concat(list.Undone))
				changes.Report(node, list, UndoStepChangeKind.Recorded);

			foreach (UndoNode node in list.Undone)
				changes.Report(node, list, UndoStepChangeKind.Undone);
		}

		KeepLimits([list], changes);
	}

	/// <summary>Drops the undone steps that a record contradicts.</summary>
	/// <param name="node">The step that holds what was recorded.</param>
	/// <param name="extended">
	/// The change of the step that alone took in something new, or <see langword="null"/> when the whole step is new.
	/// </param>
	/// <param name="changes">The changes that the caller completes.</param>
	internal void EndRedo(UndoNode node, UndoChange? extended, UndoChangeSet changes)
	{
		IEnumerable<UndoNode> ended = node.Lists.SelectMany(list =>
		{
			UndoPlaces places = extended?.Places ?? node.StepIn(list).Places;

			return list.Undone
				.Concat(activity.UndoneNow(list))
				.Where(undone => undone.Authors.Any(node.Authors.Contains) || undone.StepIn(list).Places.Overlaps(places));
		});

		Leave([.. ended], new UndoLoss(UndoDropKind.RedoEnded, "a new step ended the redo under it"), changes);
	}

	/// <summary>Makes a change of a step stand for a later one as well.</summary>
	internal void Extend(UndoNode node, UndoChange change, UndoPlaces places, long last, UndoEntryDescriptor descriptor, UndoChangeSet changes)
	{
		long bytesBefore = node.Bytes;

		node.Extend(change, places, last, descriptor);
		EndRefusals(node);

		foreach (UndoStepList list in node.Lists)
		{
			list.Update(node, bytesBefore);
			changes.MarkChanged(list);
		}

		changes.Report(node, UndoStepChangeKind.Extended);
		Settle(node, changes);
	}

	/// <summary>Forgets the refused undo of the steps that a new or extended step comes before.</summary>
	/// <remarks>
	/// The step of another author at another place keeps nobody from the refused one, so it leaves the way past that open,
	/// however often that author records.
	/// </remarks>
	private static void EndRefusals(UndoNode newer)
	{
		IEnumerable<UndoNode> refused = newer.Lists.SelectMany(list => list.Done).Where(node => node.WasRefused);

		foreach (UndoNode node in refused.Where(node => node.Authors.Any(newer.Authors.Contains) || newer.LiesOver(node)))
			node.WasRefused = false;
	}

	/// <summary>Takes changes out of a step that is in use, because their entries can never run again.</summary>
	/// <param name="node">The step, which keeps at least one change.</param>
	/// <param name="gone">The changes.</param>
	/// <param name="loss">Why they leave.</param>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <returns>The step without them, which leaves the histories that it has no change in any more.</returns>
	internal UndoNode Reduce(UndoNode node, IReadOnlySet<UndoChange> gone, UndoLoss loss, UndoChangeSet changes)
	{
		UndoNode rest = node.Without(gone);

		foreach (UndoStepList list in node.Lists.Except(rest.Lists))
		{
			node.StepIn(list).Node = null;

			// A list no longer ends at its last barrier once its oldest step leaves.
			if (list.FindLastToUndo(author: null) == node)
				list.BarrierDescription = null;

			if (list.KeepsSteps)
				changes.Report(node, list, UndoStepChangeKind.Dropped, loss.Kind);
		}

		Exchange([node], [rest], changes);

		if (node.PartOf(gone.Contains) is { } left)
			Leave([left], loss, changes);

		return rest;
	}

	/// <summary>Puts steps in the place of others whose changes they hold, for which hosts keep the same steps.</summary>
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
	/// it and under it by now, it leaves when no history shows it any more, and its histories keep their limits.
	/// </summary>
	/// <remarks>Nothing happens to a step in use, which comes here at the end of the use.</remarks>
	internal void Settle(UndoNode node, UndoChangeSet changes)
	{
		if (node.IsListed && DropHidden([node], s_noSteps, changes))
			return;

		if (node is { IsListed: true, IsDone: true, Pin: null } && Join(node, changes) is { } joined && joined != node)
			List(node = joined, changes);

		KeepLimits(node.Lists, changes);
	}

	/// <summary>
	/// Drops steps with everything that depends on them, and lets the histories in which the loss happened say what ended
	/// there.
	/// </summary>
	internal void Leave(IReadOnlyCollection<UndoNode> nodes, UndoLoss loss, UndoChangeSet changes)
	{
		Queue<UndoNode> leaving = new();
		Dictionary<UndoStepList, UndoNode?> oldest = [];

		Drop(nodes, loss);

		while (leaving.TryDequeue(out UndoNode? node))
		{
			foreach (UndoStepList list in node.Lists)
			{
				foreach (UndoChange change in node.Changes.Where(change => node.IsDone && change.IsOn(list)))
					activity.Cover(list, change.Places, before: change.Last, () => loss);

				if (loss.IsAlone)
				{
					IEnumerable<UndoNode> ended;

					if (node.IsDone)
					{
						LeaveBehind(node, list, loss.IsForgotten, changes);

						// Only a change of an open group has undone steps under it, because no commit ended their redo. It would write over the change.
						ended = list.Undone.Where(other => node.LiesOver(other, list));
					}
					else
					{
						TakeAway(node, list);

						// Nothing brings back the state for which these were made, so their undo would write a state that nobody made.
						ended = list.Undone.Where(other => other.Changes.Any(change => !change.ChecksContent && node.LiesUnder(change, list)));
					}

					Drop(ended, loss.ForOthers());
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

			// What a run found gone can lie over the rest of the same step, which the run still uses.
			if (!loss.IsAlone || loss.IsForgotten)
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

		// A list no longer ends at its last barrier once its oldest step leaves, which is asked before the first step does. What
		// this loss itself says there follows when all of them left.
		void EndLists(UndoNode step)
		{
			foreach (UndoStepList list in step.Lists)
			{
				if (!oldest.TryGetValue(list, out UndoNode? last))
					oldest.Add(list, last = list.FindLastToUndo(author: null));

				if (last == step)
					list.BarrierDescription = null;
			}
		}
	}

	/// <summary>
	/// Notes in a history that the changes of a step can stay in the document without the step, so no entry under them can
	/// cover more or take in a newer one. Under forgotten changes, no entry runs without a look either.
	/// </summary>
	/// <remarks>
	/// The doubt can last longer than its cause. The undo of a step between the two can write what the step below had left, and
	/// nothing here compares the places and the order that would show it. The history then has unsaved changes until the next
	/// save although the document equals the file, which asks the user once too often and loses nothing.
	/// </remarks>
	private void LeaveBehind(UndoNode node, UndoStepList list, bool isForgotten, UndoChangeSet changes)
	{
		foreach (UndoNode other in list.Done)
		{
			if (Mark(other.Changes))
				Array.ForEach(other.Lists, changes.MarkChanged);
		}

		foreach (UndoOpenChange open in activity.OpenGroups)
			_ = Mark(open.Changes);

		// Returns whether an entry that could run before cannot run any more.
		bool Mark(IEnumerable<UndoChange> others)
		{
			bool isRefused = false;

			foreach (UndoChange under in others.Where(node.LiesOver))
			{
				under.IsCovered = true;
				under.DoubtIn([list]);

				isRefused |= isForgotten && under.ForgetIn(list);
			}

			return isRefused;
		}
	}

	/// <summary>
	/// Notes in a history that the changes of an undone step stay out of the document. An undone step over them was made for
	/// a state that holds them, so its undo after a redo does not lead back to the state of now.
	/// </summary>
	/// <remarks>
	/// Nothing stays in the document that a later merge would reach under, so the merges of the done steps go on.
	/// </remarks>
	private static void TakeAway(UndoNode node, UndoStepList list)
	{
		foreach (UndoChange over in list.Undone.SelectMany(other => other.Changes).Where(change => node.LiesUnder(change, list)))
			over.DoubtIn([list]);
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

	private static void List(UndoNode node, UndoChangeSet changes)
	{
		foreach (UndoStepList list in node.Lists)
		{
			list.Add(node);
			changes.MarkChanged(list);
		}

		node.IsListed = true;

		changes.Report(node, UndoStepChangeKind.Recorded);
	}

	/// <summary>
	/// Drops those of some steps that no history shows, because each history of them keeps no steps. Nobody could run or drop
	/// such a step.
	/// </summary>
	/// <returns>Whether one of them left.</returns>
	private bool DropHidden(IEnumerable<UndoNode> nodes, UndoLoss loss, UndoChangeSet changes)
	{
		UndoNode[] hidden = [.. nodes.Where(node => !node.Lists.Any(list => list.KeepsSteps))];
		Leave(hidden, loss, changes);

		return hidden.Length > 0;
	}

	/// <summary>
	/// Drops the oldest steps of each author who has too many, and the oldest ones beyond the byte budget, once no run or
	/// merge uses a step of the history and as long as the newest steps stay.
	/// </summary>
	private void KeepLimits(IEnumerable<UndoStepList> lists, UndoChangeSet changes)
	{
		foreach (UndoStepList list in lists)
		{
			while (!activity.UsesStepOf(list) && list.FindStepBeyondLimits(activity.OpenGroups) is { } oldest)
				Leave([oldest], s_limit, changes);
		}
	}
}
