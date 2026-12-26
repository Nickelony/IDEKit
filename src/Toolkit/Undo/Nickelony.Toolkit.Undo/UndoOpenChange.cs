namespace Nickelony.Toolkit.Undo;

/// <summary>
/// A change in progress: a group or a capture that is open, or a record whose merge is not decided yet. It holds places
/// until it ends.
/// </summary>
/// <param name="description">The text of the step that the change will make.</param>
/// <param name="author">Who makes the change, or <see langword="null"/> for the author that has no name.</param>
internal sealed class UndoOpenChange(string description, string? author)
{
	private readonly List<(UndoStepList List, UndoPlaces Places)> _taken = [];
	private readonly List<UndoChange> _changes = [];
	private readonly UndoLossList _lost = new();

	// What the change holds in each history, or null until somebody asks again after it lost something.
	private Dictionary<UndoStepList, UndoPlaceSet>? _held;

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
	internal IReadOnlyList<(UndoStepList List, UndoPlaces Places)> Taken => _taken;

	/// <summary>What a group collected, sorted by the last change; a capture collects nothing.</summary>
	internal IReadOnlyList<UndoChange> Changes => _changes;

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

	/// <summary>Opens the change with places that it holds.</summary>
	internal void Take(UndoStepList list, UndoPlaces places)
	{
		_taken.Add((list, places));

		if (_held is { } held)
			Hold(held, list, places);
	}

	/// <summary>Lets go of the places that the change was opened with.</summary>
	internal void ReleaseTaken()
	{
		_taken.Clear();
		_held = null;
	}

	/// <summary>Takes in a change that came after all others of the group.</summary>
	internal void Collect(UndoChange change)
	{
		_changes.Add(change);

		if (_held is { } held)
			Hold(held, change);
	}

	internal bool Holds(UndoStepList list, UndoPlaces places)
	{
		list.Questions++;

		_held ??= CollectHeld();
		return _held.TryGetValue(list, out UndoPlaceSet? held) && held.Overlaps(places);
	}

	/// <summary>The changes of the group that came after a number, the newest first.</summary>
	internal IEnumerable<UndoChange> ChangesSince(long number)
	{
		for (int index = Changes.Count - 1; index >= 0 && Changes[index].Last > number; index--)
			yield return Changes[index];
	}

	/// <summary>Puts a change in its new place after its entry took in a later one, if the group still holds it.</summary>
	internal void Update(UndoChange change)
	{
		int index = _changes.LastIndexOf(change);

		if (index < 0)
			return;

		for (; index + 1 < Changes.Count && Changes[index + 1].Last < change.Last; index++)
			_changes[index] = _changes[index + 1];

		_changes[index] = change;
	}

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
	/// <param name="touched">What it changed in each history.</param>
	internal void Lose(UndoLoss loss, IEnumerable<(UndoStepList List, UndoPlaces Places)> touched) => _lost.Add(loss, touched);

	/// <summary>Notes a barrier that the flow of the group recorded itself, and takes out what it ends.</summary>
	/// <param name="barrier">The barrier.</param>
	/// <param name="loss">Why the changes at the places of the barrier leave.</param>
	/// <param name="isHit">Which changes these are.</param>
	/// <returns>The changes as a step that leaves at once, or <see langword="null"/> when the barrier ends none.</returns>
	internal UndoNode? Bar(UndoBarrierDescriptor barrier, UndoLoss loss, Func<UndoChange, bool> isHit)
	{
		_lost.AddBarrier(loss, barrier);
		return Pin is null ? ExtractWithUnder([.. Changes.Where(isHit)]) : null;
	}

	/// <summary>Takes out what the group changed in a history that is cleared.</summary>
	/// <returns>The changes as a step that leaves at once, or <see langword="null"/> when the group keeps all.</returns>
	internal UndoNode? Clear(UndoStepList list, UndoLoss loss)
	{
		HashSet<UndoChange> cleared = [.. Changes.Where(change => change.IsOn(list))];

		if (IsKept(cleared, loss))
			return null;

		UndoNode? taken = ExtractWithUnder(cleared);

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
	/// <param name="isLost">Which changes these are.</param>
	/// <param name="loss">Why they stay.</param>
	/// <param name="since">The number after which all of them came.</param>
	/// <returns>
	/// The changes as a step that leaves at once, or <see langword="null"/> when the group keeps all.
	/// </returns>
	internal UndoNode? TakeOut(Func<UndoChange, bool> isLost, UndoLoss loss, long since)
	{
		HashSet<UndoChange> taken = [.. ChangesSince(since).Where(isLost)];

		if (IsKept(taken, loss))
			return null;

		UndoNode? lost = Extract(taken);

		if (lost is not null)
			_lost.Add(loss, lost.Touched);

		return lost;
	}

	/// <summary>
	/// Takes out the changes that cannot be undone with the whole action, because a part of the action is lost.
	/// </summary>
	/// <returns>
	/// The changes as a step with the reason why it leaves, or <see langword="null"/> when the group is whole.
	/// </returns>
	internal (UndoNode Step, UndoLoss Loss)? TakeOutBroken() =>
		_lost.FindBreak(out Func<UndoChange, bool> isLeaving) is { } loss && ExtractWithUnder([.. Changes.Where(isLeaving)]) is { } step ? (step, loss) : null;

	/// <summary>
	/// Reports the step of a group in each history where it lost its changes before the commit, so nothing is left to enter
	/// the list.
	/// </summary>
	/// <param name="changes">The changes that the caller completes.</param>
	/// <param name="except">The lists that what was left of the group entered.</param>
	internal void ReportLost(UndoChangeSet changes, IReadOnlyCollection<UndoStepList> except)
	{
		if (_lost.FindBreak(out _) is not { } loss)
			return;

		UndoStep[] steps =
		[
			.. _lost.Touched
				.Where(touched => !except.Contains(touched.List))
				.GroupBy(touched => touched.List, touched => touched.Places)
				.Select(part => new UndoStep(part.Key, node: null, Description, [Author], UndoPlaces.Union([.. part])) { IsInProgress = false }),
		];

		Array.ForEach(steps, step => changes.Report(step, step.History.List, UndoStepChangeKind.Recorded));
		Array.ForEach(steps, step => changes.Report(step, step.History.List, UndoStepChangeKind.Dropped, loss.Kind));
	}

	/// <summary>Makes the step of the changes that a group holds.</summary>
	internal UndoNode ToNode() => ToNode(Changes);

	/// <summary>
	/// Lets go of the entries once the change ended, because a flow that started inside a group keeps the group.
	/// </summary>
	internal void Release()
	{
		ReleaseTaken();
		_changes.Clear();
		_lost.Release();
	}

	private Dictionary<UndoStepList, UndoPlaceSet> CollectHeld()
	{
		Dictionary<UndoStepList, UndoPlaceSet> held = [];

		foreach ((UndoStepList list, UndoPlaces places) in _taken)
			Hold(held, list, places);

		foreach (UndoChange change in _changes)
			Hold(held, change);

		return held;
	}

	private static void Hold(Dictionary<UndoStepList, UndoPlaceSet> held, UndoChange change)
	{
		foreach (UndoStepList list in change.Lists)
			Hold(held, list, change.Places);
	}

	private static void Hold(Dictionary<UndoStepList, UndoPlaceSet> held, UndoStepList list, UndoPlaces places)
	{
		if (!held.TryGetValue(list, out UndoPlaceSet? set))
			held.Add(list, set = new UndoPlaceSet());

		set.Add(places);
	}

	/// <summary>Whether a revert or a merge uses the entries, which notes the loss for the end of that use.</summary>
	private bool IsKept(HashSet<UndoChange> lost, UndoLoss loss)
	{
		if (lost.Count > 0)
			Pin?.Lose(loss);

		return Pin is not null;
	}

	/// <summary>Takes out changes with those of the group that they lie over, which cannot be undone under them.</summary>
	private UndoNode? ExtractWithUnder(HashSet<UndoChange> taken)
	{
		List<UndoChange> rest = [.. Changes.Where(change => !taken.Contains(change))];
		List<UndoChange> found = [.. taken];

		// What was found is asked as one step, which answers for thousands of changes at once.
		while (found.Count > 0 && rest.Count > 0)
		{
			found = rest.FindAll(ToNode(found).LiesOver);

			taken.UnionWith(found);
			_ = rest.RemoveAll(taken.Contains);
		}

		return Extract(taken);
	}

	private UndoNode? Extract(HashSet<UndoChange> taken)
	{
		if (taken.Count == 0)
			return null;

		_ = _changes.RemoveAll(taken.Contains);
		_held = null;

		return ToNode(taken);
	}

	private UndoNode ToNode(IEnumerable<UndoChange> changes) => new(Description, [Author], changes, isGroup: true, [.. _lost.Barriers]);
}
