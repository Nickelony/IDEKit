namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What is in progress in the histories of a tracker: open groups and captures, runs, the blocks of the host, and the steps
/// whose entries code of the host uses at this moment.
/// </summary>
/// <remarks>
/// It answers who holds a place, and it notes for everything in progress what happened to the changes under it. The owner of
/// each decides at its end what that means. The caller holds the lock of the tracker.
/// </remarks>
internal sealed class UndoActivity
{
	private readonly List<UndoOpenChange> _open = [];
	private readonly List<UndoPlayback> _runs = [];
	private readonly List<UndoNode> _pinned = [];
	private readonly List<UndoPendingGroup> _pending = [];

	/// <summary>
	/// The blocks that the host has open. The list itself never changes, so a call reads it without the lock.
	/// </summary>
	internal IReadOnlyList<UndoBlock> Blocks { get; private set; } = [];

	// ---- Places.

	internal void Begin(UndoBlock block) => Blocks = [.. Blocks, block];

	/// <returns>Whether the block was there until now.</returns>
	internal bool End(UndoBlock block)
	{
		int before = Blocks.Count;
		Blocks = [.. Blocks.Where(other => other != block)];

		return Blocks.Count < before;
	}

	/// <summary>Ends every block of a history that is removed.</summary>
	internal void EndBlocks(UndoStepList list) => Blocks = [.. Blocks.Where(block => block.List != list)];

	/// <summary>Finds the block that keeps a call from running a step, whatever else lies in the way of the step.</summary>
	internal UndoBlock? FindBlock(UndoNode node, UndoCallContext caller) =>
		Blocks.FirstOrDefault(block => block.Holds(node) && caller.Blocks.Contains(block));

	/// <summary>Finds the open change that lies in the way of a step in one of its histories.</summary>
	/// <param name="node">The step.</param>
	/// <param name="list">The history.</param>
	/// <param name="caller">
	/// What the call has open itself. It does not wait for its own groups, but what they changed over the step lies in
	/// the way like a step.
	/// </param>
	/// <param name="whole">The group that the step stands for, or anything else for none.</param>
	internal UndoOpenChange? FindHolder(UndoNode node, UndoStepList list, UndoCallContext caller, object? whole)
	{
		UndoPlaces places = node.StepIn(list).Places;

		return _open.Find(open =>
			open != whole && (caller.Owns(open) ? open.Changes.Any(change => node.LiesUnder(change, list)) : open.Holds(list, places))
		);
	}

	/// <summary>
	/// Holds places for a change that begins, unless another change in progress or a run holds one of them.
	/// </summary>
	/// <param name="open">The change, which is open already or opens with this call.</param>
	/// <param name="list">The history that the places count for.</param>
	/// <param name="places">The places to hold.</param>
	/// <param name="caller">What the call has open itself and the run that it comes from, whose places are free to
	/// it.</param>
	/// <returns>What holds a place already, or <see langword="null"/> when the change holds the places now.</returns>
	internal UndoStep? Take(UndoOpenChange open, UndoStepList list, UndoPlaces places, UndoCallContext caller)
	{
		if (FindHolder(open, list, places, caller) is { } holder)
			return holder.StepIn(list);

		if (FindRun(list, places, caller) is { } run)
			return (run.Step ?? run.Part).ShownNear(list);

		Hold(open, list, places);
		return null;
	}

	/// <summary>Holds places for a change that does not ask who else holds them.</summary>
	internal void Hold(UndoOpenChange open, UndoStepList list, UndoPlaces places)
	{
		open.Take(list, places);

		if (!_open.Contains(open))
			_open.Add(open);
	}

	internal void Open(UndoOpenChange open) => _open.Add(open);

	/// <summary>Frees the places of a change that ended.</summary>
	/// <returns>Whether the change was open until now.</returns>
	internal bool Close(UndoOpenChange open) => _open.Remove(open);

	/// <summary>Lets a group wait for its places, which <see cref="OpenPending"/> gives it.</summary>
	internal void Await(UndoPendingGroup pending) => _pending.Add(pending);

	/// <summary>
	/// Opens the waiting groups whose places are free, in the order in which they came, so who takes a place again at
	/// once does not pass the one who waits for it. One whose token was canceled waits no longer.
	/// </summary>
	/// <remarks>
	/// Only the end of a whole change asks it. Within one change, a place can go from one holder to the next, as from a capture
	/// to the group that takes its entry, and it is free for nobody in between.
	/// </remarks>
	internal void OpenPending()
	{
		foreach (UndoPendingGroup pending in _pending.ToArray())
		{
			if (pending.CancellationToken.IsCancellationRequested)
				pending.Cancel();
			else if (
				FindHolder(pending.Content, pending.List, pending.Places, pending.Caller) is null
				&& FindRun(pending.List, pending.Places, pending.Caller) is null
			)
			{
				Hold(pending.Content, pending.List, pending.Places);
				pending.Grant();
			}
			else
				continue;

			_ = _pending.Remove(pending);
		}
	}

	private UndoOpenChange? FindHolder(UndoOpenChange open, UndoStepList list, UndoPlaces places, UndoCallContext caller) =>
		_open.Find(other => other != open && !caller.Owns(other) && other.Holds(list, places));

	private UndoPlayback? FindRun(UndoStepList list, UndoPlaces places, UndoCallContext caller) =>
		_runs.Find(run => !caller.IsInside(run) && run.Part.IsOn(list) && run.Part.StepIn(list).Places.Overlaps(places));

	/// <summary>The open groups and undecided merges that hold a change.</summary>
	internal IEnumerable<UndoOpenChange> OpenGroups => _open.Where(open => open.Changes.Count > 0);

	/// <summary>The changes that open groups and undecided merges hold, which no list holds yet.</summary>
	internal IEnumerable<UndoChange> OpenChanges => _open.SelectMany(open => open.Changes);

	/// <summary>Whether a run or a change in progress has a part in a history.</summary>
	internal bool IsInUse(UndoStepList list) =>
		_runs.Exists(run => run.Part.IsOn(list))
		|| _open.Exists(open => open.Taken.Any(taken => taken.List == list) || open.Changes.Any(change => change.IsOn(list)));

	/// <summary>Those of <see cref="OpenChanges"/> that came after a number.</summary>
	internal IEnumerable<UndoChange> OpenChangesSince(long number) => _open.SelectMany(open => open.ChangesSince(number));

	/// <summary>Whether an open capture holds one of the places.</summary>
	internal bool IsCaptured(UndoStepList list, UndoPlaces places) => _open.Exists(open => open.IsCapture && open.Holds(list, places));

	/// <summary>
	/// Whether an open capture holds one of the places that read its old state after a number, or reads a state now.
	/// </summary>
	internal bool HasCaptureSince(UndoStepList list, UndoPlaces places, long number) =>
		_open.Exists(open => (open.Began > number || IsReadBeside(open)) && open.Holds(list, places));

	// ---- Runs.

	internal void Begin(UndoPlayback run) => _runs.Add(run);

	internal void End(UndoPlayback run) => _ = _runs.Remove(run);

	/// <summary>
	/// Whether the entries of a run change the document of a history, which then holds a state that no list describes.
	/// </summary>
	internal bool IsRunning(UndoStepList list) => RunningOn(list).Any();

	/// <summary>The runs whose entries change the document of a history.</summary>
	internal IEnumerable<UndoPlayback> RunningOn(UndoStepList list) => _runs.Where(run => run.HasTurned && run.Part.IsOn(list));

	/// <summary>
	/// Whether a run, a capture or an amendment changes the document of a history, which can then hold a half of a change.
	/// </summary>
	internal bool IsChanging(UndoStepList list) =>
		IsRunning(list) || _open.Exists(open => (open.IsCapture || open.IsAmendment) && open.Taken.Any(taken => taken.List == list));

	/// <summary>
	/// The steps whose entries are being undone, which the rules see as undone although the list holds them as done until the
	/// run ended.
	/// </summary>
	internal IEnumerable<UndoNode> UndoneNow(UndoStepList list) =>
		RunningOn(list).Where(run => !run.IsRedo).Select(run => run.Step).OfType<UndoNode>();

	/// <summary>Whether the entry of a run changes one of the places at this moment.</summary>
	internal bool IsWorkedOn(UndoStepList list, UndoPlaces places) =>
		_runs.Exists(run => run.Turning is { } turning && turning.IsOn(list) && turning.Places.Overlaps(places));

	/// <summary>Finds the run whose entry changes a place of a capture at this moment.</summary>
	internal UndoPlayback? FindTurn(UndoOpenChange capture) =>
		_runs.Find(run => run.Turning is { } turning && turning.Lists.Any(list => capture.Holds(list, turning.Places)));

	// ---- Steps in use.

	/// <summary>Keeps a step where it is while code of the host uses its entries.</summary>
	internal void Pin(UndoNode node)
	{
		node.Pin = new UndoPin();
		_pinned.Add(node);
	}

	/// <summary>Ends the use of a step.</summary>
	/// <returns>Why the step has to leave now, or <see langword="null"/> when nothing ended it meanwhile.</returns>
	internal UndoLoss? Unpin(UndoNode node)
	{
		UndoLoss? loss = node.IsDone ? node.Pin?.IfDone : node.Pin?.IfUndone;

		_ = _pinned.Remove(node);
		node.Pin = null;

		return loss;
	}

	/// <summary>Hands the use of a step over to the step that took its place.</summary>
	internal void MovePin(UndoNode from, UndoNode to)
	{
		(to.Pin, from.Pin) = (from.Pin, null);

		_ = _pinned.Remove(from);
		_pinned.Add(to);
	}

	internal bool UsesStepOf(UndoStepList list) => _pinned.Exists(node => node.Lists.Contains(list));

	// ---- What left for good.

	/// <summary>Notes that a step left for good in what runs and merges use of the changes under it.</summary>
	/// <remarks>
	/// The list holds a step as undone while its redo runs, although the document holds it already. Under a step that left
	/// alone only the entries can tell what still holds, and a run asked them before.
	/// </remarks>
	internal void EndUsesUnder(UndoNode node, UndoLoss loss)
	{
		foreach (UndoNode under in _pinned.Where(node.LiesOver))
			under.Pin?.Lose(loss.ForOthers());

		foreach (UndoOpenChange open in _open.Where(open => open.Pin is not null && open.Changes.Any(node.LiesOver)))
			open.Pin?.Lose(loss.ForOthers());
	}

	/// <summary>Notes what a history names where its list ends, for the steps and groups in use that leave later.</summary>
	internal void EndAt(UndoStepList list, string? description)
	{
		foreach (UndoNode node in _pinned)
			node.Pin?.EndAt(list, description);

		foreach (UndoOpenChange open in _open)
			open.EndAt(list, description);
	}

	/// <summary>Takes changes out of the open groups, because they stay in the document for good.</summary>
	/// <param name="isLost">Which changes the groups lose.</param>
	/// <param name="loss">Why.</param>
	/// <param name="since">The number after which all of these changes came.</param>
	/// <param name="except">A group that keeps its changes, or <see langword="null"/> for none.</param>
	/// <returns>What each group lost, as a step that leaves at once.</returns>
	internal UndoNode[] TakeOut(Func<UndoChange, bool> isLost, UndoLoss loss, long since = 0, UndoOpenChange? except = null) =>
		[.. _open.Where(open => open != except).Select(open => open.TakeOut(isLost, loss, since)).OfType<UndoNode>()];

	/// <summary>Takes the changes of a history that is cleared out of the open groups.</summary>
	/// <returns>What each group lost, as a step that leaves at once.</returns>
	internal UndoNode[] TakeOutCleared(UndoStepList list, UndoLoss loss) => [.. _open.Select(open => open.Clear(list, loss)).OfType<UndoNode>()];

	/// <summary>
	/// Marks the open captures at some places whose old state is older than a change that stays there for good.
	/// </summary>
	/// <param name="list">The history of the places.</param>
	/// <param name="places">What the change touched.</param>
	/// <param name="before">The number of the change.</param>
	/// <param name="explain">
	/// Says why the capture leaves no step. It is asked only for a capture that is covered, because a loss can name as many
	/// histories as the step has turns.
	/// </param>
	internal void Cover(UndoStepList list, UndoPlaces places, long before, Func<UndoLoss> explain)
	{
		foreach (UndoOpenChange open in _open)
		{
			if (open.Began < before && open.Holds(list, places))
				open.Cover(explain().ForOthers());
		}
	}

	/// <summary>
	/// Marks the captures that read their old state at this moment on another thread, because nothing tells whether the state
	/// holds a change that was recorded meanwhile.
	/// </summary>
	internal void CoverReaders(UndoChange change)
	{
		foreach (UndoOpenChange open in _open)
		{
			if (!open.IsEnding && IsReadBeside(open) && change.Lists.Any(list => open.Holds(list, change.Places)))
				open.Cover(new UndoLoss(UndoDropKind.Barrier, "another change of the same place came while it began"));
		}
	}

	/// <summary>
	/// Whether a capture reads the document at this moment on another thread, so nothing tells what of this call the state
	/// holds. A call on the same thread is a part of the reading.
	/// </summary>
	private static bool IsReadBeside(UndoOpenChange capture) => capture.Reader is { } reader && reader != Environment.CurrentManagedThreadId;
}
