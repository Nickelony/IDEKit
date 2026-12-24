namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A change in progress: a group or a capture that is open, or a record whose merge is not decided yet. It holds places
/// until it ends.
/// </summary>
/// <param name="description">The text of the step that the change will make.</param>
/// <param name="author">Who makes the change, or <see langword="null"/> for the author that has no name.</param>
internal sealed class UndoOpenChange(string description, string? author)
{
	private readonly UndoLossList _lost = new();

	internal string Description { get; } = description;

	internal string? Author { get; } = author;

	/// <summary>
	/// The number of the moment at which a capture had read the old state, or of its begin while it still reads;
	/// <see langword="null"/> for a group, whose changes have numbers of their own.
	/// </summary>
	internal long? Began { get; set; }

	/// <summary>
	/// Whether the change is a capture, which holds an old state of its places and says only at its end what it changed.
	/// </summary>
	internal bool IsCapture => Began is not null;

	/// <summary>Whether code of the host extends an entry at this moment, which can write the document before or after.</summary>
	internal bool IsAmendment { get; init; }

	/// <summary>
	/// The thread on which a capture reads the document at this moment, where a record made meanwhile is a part of the
	/// reading, or <see langword="null"/> while it reads nothing.
	/// </summary>
	internal int? Reader { get; set; }

	/// <summary>Whether a capture ends, so what it reads is the state after its change and no longer the old one.</summary>
	internal bool IsEnding { get; set; }

	/// <summary>The places that the change was opened with, each in the history it counts for.</summary>
	internal List<(UndoStepList List, UndoPlaces Places)> Taken { get; } = [];

	/// <summary>What a group collected; a capture collects nothing.</summary>
	internal List<UndoChange> Changes { get; } = [];

	/// <summary>
	/// Why a part of the group cannot be taken back any more, or <see langword="null"/> while the group holds everything that
	/// was done in it.
	/// </summary>
	/// <remarks>
	/// A revert of the group cannot take that part back, and it only answers that the action is gone while this is
	/// <see langword="null"/>. So whatever ends a change of a group tells it.
	/// </remarks>
	internal UndoLoss? Loss => _lost.First;

	/// <summary>
	/// Why the old state of a capture does not lead back to anything, so the capture leaves no step to undo, or
	/// <see langword="null"/> while it does.
	/// </summary>
	internal UndoLoss? CoveredBy { get; private set; }

	/// <summary>
	/// What was decided for the changes while a revert or a merge uses their entries, or <see langword="null"/> while
	/// neither does.
	/// </summary>
	internal UndoPin? Pin { get; set; }

	internal bool Holds(UndoStepList list, UndoPlaces places) =>
		Taken.Any(taken => taken.List == list && taken.Places.Overlaps(places))
		|| Changes.Any(change => change.IsOn(list) && change.Places.Overlaps(places));

	/// <summary>Shows what the change holds in a history as a step that is still in progress.</summary>
	internal UndoStep StepIn(UndoStepList list)
	{
		IEnumerable<UndoPlaces> held = Taken
			.Where(taken => taken.List == list)
			.Select(taken => taken.Places)
			.Concat(Changes.Where(change => change.IsOn(list)).Select(change => change.Places));

		return new UndoStep(list, node: null, Description, [Author], UndoPlaces.Union([.. held]));
	}

	/// <summary>Notes that a change of the group has no undo, although the group does not hold it.</summary>
	/// <param name="loss">Why.</param>
	/// <param name="lists">The histories in which it was made.</param>
	internal void Lose(UndoLoss loss, IEnumerable<UndoStepList> lists) => _lost.Add(loss, lists);

	/// <summary>Notes a barrier that the flow of the group recorded itself, and takes out what it ends.</summary>
	/// <param name="barrier">The barrier.</param>
	/// <param name="loss">Why the changes at the places of the barrier leave.</param>
	/// <param name="isHit">Which changes these are.</param>
	/// <returns>The changes as a step that leaves at once, or <see langword="null"/> when the barrier ends none.</returns>
	internal UndoNode? Bar(UndoBarrierDescriptor barrier, UndoLoss loss, Func<UndoChange, bool> isHit)
	{
		_lost.AddBarrier(loss, barrier);
		return Pin is null ? ExtractWithUnder(isHit) : null;
	}

	/// <summary>Takes out what the group changed in a history that is cleared.</summary>
	/// <returns>The changes as a step that leaves at once, or <see langword="null"/> when the group keeps all.</returns>
	internal UndoNode? Clear(UndoStepList list, UndoLoss loss)
	{
		if (IsKept(change => change.IsOn(list), loss))
			return null;

		UndoNode? taken = ExtractWithUnder(change => change.IsOn(list));

		_lost.Clear(list, loss, taken, rest: Changes);
		return taken;
	}

	/// <summary>Notes what a history names where its list ends, for what leaves later.</summary>
	internal void EndAt(UndoStepList list, string? description)
	{
		Pin?.EndAt(list, description);
		_lost.EndAt(list, description);
	}

	/// <summary>Notes that the old state of a capture does not lead back any more, of which the first cause stays.</summary>
	internal void Cover(UndoLoss loss) => CoveredBy = CoveredBy?.Then(loss) ?? loss;

	/// <summary>
	/// Takes changes out of a group, because they stay in the document for good. While a revert or a merge uses the entries,
	/// the group keeps them and notes the loss.
	/// </summary>
	/// <returns>
	/// The changes as a step that leaves at once, or <see langword="null"/> when the group keeps all.
	/// </returns>
	internal UndoNode? TakeOut(Func<UndoChange, bool> isLost, UndoLoss loss)
	{
		if (IsKept(isLost, loss))
			return null;

		UndoNode? lost = Extract(isLost);

		if (lost is not null)
			_lost.Add(loss, lost.Lists);

		return lost;
	}

	/// <summary>
	/// Takes out the changes that cannot be undone with the whole action, because a part of the action is lost.
	/// </summary>
	/// <returns>
	/// The changes as a step with the reason why it leaves, or <see langword="null"/> when the group is whole.
	/// </returns>
	internal (UndoNode Step, UndoLoss Loss)? TakeOutBroken() =>
		_lost.FindBreak(out Func<UndoChange, bool> isLeaving) is { } loss && ExtractWithUnder(isLeaving) is { } step ? (step, loss) : null;

	/// <summary>Makes the step of the changes that a group holds.</summary>
	internal UndoNode ToNode() => ToNode(Changes);

	/// <summary>
	/// Lets go of the entries once the change ended, because a flow that started inside a group keeps the group.
	/// </summary>
	internal void Release()
	{
		Taken.Clear();
		Changes.Clear();
		_lost.Release();
	}

	/// <summary>Whether a revert or a merge uses the entries, which notes the loss for the end of that use.</summary>
	private bool IsKept(Func<UndoChange, bool> isLost, UndoLoss loss)
	{
		if (Pin is { } pin && Changes.Exists(change => isLost(change)))
			pin.Lose(loss);

		return Pin is not null;
	}

	/// <summary>Takes out changes with those of the group that they lie over, which cannot be undone under them.</summary>
	private UndoNode? ExtractWithUnder(Func<UndoChange, bool> isTaken)
	{
		HashSet<UndoChange> taken = [.. Changes.Where(isTaken)];
		Queue<UndoChange> open = new(taken);

		// Most often a group loses everything or one change, so only those that stay so far are asked.
		List<UndoChange> rest = [.. Changes.Where(change => !taken.Contains(change))];

		while (rest.Count > 0 && open.TryDequeue(out UndoChange? over))
		{
			foreach (UndoChange under in rest.FindAll(over.LiesOver))
			{
				_ = taken.Add(under);
				open.Enqueue(under);
			}

			_ = rest.RemoveAll(taken.Contains);
		}

		return Extract(taken.Contains);
	}

	private UndoNode? Extract(Func<UndoChange, bool> isTaken)
	{
		HashSet<UndoChange> taken = [.. Changes.Where(isTaken)];

		if (taken.Count == 0)
			return null;

		_ = Changes.RemoveAll(taken.Contains);
		return ToNode(taken);
	}

	private UndoNode ToNode(IEnumerable<UndoChange> changes) => new(Description, [Author], changes, isGroup: true, [.. _lost.Barriers]);
}
