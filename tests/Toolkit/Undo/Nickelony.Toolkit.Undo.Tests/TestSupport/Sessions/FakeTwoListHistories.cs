namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// The undo and the redo that one author knows from any editor: two plain lists for each history, where a new step empties
/// the redo list and only the newest step runs.
/// </summary>
/// <remarks>
/// It knows no places and no authors, so it says what a session of one author that names no places has to look like.
/// </remarks>
internal sealed class FakeTwoListHistories(int maxDepth) : FakeHistories
{
	private readonly PlainLists[] _histories = [new(), new()];
	private readonly List<PlainStep> _collected = [];

	private string? _openGroup;

	// Where the open group lost a part whose document is still shown, and what it did before a history was cleared under it.
	private readonly HashSet<PlainLists> _brokenIn = [];
	private readonly HashSet<PlainStep> _leaving = [];

	// The entries that find another document than they need for good, because one next to them left it changed.
	private readonly HashSet<PlainStep> _unfit = [];

	private int _entryCount;

	public override Task<string?> CompareAsync(SessionTestHost world, ScriptedCall call, UndoResult? result)
	{
		UndoOutcome? expected = Make(call);

		string? difference = expected != result?.Outcome
			? $"{call.Kind} answers {result?.Outcome} and not {expected}"
			: world.Histories
				.Select((history, index) => (Shown: Show(history), Expected: Show(index)))
				.Where(pair => pair.Shown != pair.Expected)
				.Select(pair => $"{call.Kind} leaves other lists: {pair.Shown} and not {pair.Expected}")
				.FirstOrDefault();

		return Task.FromResult(difference);
	}

	/// <summary>Makes a call, and returns the outcome that an undo or a redo has.</summary>
	private UndoOutcome? Make(ScriptedCall call)
	{
		PlainLists own = _histories[call.History];

		switch (call.Kind)
		{
			case ScriptedCallKind.Record or ScriptedCallKind.RecordSpanning:
				PlainStep step = new($"#{++_entryCount}", call.Kind == ScriptedCallKind.Record ? [own] : _histories) { Call = call, Number = _entryCount };

				if (_openGroup is null)
					_ = Record(step);
				else
					_collected.Add(step);

				Turn(step);
				return null;

			case ScriptedCallKind.Barrier:
				BreakGroup(own);
				End([own]);
				return null;

			case ScriptedCallKind.Undo or ScriptedCallKind.UndoOwn:
				return Run(own.Done, lists => (lists.Done, lists.Undone), redo: false);

			case ScriptedCallKind.Redo or ScriptedCallKind.RedoOwn:
				return Run(own.Undone, lists => (lists.Undone, lists.Done), redo: true);

			case ScriptedCallKind.Discard when own.Done is { Count: > 0 } steps:
				Drop(steps[^(1 + (call.StepIndex % steps.Count))]);
				return null;

			case ScriptedCallKind.Save:
				own.Save();
				return null;

			case ScriptedCallKind.Clear:
				ClearGroup(own);
				Forget([own]);

				if (call.StepIndex % 2 == 0)
					own.Save();

				return null;

			case ScriptedCallKind.BeginGroup:
				_openGroup = call.Slot;
				return null;

			case ScriptedCallKind.CloseGroup when _openGroup is { } name:
				PlainStep[] broken = [.. _collected.Where(one => _brokenIn.Count > 0 || _leaving.Contains(one))];
				PlainStep[] whole = [.. _collected.Except(broken)];

				_collected.Clear();
				_brokenIn.Clear();
				_leaving.Clear();
				_openGroup = null;

				// A step leaves as a whole, so what is left of a broken group leaves when it would become a step.
				if (broken.Length > 0)
					Drop(Record(MakeStep(name, broken), isLeaving: true));

				if (whole.Length > 0)
					_ = Record(MakeStep(name, whole));

				return null;

			default:
				return null;
		}
	}

	/// <summary>Prints the lists of a history, for the comparison with the real one.</summary>
	private string Show(int history) => Show(
		_histories[history].Done.AsEnumerable().Reverse().Select(step => step.Name),
		_histories[history].Undone.AsEnumerable().Reverse().Select(step => step.Name),
		_histories[history].IsDirty
	);

	/// <summary>Prints the lists of a real history in the form of <see cref="Show(int)"/>.</summary>
	private static string Show(UndoHistory history) =>
		Show(history.UndoSteps.Select(step => step.Description), history.RedoSteps.Select(step => step.Description), history.IsDirty);

	private static string Show(IEnumerable<string> undo, IEnumerable<string> redo, bool isDirty) =>
		$"undo [{string.Join(' ', undo)}], redo [{string.Join(' ', redo)}]{(isDirty ? ", dirty" : string.Empty)}";

	private static PlainStep MakeStep(string name, PlainStep[] parts) =>
		new(name, [.. parts.SelectMany(one => one.Histories).Distinct()]) { Parts = parts };

	/// <summary>
	/// Notes that a history shows another document from now on: what the open group lost there is gone, and what it did until
	/// now does not belong to what it does next.
	/// </summary>
	private void ClearGroup(PlainLists lists)
	{
		bool isMended = _brokenIn.Remove(lists) && _brokenIn.Count == 0;

		if (isMended || _collected.Exists(one => one.Histories.Contains(lists)))
			_leaving.UnionWith(_collected);
	}

	private PlainStep Record(PlainStep step, bool isLeaving = false)
	{
		foreach (PlainLists lists in step.Histories)
		{
			foreach (PlainStep undone in lists.Undone.ToArray())
				Drop(undone);
		}

		if (step.Histories is [PlainLists only] && only.Done is [.., PlainStep newest] && newest.TakesIn(step))
		{
			newest.Merged.Add(step);
			return newest;
		}

		foreach (PlainLists lists in step.Histories)
			lists.Done.Add(step);

		foreach (PlainLists lists in step.Histories.Where(lists => !isLeaving && lists.Done.Count > maxDepth))
			Drop(lists.Done[0]);

		return step;
	}

	private UndoOutcome Run(List<PlainStep> steps, Func<PlainLists, (List<PlainStep> From, List<PlainStep> To)> choose, bool redo)
	{
		if (steps is not [.., PlainStep step])
			return UndoOutcome.NothingToApply;

		bool isHeld = _collected.Exists(one => one.Histories.Intersect(step.Histories).Any());

		if (isHeld || step.Histories.Any(lists => choose(lists).From[^1] != step))
			return UndoOutcome.Refused;

		// The entries of a step run one after another, the newest first in an undo, up to the first that ends the run. One that is gone runs in none.
		PlainStep[] gone = [.. FindGone(step.Parts, redo)];
		PlainStep[] rest = [.. step.Parts.Except(gone)];
		PlainStep[] parts = redo ? rest : [.. rest.Reverse()];

		(ScriptedFault refusing, ScriptedFault failing) = redo
			? (ScriptedFault.RefusesRedo, ScriptedFault.FailsRedo)
			: (ScriptedFault.RefusesUndo, ScriptedFault.FailsUndo);

		// An entry that looks finds another document than it needs.
		if (rest.Any(part => !part.IsBlind && part.IsWriting && (_unfit.Contains(part) || gone.Any(other => IsAfter(part, other)))))
			return UndoOutcome.Refused;

		if (Array.FindIndex(parts, part => part.Call?.Fault is { } fault && (fault == refusing || fault == failing)) is >= 0 and int ending)
		{
			// An entry that refuses changed nothing, so those before it run back, unless one of them has no way back.
			if (parts[ending].Call?.Fault == refusing && !Array.Exists(parts[..ending], part => !redo && part.HasNoWayBack))
				return UndoOutcome.Refused;

			End(step.Histories);
			return UndoOutcome.Failed;
		}

		foreach (PlainLists lists in step.Histories)
			choose(lists).From.RemoveAt(choose(lists).From.Count - 1);

		foreach (PlainStep part in gone)
		{
			foreach (PlainLists lists in part.Histories)
				lists.LeaveAlone(part, choose(lists).From.Append(step), isDone: !redo);
		}

		// Nobody knows what the document holds around an entry that is gone, so the turn of what lies next to it loses the file.
		foreach (PlainLists lists in gone.SelectMany(part => part.Histories).Distinct())
		{
			IEnumerable<PlainStep> undone = lists.Undone.Append(step).SelectMany(other => other.Parts).Where(part => part.Histories.Contains(lists));
			IEnumerable<PlainStep> beside = redo ? undone.Where(part => gone.Any(other => other.Histories.Contains(lists) && other.Number < part.Number)) : gone;

			lists.DoubtUntil(beside.SelectMany(part => part.Merged.Prepend(part)).Select(part => part.Number).DefaultIfEmpty().Max());
		}

		LeaveBeside(gone, lists => choose(lists).From, isDone: !redo);

		if (rest.Length == 0)
			return UndoOutcome.Refused;

		if (gone.Length > 0)
			step = new PlainStep(step.Name, [.. rest.SelectMany(part => part.Histories).Distinct()]) { Parts = rest, IsIncomplete = step.IsIncomplete || !redo };

		foreach (PlainLists lists in step.Histories)
		{
			choose(lists).To.Add(step);
			lists.Seal();
		}

		Turn(step);

		if (!redo && step.Parts.Any(part => part.Call?.Fault == ScriptedFault.HasNoRedo))
			Drop(step);

		return (redo ? gone.Length > 0 : step.IsIncomplete) ? UndoOutcome.Incomplete : UndoOutcome.Applied;

		bool IsAfter(PlainStep part, PlainStep other) =>
			other.IsWriting && part.SharesHistoryWith(other) && other.Number < part.Number == redo;
	}

	/// <summary>
	/// Finds the entries that never run again, with those that would run after one of them in its history and do
	/// not look.
	/// </summary>
	private static List<PlainStep> FindGone(IReadOnlyList<PlainStep> parts, bool redo)
	{
		List<PlainStep> gone = [];

		foreach (PlainStep part in redo ? parts : parts.Reverse())
		{
			if (part.Call?.Fault == (redo ? ScriptedFault.IsGoneAtRedo : ScriptedFault.IsGoneAtUndo)
				|| (part.IsBlind && gone.Exists(part.SharesHistoryWith)))
			{
				gone.Add(part);
			}
		}

		return gone;
	}

	/// <summary>
	/// Lets the steps leave that would write next to entries that are gone without a look at the document, and what of the
	/// others is next to these finds another document from then on.
	/// </summary>
	private void LeaveBeside(IReadOnlyList<PlainStep> gone, Func<PlainLists, List<PlainStep>> choose, bool isDone)
	{
		Queue<IReadOnlyList<PlainStep>> leaving = new([gone]);

		while (leaving.TryDequeue(out IReadOnlyList<PlainStep>? left))
		{
			PlainStep[] steps = [.. _histories.SelectMany(choose).Distinct()];

			foreach (PlainStep step in steps.Where(step => step.Parts.Any(part => part.IsBlind && left.Any(other => IsBeside(part, other)))))
			{
				foreach (PlainLists lists in step.Histories)
				{
					PlainStep[] parts = [.. step.Parts.SelectMany(part => part.Merged.Prepend(part)).Where(part => part.Histories.Contains(lists))];

					_ = choose(lists).Remove(step);
					Array.ForEach(parts, lists.Leave);

					IEnumerable<PlainStep> others = choose(lists).SelectMany(other => other.Parts).Where(part => part.Histories.Contains(lists) && parts.Any(own => IsBeside(part, own)));

					if (isDone)
						choose(lists).Where(other => other.Parts.Any(part => step.Parts.Any(own => IsBeside(part, own)))).ToList().ForEach(other => other.IsSealed = true);

					lists.DoubtUntil((isDone ? step.Parts : others).Select(part => part.Last).DefaultIfEmpty().Max());
				}

				leaving.Enqueue(step.Parts);
			}

			_unfit.UnionWith(_histories.SelectMany(choose).SelectMany(step => step.Parts).Where(part => left.Any(other => other.IsWriting && IsBeside(part, other))));
		}

		bool IsBeside(PlainStep part, PlainStep left) => part.SharesHistoryWith(left) && (isDone ? left.Last > part.Number : part.Last > left.Number);
	}

	/// <summary>Notes where the open group has a part without a way back, once a barrier took it with all under it.</summary>
	private void BreakGroup(PlainLists lists)
	{
		HashSet<PlainLists> reached = [lists];

		foreach (PlainStep one in _collected.AsEnumerable().Reverse().Where(one => one.Histories.Any(reached.Contains)))
		{
			reached.UnionWith(one.Histories);
			_brokenIn.UnionWith(one.Histories);
		}
	}

	/// <summary>Ends histories at a change without a way back.</summary>
	private void End(IReadOnlyList<PlainLists> histories)
	{
		Forget(histories);

		foreach (PlainLists lists in histories)
			lists.LoseSaved();
	}

	private void Forget(IReadOnlyList<PlainLists> histories)
	{
		foreach (PlainLists lists in histories)
		{
			foreach (PlainStep step in (PlainStep[])[.. lists.Done, .. lists.Undone, .. _collected.Where(one => one.Histories.Contains(lists))])
				Drop(step);
		}
	}

	/// <summary>
	/// Drops a step with every step that no call reaches without it: the older done ones, and the ones that were undone before
	/// it.
	/// </summary>
	private void Drop(PlainStep step)
	{
		if (step.IsDropped)
			return;

		step.IsDropped = true;

		foreach (PlainLists lists in step.Histories)
		{
			foreach (PlainStep part in step.Parts.SelectMany(part => part.Merged.Prepend(part)).Where(part => part.Histories.Contains(lists)))
				lists.Leave(part);

			int collected = _collected.IndexOf(step);

			PlainStep[] others = collected < 0
				? [.. lists.Done.TakeWhile(other => lists.Done.Contains(step) && other != step), .. lists.Undone.TakeWhile(other => lists.Undone.Contains(step) && other != step)]
				: [.. lists.Done, .. lists.Undone, .. _collected.Take(collected).Where(other => other.Histories.Contains(lists))];

			_ = lists.Done.Remove(step);
			_ = lists.Undone.Remove(step);

			foreach (PlainStep other in others)
				Drop(other);
		}

		_ = _collected.Remove(step);
	}

	private static void Turn(PlainStep step)
	{
		foreach (PlainStep part in step.Parts.SelectMany(part => part.Merged.Prepend(part)))
		{
			foreach (PlainLists lists in part.Histories)
				lists.Turn(part);
		}
	}

	/// <summary>One step, or one entry of a group.</summary>
	private sealed class PlainStep
	{
		public PlainStep(string name, IReadOnlyList<PlainLists> histories)
		{
			Name = name;
			Histories = histories;
			Parts = [this];
		}

		public string Name { get; }

		public IReadOnlyList<PlainLists> Histories { get; }

		public ScriptedCall? Call { get; init; }

		/// <summary>The place of an entry in the order of all.</summary>
		public int Number { get; init; }

		public IReadOnlyList<PlainStep> Parts { get; init; }

		/// <summary>The entries that the entry of the step took in.</summary>
		public List<PlainStep> Merged { get; } = [];

		public bool IsSealed { get; set; }

		public bool IsDropped { get; set; }

		/// <summary>Whether nothing takes back a part of the action.</summary>
		public bool IsIncomplete { get; init; }

		/// <summary>Whether the entry runs without a look at the document.</summary>
		public bool IsBlind => Call?.Fault == ScriptedFault.ChecksNothing;

		public bool IsWriting => Call?.IsEmpty != true;

		/// <summary>Whether the entry cannot be done again once it was undone.</summary>
		public bool HasNoWayBack =>
			Call?.Fault is ScriptedFault.HasNoRedo or ScriptedFault.RefusesRedo or ScriptedFault.FailsRedo or ScriptedFault.IsGoneAtRedo;

		/// <summary>The place of the last entry that the entry of the step took in.</summary>
		public int Last => Merged.Count == 0 ? Number : Merged[^1].Number;

		public bool SharesHistoryWith(PlainStep other) => Histories.Intersect(other.Histories).Any();

		public bool TakesIn(PlainStep newer) => !IsSealed && Call?.IsEmpty == false && newer.Call?.IsEmpty == false && Histories.Count == 1 && Call?.MergeKey is { } key && key == newer.Call?.MergeKey;
	}

	/// <summary>The two lists of one history, with the newest done step and the step that was undone last at their ends.</summary>
	private sealed class PlainLists
	{
		// The changes that the document and the file do not agree on.
		private readonly HashSet<PlainStep> _unsaved = [];
		private bool _isSavedStateLost;

		private int _unsureUntil;

		public List<PlainStep> Done { get; } = [];

		public List<PlainStep> Undone { get; } = [];

		public bool IsDirty => _isSavedStateLost || _unsaved.Count > 0;

		public void Turn(PlainStep change)
		{
			if (!_unsaved.Remove(change))
				_ = _unsaved.Add(change);

			_isSavedStateLost |= change.Number <= _unsureUntil;
		}

		/// <summary>Notes that the turn of any entry up to a number leaves a state that nobody knows.</summary>
		public void DoubtUntil(int number) => _unsureUntil = Math.Max(_unsureUntil, number);

		/// <summary>Lets a part of the newest step of a list leave, while everything around it stays.</summary>
		public void LeaveAlone(PlainStep gone, IEnumerable<PlainStep> list, bool isDone)
		{
			Leave(gone);

			foreach (PlainStep step in list)
				step.IsSealed |= isDone;
		}

		public void Save()
		{
			_unsaved.Clear();
			_isSavedStateLost = false;

			Seal();
		}

		/// <summary>Ends what the author did in one go, so the next entry starts a step of its own.</summary>
		public void Seal()
		{
			if (Done is [.., PlainStep newest])
				newest.IsSealed = true;
		}

		public void LoseSaved() => _isSavedStateLost = true;

		public void Leave(PlainStep change) => _isSavedStateLost |= _unsaved.Remove(change);
	}
}
