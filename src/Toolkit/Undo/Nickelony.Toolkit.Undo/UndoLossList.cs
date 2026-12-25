namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What an open group lost for good: it says what a revert cannot take back, and what of the group cannot be a step.
/// </summary>
/// <remarks>
/// A step leaves as a whole, so once a part of the action is lost, the rest leaves when the group commits. Two parts are
/// different. A barrier that the flow of the group recorded says itself that its part has no undo, so the rest stays a step
/// that names the barrier. A history that is cleared shows another document from then on, so what the group did before
/// leaves, and what it does later stays.
/// </remarks>
internal sealed class UndoLossList
{
	private readonly List<PartLoss> _parts = [];
	private readonly HashSet<UndoChange> _leaving = [];

	private UndoLoss? _leavingLoss;
	private UndoLoss? _clearing;
	private UndoLoss? _released;

	/// <summary>
	/// Why a revert cannot take back everything, or <see langword="null"/> while nothing is lost. The first cause counts, but
	/// one whose change the document still holds comes before the others, because only that one leaves something to repair.
	/// </summary>
	internal UndoLoss? First => _released ?? (_parts.Find(part => part.Loss.IsInDocument) ?? _parts.FirstOrDefault())?.Loss ?? _clearing;

	/// <summary>The barriers that the flow of the group recorded, each text once.</summary>
	internal IEnumerable<UndoBarrierDescriptor> Barriers => _parts.Select(part => part.Barrier).OfType<UndoBarrierDescriptor>().Distinct();

	/// <summary>What the lost parts changed in each history, without the barriers of the group.</summary>
	internal IEnumerable<(UndoStepList List, UndoPlaces Places)> Touched =>
		_parts.Where(part => part.Barrier is null).SelectMany(part => part.Touched);

	/// <summary>Notes that a part of the group left it, or never came into it.</summary>
	/// <param name="loss">Why.</param>
	/// <param name="touched">What that part changed in each history.</param>
	internal void Add(UndoLoss loss, IEnumerable<(UndoStepList List, UndoPlaces Places)> touched) =>
		_parts.Add(new PartLoss([.. touched]) { Loss = loss });

	/// <summary>Notes a barrier that the flow of the group recorded.</summary>
	internal void AddBarrier(UndoLoss loss, UndoBarrierDescriptor barrier) =>
		_parts.Add(new PartLoss([(barrier.List, UndoPlaces.Everything)]) { Loss = loss, Barrier = barrier });

	/// <summary>Notes that a history was cleared, where nothing of the group is lost any more, because it is gone.</summary>
	/// <param name="list">The history.</param>
	/// <param name="loss">Why its steps leave.</param>
	/// <param name="taken">What the group lost by that, or <see langword="null"/> for nothing.</param>
	/// <param name="rest">What the group still holds.</param>
	internal void Clear(UndoStepList list, UndoLoss loss, UndoNode? taken, IEnumerable<UndoChange> rest)
	{
		PartLoss[] gone = [.. _parts.Where(part => part.Touched.RemoveAll(touched => touched.List == list) > 0 && part.Touched.Count == 0)];
		_ = _parts.RemoveAll(gone.Contains);

		if (taken is null && gone.Length == 0)
			return;

		// The document of another history still holds a change that was made in both.
		_clearing ??= loss with { IsCleared = taken?.IsSpanning != true };

		if ((taken is null ? Array.Find(gone, part => part.Barrier is null)?.Loss : loss) is not { } cause)
			return;

		_leaving.UnionWith(rest);
		_leavingLoss = cause.ForOthers();
	}

	/// <summary>Notes what a history names where its list ends, so an older loss does not bring its own text back.</summary>
	internal void EndAt(UndoStepList list, string? description)
	{
		foreach (PartLoss part in _parts)
			part.Loss = part.Loss.At([list], description);

		_leavingLoss = _leavingLoss?.At([list], description);
	}

	/// <summary>Finds why a change that the group holds leaves when the group commits.</summary>
	/// <param name="isLeaving">Tells the changes that leave.</param>
	/// <returns>The reason, or <see langword="null"/> when the group stays whole.</returns>
	internal UndoLoss? FindBreak(out Func<UndoChange, bool> isLeaving)
	{
		UndoLoss? all = _parts.Find(part => part.Barrier is null)?.Loss;

		isLeaving = change => all is not null || _leaving.Contains(change);
		return all?.ForOthers() ?? _leavingLoss;
	}

	/// <summary>
	/// Lets go of the entries and the histories once the group ended, and keeps what the answer of a revert says.
	/// </summary>
	internal void Release()
	{
		_released = First?.WithoutHistories();

		_parts.Clear();
		_leaving.Clear();

		(_leavingLoss, _clearing) = (null, null);
	}

	/// <param name="touched">What the part changed in each history in which it has no undo.</param>
	private sealed class PartLoss(List<(UndoStepList List, UndoPlaces Places)> touched)
	{
		internal List<(UndoStepList List, UndoPlaces Places)> Touched => touched;

		internal required UndoLoss Loss { get; set; }

		/// <summary>The barrier of the group that the part is, or <see langword="null"/> when something else ended it.</summary>
		internal UndoBarrierDescriptor? Barrier { get; init; }
	}
}
