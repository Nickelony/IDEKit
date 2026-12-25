namespace Nickelony.Toolkit.Undo;

/// <summary>
/// What one run undoes or redoes, as the rules see it: the changes that run, the step that they belong to and how far the
/// run has come.
/// </summary>
/// <remarks>
/// An entry changes the document at some moment between its call and its end, which is its <em>turn</em>. Nothing tells the
/// moment, so whatever another flow does in a turn counts as the safe side of the two.
/// </remarks>
internal sealed class UndoPlayback(UndoRun run, UndoNode part, bool isRedo)
{
	private readonly List<(UndoStepList List, UndoPlaces Places, string What)> _touched = [];

	// How many of them a change ran over, which it does not find in its place any more.
	private readonly Dictionary<UndoChange, int> _overrun = [];

	/// <summary>What the run holds, which marks the flow of its entries.</summary>
	internal UndoRun Run { get; } = run;

	/// <summary>
	/// The changes that run: those of a whole step, those of it in one history, or those of a group that is taken back.
	/// </summary>
	internal UndoNode Part { get; } = part;

	internal bool IsRedo { get; } = isRedo;

	/// <summary>
	/// The step on the lists that the changes belong to, or <see langword="null"/> for a group, which is on none.
	/// </summary>
	internal UndoNode? Step { get; set; }

	/// <summary>The group that is taken back, or <see langword="null"/> for a step.</summary>
	internal UndoOpenChange? Group { get; init; }

	/// <summary>The parts that the run cut off its step, each a step of the other histories now.</summary>
	internal UndoNode[] Rest { get; set; } = [];

	/// <summary>Whose undo or redo it is, which the steps that the entries write over report.</summary>
	internal string? RequestedBy { get; init; }

	/// <summary>The changes whose entries are still to be called, once the check let the run go.</summary>
	internal Queue<UndoChange> Ahead { get; } = new();

	/// <summary>The change whose entry runs at this moment, or <see langword="null"/> between two of them.</summary>
	internal UndoChange? Turning { get; set; }

	/// <summary>
	/// The number until which nothing lay over the changes of the run, or <see langword="null"/> before the first entry is
	/// called.
	/// </summary>
	internal long? FreeUntil { get; set; }

	/// <summary>Whether something lies over a change of the run, which can be one that did not run yet.</summary>
	internal bool IsUnder { get; set; }

	/// <summary>
	/// Notes that something else changed places after the first entry was called, whether or not a list still tells of
	/// it.
	/// </summary>
	/// <param name="list">The history of the places.</param>
	/// <param name="places">The places.</param>
	/// <param name="what">What came over them, as the start of a sentence that ends with the change of the run.</param>
	internal void Touch(UndoStepList list, UndoPlaces places, string what) => _touched.Add((list, places, what));

	/// <summary>Notes that the entry of a change is called, which writes over what came until now.</summary>
	internal void BeginTurn(UndoChange change)
	{
		Turning = change;

		if (_touched.Count > 0)
			_overrun[change] = _touched.Count;
	}

	/// <summary>
	/// Says what came over a change since the first entry was called and the change did not run over, or
	/// <see langword="null"/> when the change finds its place as the run left it.
	/// </summary>
	internal string? FindTouch(UndoChange change)
	{
		int first = _touched.FindIndex(_overrun.GetValueOrDefault(change), touch => change.Touches(touch.Places, touch.List));
		return first < 0 ? null : $"{_touched[first].What} '{change.Description}' meanwhile.";
	}

	/// <summary>Whether an entry was called, so the document may have changed.</summary>
	internal bool HasTurned => FreeUntil is not null;

	/// <summary>The run in the words of a message, such as <c>undo of "Raise the floor"</c>.</summary>
	internal string Name => $"{(Group is not null ? "revert" : IsRedo ? "redo" : "undo")} of \"{Part.Description}\"";
}
