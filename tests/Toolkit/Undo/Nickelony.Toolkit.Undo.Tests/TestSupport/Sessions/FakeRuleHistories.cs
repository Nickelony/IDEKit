namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// The rules of the documents in their plainest form: every change with the time at which it was made, and each answer
/// worked out from all of them.
/// </summary>
/// <remarks>
/// The document of a session shows whether the right changes are done. This says the rest: which steps the lists show and
/// in which order, what a refusal may name, who gets places, what leaves with a step, where a list says that it
/// ends, and whether anything is unsaved. It leaves out merges, amends, bytes, changes outside the history and calls that
/// come while another one runs.
/// </remarks>
internal sealed class FakeRuleHistories(int maxDepth) : FakeHistories
{
	private const string Barrier = "a change without a way back";

	// The faults with which an undone entry does not run back.
	private static readonly ScriptedFault[] s_faultsOfRedo =
		[ScriptedFault.HasNoRedo, ScriptedFault.RefusesRedo, ScriptedFault.FailsRedo, ScriptedFault.IsGoneAtRedo];

	private readonly RuleHistory[] _histories = [new(), new()];
	private readonly List<RuleStep> _steps = [];

	private readonly Dictionary<string, RuleGroup> _groups = [];
	private readonly Dictionary<string, RuleOpenChange> _captures = [];

	// The changes that find another document than they need for good, because something next to them left it changed.
	private readonly HashSet<RuleChange> _unfit = [];

	private long _time;
	private int _entryCount;

	// What the last call may name as the one to run or to wait for first.
	private HashSet<string> _inTheWay = [];
	private UndoCaptureOutcome? _captureOutcome;

	private IEnumerable<RuleChange> Collected => _groups.Values.SelectMany(group => group.Changes);

	/// <summary>Whether the rules here cover a call.</summary>
	public static bool Knows(ScriptedCall call) =>
		call is { During: null, MergeKey: null }
		&& call.Kind
			is not (
				ScriptedCallKind.Amend
				or ScriptedCallKind.ClearOwnEntries
				or ScriptedCallKind.ChangeOutside
				or ScriptedCallKind.FollowRefusals
			);

	public override async Task<string?> CompareAsync(SessionTestHost world, ScriptedCall call, UndoResult? result)
	{
		(_inTheWay, _captureOutcome) = ([], null);

		UndoOutcome? outcome = Make(call, world.CaptureEnd);
		string? named = (result?.BlockingStep ?? world.Holder) switch
		{
			null => null,
			{ IsInProgress: true, Description: string name } => InProgress(name),
			{ Description: string name } => name,
		};

		if (outcome != result?.Outcome)
			return $"{call.Kind} answers {result?.Outcome} and not {outcome}";

		if (named is null ? _inTheWay.Count > 0 : !_inTheWay.Contains(named))
			return $"{call.Kind} names {named ?? "nothing"} and not {(_inTheWay.Count == 0 ? "nothing" : string.Join(" or ", _inTheWay))}";

		if (world.CaptureEnd?.Outcome is { } answered && answered != _captureOutcome)
			return $"{call.Kind} answers {answered} and not {_captureOutcome}";

		IEnumerable<int> saving = Enumerable.Range(0, _histories.Length).Where(index => _histories[index].Save?.IsReading == true);
		string[] open = [.. _groups.Keys, .. _captures.Keys, .. saving.Select(index => $"save {index}")];

		if (!open.ToHashSet().SetEquals(world.InProgress))
			return $"{call.Kind} leaves {string.Join(' ', world.InProgress)} in progress and not {string.Join(' ', open)}";

		return world.Histories
			.Select((history, index) => (Shown: Show(history), Expected: Show(index)))
			.Where(pair => pair.Shown != pair.Expected)
			.Select(pair => $"{call.Kind} leaves other lists: {pair.Shown} and not {pair.Expected}")
			.FirstOrDefault();
	}

	private string Show(int index)
	{
		RuleHistory history = _histories[index];
		List<RuleStep> done = DoneOf(index);

		return Show(
			done.Select(step => (step.Name, step.Authors.AsEnumerable())),
			UndoneOf(index).Select(step => (step.Name, step.Authors.AsEnumerable())),
			history.Save is not null || history.Saved?.SetEquals(DoneChangesOf(index)) != true,
			done.Count == 0 ? history.Barrier : null
		);
	}

	private static string Show(UndoHistory history)
	{
		string shown = Show(
			history.UndoSteps.Select(step => (step.Description, step.Authors.AsEnumerable())),
			history.RedoSteps.Select(step => (step.Description, step.Authors.AsEnumerable())),
			history.IsDirty,
			history.BarrierDescription
		);

		// What an author sees is the part of the lists with the own steps.
		foreach (string? author in history.UndoSteps.Concat(history.RedoSteps).SelectMany(step => step.Authors).Distinct())
		{
			UndoAuthorHistory own = history.ForAuthor(author);

			if (!own.UndoSteps.SequenceEqual(OwnOf(history.UndoSteps)) || !own.RedoSteps.SequenceEqual(OwnOf(history.RedoSteps)))
				shown += $", other steps for {author ?? "nobody"}";

			IEnumerable<UndoStep> OwnOf(IReadOnlyList<UndoStep> steps) => steps.Where(step => step.Authors.Contains(author));
		}

		return shown;
	}

	private static string Show(
		IEnumerable<(string Name, IEnumerable<string?> Authors)> undo,
		IEnumerable<(string Name, IEnumerable<string?> Authors)> redo,
		bool isDirty,
		string? barrier
	)
	{
		string end = barrier is null ? string.Empty : $", ends at {barrier}";
		return $"undo [{Join(undo)}], redo [{Join(redo)}]{(isDirty ? ", dirty" : string.Empty)}{end}";

		static string Join(IEnumerable<(string Name, IEnumerable<string?> Authors)> steps) =>
			string.Join("; ", steps.Select(step => $"{step.Name} by {string.Join(" and ", step.Authors.Order(StringComparer.Ordinal))}"));
	}

	private static string InProgress(string name) => $"{name} in progress";

	// ---- The calls.

	private UndoOutcome? Make(ScriptedCall call, FakeCaptureEnd? captureEnd)
	{
		RuleHistory own = _histories[call.History];
		RuleGroup? group = FindGroup(call.Slot);

		switch (call.Kind)
		{
			case ScriptedCallKind.Record or ScriptedCallKind.RecordSpanning:
				int[] histories = call.Kind == ScriptedCallKind.Record ? [call.History] : [0, 1];
				Record(new RuleChange($"#{++_entryCount}", call.Author, histories, call.Places, ++_time) { Fault = call.Fault }, group);

				return null;

			case ScriptedCallKind.Barrier:
				RuleGroup? barring = call.IsAlternative ? FindCollector(group) : null;

				barring?.Lost.Add(new RuleLoss([call.History]) { IsOwnBarrier = true });
				EndAt([new RuleChange(Barrier, call.Author, [call.History], call.Places, ++_time)], Barrier, barring: barring);

				return null;

			case ScriptedCallKind.Undo:
				return Run(call, DoneOf(call.History).FirstOrDefault());

			case ScriptedCallKind.Redo:
				return Run(call, UndoneOf(call.History).FirstOrDefault());

			case ScriptedCallKind.UndoOwn:
				return Run(call, DoneOf(call.History).Find(step => step.Authors.Contains(call.Author)));

			case ScriptedCallKind.RedoOwn:
				return Run(call, UndoneOf(call.History).Find(step => step.Authors.Contains(call.Author)));

			case ScriptedCallKind.UndoStep or ScriptedCallKind.UndoHereOnly when DoneOf(call.History) is { Count: > 0 } steps:
				return Run(call, steps[call.StepIndex % steps.Count]);

			case ScriptedCallKind.RedoStep when UndoneOf(call.History) is { Count: > 0 } steps:
				return Run(call, steps[call.StepIndex % steps.Count]);

			case ScriptedCallKind.Discard when DoneOf(call.History) is { Count: > 0 } steps:
				RuleStep discarded = steps[call.StepIndex % steps.Count];
				Leave([discarded], [], Name("a discarded step", discarded.Histories));

				return null;

			case ScriptedCallKind.Clear:
				Clear(call.History);

				if (!call.IsAlternative && call.StepIndex % 2 == 0)
					Save(call.History);

				return null;

			case ScriptedCallKind.Save:
				Save(call.History);
				return null;

			case ScriptedCallKind.BeginSave when own.Save is null:
				_inTheWay = FindHolders(call, UndoPlaces.Everything, free: call.IsAlternative && group is not null ? group.Flow : []);
				own.Save = _inTheWay.Count == 0 ? new RuleSave() : null;

				return null;

			case ScriptedCallKind.ReadSave:
				EndReading(call.History);
				return null;

			case ScriptedCallKind.EndSave when own.Save is not null:
				EndReading(call.History);
				own.Saved = call.IsAlternative ? null : own.Save.Read;
				own.Save = null;

				return null;

			case ScriptedCallKind.BeginGroup when CreateGroup(call) is { } created:
				if (call.IsAlternative)
					_inTheWay = FindHolders(call, call.Places, created.FreeGroups);

				if (_inTheWay.Count == 0)
					_groups.Add(created.Name, created);

				return null;

			case ScriptedCallKind.CloseGroup when group is not null:
				Close(group);
				return null;

			case ScriptedCallKind.RevertGroup when group is not null:
				return Revert(group, FindOwn(call.IsAlternative ? group.Outer : null));

			case ScriptedCallKind.BeginCapture when call.Slot is { } slot && !_captures.ContainsKey(slot):
				RuleGroup? target = FindGroup(call.Group);

				if (call.IsAlternative)
					_inTheWay = FindHolders(call, call.Places, target?.WithJoined.Where(IsOpen) ?? []);

				RuleChange begun = new(slot, call.Author, [call.History], call.Places, ++_time) { IsCapture = true };

				if (_inTheWay.Count == 0)
					_captures.Add(slot, new RuleOpenChange(begun, target));

				return null;

			case ScriptedCallKind.CommitCapture or ScriptedCallKind.DropCapture when captureEnd is not null && call.Slot is { } slot:
				if (_captures.Remove(slot, out RuleOpenChange? capture))
					_captureOutcome = End(capture, captureEnd);

				return null;

			default:
				return null;
		}
	}

	private RuleGroup? FindGroup(string? slot) => slot is null ? null : _groups.GetValueOrDefault(slot);

	private bool IsOpen(RuleGroup group) => _groups.ContainsValue(group);

	/// <summary>
	/// Finds the group that takes in what a group is given: the outermost open one of those that it joined, or itself.
	/// </summary>
	private RuleGroup? FindCollector(RuleGroup? group) => group?.WithJoined.LastOrDefault(IsOpen);

	// ---- The lists.

	/// <summary>
	/// Orders the done steps from the newest, which is one that no other step lies over; of several, the one that changed
	/// last.
	/// </summary>
	private List<RuleStep> DoneOf(int history)
	{
		List<RuleStep> left = [.. _steps.Where(step => step.IsDone && step.Histories.Contains(history)).OrderByDescending(step => step.Last)];
		List<RuleStep> ordered = [];

		while (left.Count > 0)
		{
			RuleStep newest = left.First(step => !left.Exists(other => other.LiesOver(step)));

			ordered.Add(newest);
			_ = left.Remove(newest);
		}

		return ordered;
	}

	private List<RuleStep> UndoneOf(int history) =>
		[.. _steps.Where(step => !step.IsDone && step.Histories.Contains(history)).OrderByDescending(step => step.UndoneAt)];

	private IEnumerable<RuleChange> DoneChangesOf(int history) =>
		_steps.Where(step => step.IsDone).SelectMany(step => step.Changes).Concat(Collected).Where(change => change.Histories.Contains(history));

	private void Record(RuleChange change, RuleGroup? group)
	{
		foreach (RuleOpenChange capture in _captures.Values.Where(capture => capture.Change.Overlaps(change)))
			capture.IsTouched = true;

		foreach (int history in change.Histories)
			_histories[history].Save?.Miss();

		if (FindCollector(group) is { } collector)
			collector.Changes.Add(change);
		else
			Add(new RuleStep(change.Name, [change.Author], [change]));
	}

	/// <summary>Adds a done step, which ends undone ones, closes circles and is counted against the limit.</summary>
	private void Add(RuleStep step, IReadOnlyDictionary<int, string?>? leavingAt = null)
	{
		EndRedo(step.Histories, step.Changes, step.Authors);
		_steps.Add(step);

		HashSet<RuleStep> circle = Reach(step, (from, to) => from.LiesOver(to));
		circle.IntersectWith(Reach(step, (from, to) => to.LiesOver(from)));

		if (circle.Count > 1)
		{
			string name = string.Join(", ", circle.OrderBy(member => member.First).Select(member => member.Name).Distinct());
			step = new RuleStep(name, circle.SelectMany(member => member.Authors), circle.SelectMany(member => member.Changes))
			{
				Barriers = [.. circle.SelectMany(member => member.Barriers)],
			};

			_ = _steps.RemoveAll(circle.Contains);
			_steps.Add(step);
		}

		if (leavingAt is null)
			KeepDepth(step.Histories, step.Authors);
		else
			Leave([step], [], leavingAt.Where(end => step.Histories.Contains(end.Key)).ToDictionary());
	}

	private HashSet<RuleStep> Reach(RuleStep start, Func<RuleStep, RuleStep, bool> leadsTo)
	{
		HashSet<RuleStep> reached = [start];

		while (_steps.Find(step => step.IsDone && !reached.Contains(step) && reached.Any(from => leadsTo(from, step))) is { } next)
			_ = reached.Add(next);

		return reached;
	}

	/// <summary>Ends the undone steps of some authors, and those of others that some changes overlap.</summary>
	private void EndRedo(IEnumerable<int> histories, IReadOnlyList<RuleChange> changes, IReadOnlySet<string?> authors)
	{
		IEnumerable<RuleStep> undone = _steps.Where(step => !step.IsDone && step.Histories.Intersect(histories).Any());
		Leave([.. undone.Where(step => step.Authors.Overlaps(authors) || step.Changes.Any(change => changes.Any(change.Overlaps)))], []);
	}

	private void KeepDepth(IEnumerable<int> histories, IReadOnlySet<string?> authors)
	{
		foreach (int history in histories)
		{
			while (authors.Select(author => FindBeyondDepth(history, author)).OfType<RuleStep>().MinBy(DoneOf(history).IndexOf) is { } oldest)
				Leave([oldest], []);
		}
	}

	/// <summary>
	/// Finds the oldest step of an author who has too many, unless one of the newest steps would leave with it.
	/// </summary>
	private RuleStep? FindBeyondDepth(int history, string? author)
	{
		List<RuleStep> all = DoneOf(history);
		RuleStep[] own = [.. all.Where(step => step.Authors.Contains(author))];

		if (own.Length <= maxDepth)
			return null;

		RuleStep oldest = own[^1];

		// The step that an undo takes next stays, and so does the one that changed last.
		RuleStep[] newest = [all[0], own[0], all.MaxBy(step => step.Last)!, own.MaxBy(step => step.Last)!];
		return FindLeaving([oldest], [], areGroupsWhole: true).Steps.Overlaps(newest) ? null : oldest;
	}

	// ---- What leaves.

	/// <summary>Finds what cannot stay without some steps and some changes of open groups.</summary>
	/// <param name="steps">The steps.</param>
	/// <param name="collected">The changes of open groups.</param>
	/// <param name="areGroupsWhole">
	/// Whether the rest of a group that loses a change counts as well, which leaves once the group commits.
	/// </param>
	private (HashSet<RuleStep> Steps, HashSet<RuleChange> Collected) FindLeaving(
		IEnumerable<RuleStep> steps,
		IEnumerable<RuleChange> collected,
		bool areGroupsWhole = false
	)
	{
		HashSet<RuleStep> leaving = [.. steps];
		HashSet<RuleChange> taken = [.. collected];
		int count;

		do
		{
			count = leaving.Count + taken.Count;

			// What stays for good keeps the changes below it from being taken back, and nothing is redone over what is gone.
			RuleChange[] kept = [.. leaving.Where(step => step.IsDone).SelectMany(step => step.Changes), .. taken];
			RuleChange[] gone = [.. leaving.Where(step => !step.IsDone).SelectMany(step => step.Changes)];

			taken.UnionWith(Collected.Where(IsBelow));

			if (areGroupsWhole)
				taken.UnionWith(_groups.Values.Where(group => group.Changes.Exists(taken.Contains)).SelectMany(group => group.Changes));

			leaving.UnionWith(_steps.Where(step => step.Changes.Any(change => IsBelow(change) || (!step.IsDone && gone.Any(change.LiesOver)))));

			bool IsBelow(RuleChange change) => kept.Any(above => above.LiesOver(change));
		}
		while (leaving.Count + taken.Count > count);

		return (leaving, taken);
	}

	/// <summary>Drops some steps and changes of open groups with whatever cannot stay without them.</summary>
	/// <param name="steps">The steps.</param>
	/// <param name="collected">The changes of open groups.</param>
	/// <param name="named">
	/// What the histories in which the loss happened say of their end. Others forget what they said once their oldest step is
	/// gone.
	/// </param>
	/// <param name="barring">The group whose own barrier the loss is.</param>
	/// <param name="cleared">The history that is cleared.</param>
	private void Leave(
		IEnumerable<RuleStep> steps,
		IEnumerable<RuleChange> collected,
		IReadOnlyDictionary<int, string?>? named = null,
		RuleGroup? barring = null,
		int? cleared = null
	)
	{
		named ??= new Dictionary<int, string?>();
		RuleChange[] hit = [.. collected];

		(HashSet<RuleStep> leaving, HashSet<RuleChange> taken) = FindLeaving(steps, hit);

		for (int index = 0; index < _histories.Length; index++)
		{
			RuleStep? oldest = _steps.Where(step => step.IsDone && step.Histories.Contains(index)).MinBy(step => step.Last);

			if (named.TryGetValue(index, out string? text))
				_histories[index].Barrier = text;
			else if (oldest is not null && leaving.Contains(oldest))
				_histories[index].Barrier = null;
		}

		IEnumerable<(RuleChange Change, bool IsDone)> changes = leaving.SelectMany(step => step.Changes.Select(change => (change, step.IsDone)));

		foreach ((RuleChange change, bool isDone) in changes.Concat(taken.Select(change => (change, true))))
		{
			foreach (int history in change.Histories)
				_histories[history].Forget(change, isDone);

			// A change that stays for good belongs to no capture that began before it, which then has no way back either.
			foreach (RuleOpenChange capture in _captures.Values.Where(capture => isDone && change.LiesOver(capture.Change)))
				capture.Cover(named.GetValueOrDefault(capture.History, capture.CoveringText));
		}

		_ = _steps.RemoveAll(leaving.Contains);

		foreach (RuleGroup group in _groups.Values)
			Lose(group, taken, [.. group.WithUnder(hit)], named, isOwn: group == barring, cleared);
	}

	/// <summary>
	/// Takes changes out of a group and notes what that means for the rest: nothing after a barrier of the group itself, the
	/// end of all that it did until now after a clear, and otherwise the end of the whole group.
	/// </summary>
	private static void Lose(
		RuleGroup group,
		HashSet<RuleChange> taken,
		HashSet<RuleChange> hit,
		IReadOnlyDictionary<int, string?> named,
		bool isOwn,
		int? cleared
	)
	{
		RuleChange[] lost = [.. group.Changes.Where(taken.Contains)];
		RuleChange[] along = [.. lost.Where(change => !(isOwn || cleared is not null) || !hit.Contains(change))];

		_ = group.Changes.RemoveAll(taken.Contains);

		if (cleared is { } history)
		{
			RuleLoss[] gone = [.. group.Lost.Where(loss => loss.Histories.Remove(history) && loss.Histories.Count == 0)];
			_ = group.Lost.RemoveAll(gone.Contains);

			group.IsCleared |= gone.Length > 0 || along.Length < lost.Length;

			if ((along.Length < lost.Length ? new RuleLoss([]) : gone.FirstOrDefault(loss => !loss.IsOwnBarrier)) is { } leaving)
			{
				group.Leaving.UnionWith(group.Changes);
				group.LeavingLoss = leaving;
			}
		}

		if (along.Length > 0)
			group.Lost.Add(new RuleLoss([.. along.SelectMany(change => change.Histories)]));

		foreach (RuleLoss loss in group.Lost.Append(group.LeavingLoss).OfType<RuleLoss>())
		{
			foreach ((int index, string? text) in named)
				loss.Named[index] = text;
		}
	}

	private static Dictionary<int, string?> Name(string? text, IEnumerable<int> histories) => histories.ToDictionary(history => history, _ => text);

	/// <summary>
	/// Ends everything at the places of some changes, as a barrier, a failed run and a cleared history do.
	/// </summary>
	private void EndAt(
		IReadOnlyList<RuleChange> changes,
		string? text,
		bool isSavedStateLost = true,
		RuleGroup? barring = null,
		int? cleared = null
	)
	{
		int[] histories = [.. changes.SelectMany(change => change.Histories).Distinct()];

		foreach (RuleOpenChange capture in _captures.Values.Where(capture => IsHit(capture.Change)))
			capture.Cover(text);

		Leave([.. _steps.Where(step => step.Changes.Any(IsHit))], [.. Collected.Where(IsHit)], Name(text, histories), barring, cleared);

		foreach (RuleHistory history in histories.Where(_ => isSavedStateLost).Select(index => _histories[index]))
			history.LoseSaved();

		bool IsHit(RuleChange change) => changes.Any(change.Overlaps);
	}

	private void Clear(int history)
	{
		// While something is in progress, nobody can say what the document and the file hold.
		bool isInProgress = _histories[history].Save is not null || _captures.Values.Any(capture => capture.History == history);
		EndAt([new RuleChange("everything", null, [history], UndoPlaces.Everything, ++_time)], text: null, isInProgress, cleared: history);
	}

	// ---- Undo and redo.

	private UndoOutcome Run(ScriptedCall call, RuleStep? step)
	{
		if (step is null)
			return UndoOutcome.NothingToApply;

		bool isOwnOnly = call.Kind is ScriptedCallKind.UndoOwn or ScriptedCallKind.RedoOwn;
		bool isHereOnly = call.Kind == ScriptedCallKind.UndoHereOnly;
		RuleChange[] changes = [.. step.Changes.Where(change => !isHereOnly || change.Histories.Contains(call.History))];

		// No wait and no other step helps one author with a step of several, or one history with a change across several.
		if ((isOwnOnly && step.Authors.Count > 1) || (isHereOnly && changes.Any(change => change.Histories.Count > 1)))
			return UndoOutcome.Refused;

		_inTheWay = FindWay(changes, step, FindOwn(call.IsAlternative ? FindGroup(call.Slot) : null));

		if (_inTheWay.Count > 0)
			return UndoOutcome.Refused;

		bool isRedo = !step.IsDone;
		RuleChange[] gone = FindGone(changes, isRedo);

		if (IsAnyUnfit(changes, gone, isRedo))
			return UndoOutcome.Refused;

		gone = WithInterwoven(gone, changes, isRedo);
		UndoOutcome outcome = Play(changes.Except(gone), isRedo);

		if (outcome == UndoOutcome.Refused && gone.Length < changes.Length)
			return outcome;

		int[] histories = [.. step.Histories];

		// A step that is undone in one history only is two steps from then on.
		if (changes.Length < step.Changes.Count)
		{
			_ = _steps.Remove(step);
			_steps.Add(step.PartOf(step.Changes.Except(changes)));
			_steps.Add(step = step.PartOf(changes));
		}

		if (outcome == UndoOutcome.Failed)
		{
			EndAt(step.Changes, $"the failed {(step.IsDone ? "undo" : "redo")} of \"{step.Name}\"");
			return outcome;
		}

		if (gone.Length > 0)
		{
			// A list no longer ends at its last barrier once its oldest step left.
			foreach (int history in gone.SelectMany(change => change.Histories).Except(step.Changes.Except(gone).SelectMany(change => change.Histories)))
			{
				if (_steps.Where(other => other.IsDone && other.Histories.Contains(history)).MinBy(other => other.Last) == step)
					_histories[history].Barrier = null;
			}

			_ = _steps.Remove(step);

			if (outcome != UndoOutcome.Refused)
				_steps.Add(step = step.Without(gone));

			LeaveAlone(gone, !isRedo, rest: step);
		}

		if (outcome == UndoOutcome.Refused)
		{
			KeepDepth(histories, step.Authors);
			return outcome;
		}

		step.UndoneAt = step.IsDone ? ++_time : null;
		Turn(step.Changes);

		if (!step.IsDone && !step.HasRedo)
			Leave([step], []);

		KeepDepth(histories, step.Authors);
		return (isRedo ? gone.Length : step.Barriers.Count) > 0 ? UndoOutcome.Incomplete : outcome;
	}

	/// <summary>
	/// Finds the changes that nothing takes back or makes again, with those that would run after one of them at its
	/// place and do not look.
	/// </summary>
	private static RuleChange[] FindGone(IEnumerable<RuleChange> changes, bool isRedo)
	{
		List<RuleChange> gone = [];

		foreach (RuleChange change in InOrder(changes, isRedo))
		{
			if (change.Fault == (isRedo ? ScriptedFault.IsGoneAtRedo : ScriptedFault.IsGoneAtUndo)
				|| (change.IsBlind && gone.Exists(change.Overlaps)))
			{
				gone.Add(change);
			}
		}

		return [.. gone];
	}

	/// <summary>
	/// Adds the others when one of some changes came in the middle of a capture, because these are undone together or
	/// not at all.
	/// </summary>
	private static RuleChange[] WithInterwoven(RuleChange[] gone, IReadOnlyList<RuleChange> changes, bool isRedo) =>
		gone.Length > 0 && !isRedo && RuleStep.IsAnyInMiddle(changes) ? [.. changes] : gone;

	private static IEnumerable<RuleChange> InOrder(IEnumerable<RuleChange> changes, bool isRedo) =>
		isRedo ? changes.OrderBy(change => change.First) : changes.OrderByDescending(change => change.First);

	/// <summary>
	/// Lets changes leave that nothing takes back or makes again, while the steps around them stay, except those that would
	/// write without a look at the document. Nobody knows what the document holds once an older change was turned.
	/// </summary>
	/// <param name="gone">The changes.</param>
	/// <param name="isDone">Whether the document holds them.</param>
	/// <param name="rest">The step that they were a part of, which stays, or <see langword="null"/> for none.</param>
	private void LeaveAlone(IReadOnlyList<RuleChange> gone, bool isDone, RuleStep? rest = null)
	{
		RuleStep?[] oldest = [.. _histories.Select((_, index) => _steps.Where(step => step.IsDone && step.Histories.Contains(index)).MinBy(step => step.Last))];
		Queue<(IReadOnlyList<RuleChange> Changes, bool IsDone)> leaving = new([(gone, isDone)]);

		while (leaving.TryDequeue(out var left))
		{
			foreach (RuleChange change in left.Changes)
				Leave(change, left.IsDone, left.Changes);

			foreach (RuleStep step in _steps.Where(step => step != rest && step.Changes.Any(change => change.IsBlind && IsBeside(change, step.IsDone))).ToArray())
			{
				for (int index = 0; index < _histories.Length; index++)
					_histories[index].Barrier = oldest[index] == step ? null : _histories[index].Barrier;

				_ = _steps.Remove(step);
				leaving.Enqueue((step.Changes, step.IsDone));
			}

			foreach (RuleGroup group in _groups.Values)
			{
				RuleChange[] taken = [.. group.Changes.Where(change => change.IsBlind && IsBeside(change, isDone: true))];

				if (taken.Length == 0)
					continue;

				_ = group.Changes.RemoveAll(taken.Contains);
				group.Lost.Add(new RuleLoss([.. taken.SelectMany(change => change.Histories)]));
				leaving.Enqueue((taken, true));
			}

			_unfit.UnionWith(_steps.SelectMany(step => step.Changes.Where(change => IsBeside(change, step.IsDone, isWritten: true))));
			_unfit.UnionWith(Collected.Where(change => IsBeside(change, isDone: true, isWritten: true)));

			bool IsBeside(RuleChange other, bool isDone, bool isWritten = false) => left.Changes
				.Where(change => !isWritten || change.IsWriting)
				.Any(change => left.IsDone ? change.LiesOver(other) : !isDone && other.LiesOver(change));
		}

		void Leave(RuleChange change, bool isDone, IReadOnlyList<RuleChange> all)
		{
			IEnumerable<RuleChange> undone = _steps.Where(step => !step.IsDone).SelectMany(step => step.Changes);

			foreach (int history in change.Histories)
			{
				_histories[history].Forget(change, isDone);
				IEnumerable<RuleChange> beside = isDone ? all : undone.Where(other => other.Histories.Contains(history) && other.LiesOver(change));

				_histories[history].UnsureUntil = beside.Select(other => other.Last).Append(_histories[history].UnsureUntil).Max();
			}

			foreach (RuleOpenChange capture in _captures.Values.Where(capture => isDone && change.LiesOver(capture.Change)))
				capture.Cover(capture.CoveringText);
		}
	}

	/// <summary>Whether an entry finds another document than it needs, once it looks.</summary>
	private bool IsAnyUnfit(IEnumerable<RuleChange> changes, IReadOnlyList<RuleChange> gone, bool isRedo)
	{
		return changes
			.Except(gone)
			.Any(change => !change.IsBlind && change.IsWriting && (_unfit.Contains(change) || gone.Any(other => IsAfter(change, other))));

		bool IsAfter(RuleChange change, RuleChange other) => other.IsWriting && (isRedo ? change.LiesOver(other) : other.LiesOver(change));
	}

	private void Turn(IEnumerable<RuleChange> changes)
	{
		foreach (RuleChange change in changes)
		{
			foreach (int history in change.Histories.Where(history => change.First <= _histories[history].UnsureUntil))
				_histories[history].LoseSaved();
		}
	}

	/// <summary>
	/// Runs changes one after another, up to the first that ends the run, and refuses to run none. One that refuses
	/// changed nothing, so those before it run back, and only when one of them cannot is the run a failure.
	/// </summary>
	private static UndoOutcome Play(IEnumerable<RuleChange> changes, bool redo)
	{
		RuleChange[] ordered = [.. InOrder(changes, redo)];
		ScriptedFault[] faults = redo ? [ScriptedFault.FailsRedo, ScriptedFault.RefusesRedo] : [ScriptedFault.FailsUndo, ScriptedFault.RefusesUndo];

		RuleChange? ending = ordered.FirstOrDefault(change => faults.Contains(change.Fault));
		RuleChange[] before = [.. ordered.TakeWhile(change => change != ending)];

		return ordered.Length == 0 ? UndoOutcome.Refused
			: ending is null ? UndoOutcome.Applied
			: ending.Fault is ScriptedFault.RefusesUndo or ScriptedFault.RefusesRedo && (redo || HaveWayBack()) ? UndoOutcome.Refused
			: UndoOutcome.Failed;

		// The order of a capture and of what came in its middle is known for an undo only.
		bool HaveWayBack() => before.Length == 0 || (!RuleStep.IsAnyInMiddle(ordered) && !before.Any(change => s_faultsOfRedo.Contains(change.Fault)));
	}

	/// <summary>
	/// Finds everything that a refusal of some changes may name: each change in progress that has to end first, and each
	/// step that can run at once and has to.
	/// </summary>
	/// <param name="changes">The changes to undo or to redo.</param>
	/// <param name="step">The step that they are of, or <see langword="null"/> for those of an open group.</param>
	/// <param name="own">The groups that the call is in.</param>
	/// <param name="reverted">The group that the changes are of, or <see langword="null"/> for those of a step.</param>
	private HashSet<string> FindWay(IReadOnlyList<RuleChange> changes, RuleStep? step, IReadOnlyList<RuleGroup> own, RuleGroup? reverted = null)
	{
		HashSet<string> found = [];
		HashSet<RuleStep> passed = [];

		_ = Follow(changes, step);
		return found;

		bool Follow(IReadOnlyList<RuleChange> run, RuleStep? of)
		{
			string[] holders = [.. FindHolders(run, own, reverted)];
			RuleStep[] steps = [.. _steps.Where(other => other != of && IsBefore(other, run, of?.IsDone != false))];

			found.UnionWith(holders);

			foreach (RuleStep next in steps.Where(passed.Add))
			{
				if (!Follow(next.Changes, next))
					_ = found.Add(next.Name);
			}

			return holders.Length > 0 || steps.Length > 0;
		}

		static bool IsBefore(RuleStep other, IReadOnlyList<RuleChange> run, bool isUndo) => other.IsDone
			? other.Changes.Any(above => run.Any(above.LiesOver))
			: !isUndo && run.Any(above => other.Changes.Any(above.LiesOver));
	}

	/// <summary>Finds what is in progress at the places of some changes.</summary>
	/// <param name="changes">The changes that are to run, or one that is to begin.</param>
	/// <param name="own">
	/// The groups whose places are free to the call, so only what they changed over a change counts.
	/// </param>
	/// <param name="reverted">A group that does not count, or <see langword="null"/> for none.</param>
	private IEnumerable<string> FindHolders(IReadOnlyList<RuleChange> changes, IReadOnlyList<RuleGroup> own, RuleGroup? reverted = null)
	{
		IEnumerable<string> captures = _captures.Values.Where(capture => changes.Any(capture.Change.Overlaps)).Select(capture => capture.Change.Name);

		IEnumerable<string> saves = changes
			.SelectMany(change => change.Histories)
			.Where(history => _histories[history].Save?.IsReading == true)
			.Select(_ => "save");

		IEnumerable<string> groups = _groups.Values
			.Where(group => group != reverted)
			.Where(group => own.Contains(group)
				? group.Changes.Exists(change => changes.Any(change.LiesOver))
				: changes.Any(change => group.Claim?.Overlaps(change) == true || group.Changes.Exists(change.Overlaps)))
			.Select(group => group.Name);

		return captures.Concat(saves).Concat(groups).Select(InProgress);
	}

	// ---- Groups, captures and saves.

	/// <summary>Finds what holds places that a call asks for, whose change is then the newest.</summary>
	private HashSet<string> FindHolders(ScriptedCall call, UndoPlaces places, IEnumerable<RuleGroup> free) =>
		[.. FindHolders([new RuleChange("asked", call.Author, [call.History], places, long.MaxValue)], [.. free])];

	/// <summary>
	/// Finds the groups that a call works in: those of its flow that the author of the innermost open one opened.
	/// </summary>
	private RuleGroup[] FindOwn(RuleGroup? inside)
	{
		RuleGroup[] open = [.. inside?.Flow.Where(IsOpen) ?? []];
		return [.. open.Where(group => group.Author == open[0].Author)];
	}

	private RuleGroup? CreateGroup(ScriptedCall call)
	{
		if (call.Slot is not { } slot || _groups.ContainsKey(slot))
			return null;

		RuleGroup? outer = FindGroup(call.Group);
		string? author = call.Author ?? outer?.Author;

		return new RuleGroup(slot, author, outer)
		{
			Claim = call.IsAlternative ? new RuleChange(slot, author, [call.History], call.Places, _time) : null,
			FreeGroups = [.. outer?.Flow.Where(group => group.Author == author) ?? []],
		};
	}

	private void Close(RuleGroup group)
	{
		_ = _groups.Remove(group.Name);

		// A step leaves as a whole, so what is left of a broken group leaves when it would become a step.
		RuleLoss? loss = group.Lost.Find(loss => !loss.IsOwnBarrier);
		HashSet<RuleChange> broken = group.WithUnder(group.Changes.Where(change => loss is not null || group.Leaving.Contains(change)));
		loss ??= group.LeavingLoss;

		_ = group.Changes.RemoveAll(broken.Contains);

		if (broken.Count > 0)
			Add(MakeStep(group, broken), leavingAt: loss?.Named);

		if (group.Changes.Count > 0)
			Add(MakeStep(group, group.Changes));
	}

	private static RuleStep MakeStep(RuleGroup group, IEnumerable<RuleChange> changes) => new(group.Name, [group.Author], changes)
	{
		Barriers = [.. group.Lost.Where(loss => loss.IsOwnBarrier).SelectMany(loss => loss.Histories)],
	};

	private UndoOutcome? Revert(RuleGroup group, IReadOnlyList<RuleGroup> own)
	{
		if (group.IsJoined)
		{
			// The outer group goes on with the changes of a nested one, so the session closes that.
			Close(group);
			return null;
		}

		_inTheWay = FindWay(group.Changes, step: null, own, group);
		RuleChange[] gone = FindGone(group.Changes, isRedo: false);

		UndoOutcome outcome =
			_inTheWay.Count > 0 ? UndoOutcome.Refused
			: group.Changes.Count == 0 ? UndoOutcome.NothingToApply
			: IsAnyUnfit(group.Changes, gone, isRedo: false) ? UndoOutcome.Refused
			: Play(group.Changes.Except(gone = WithInterwoven(gone, group.Changes, isRedo: false)), redo: false);

		if (_inTheWay.Count == 0 && gone.Length > 0 && (outcome == UndoOutcome.Applied || gone.Length == group.Changes.Count))
		{
			_ = group.Changes.RemoveAll(gone.Contains);
			group.Lost.Add(new RuleLoss([.. gone.SelectMany(change => change.Histories)]));

			// The rest was taken back or is none, so nothing in the group lies under what leaves it.
			_ = _groups.Remove(group.Name);
			LeaveAlone(gone, isDone: true);
		}

		if (outcome != UndoOutcome.Refused)
		{
			RuleStep taken = new(group.Name, [group.Author], group.Changes) { UndoneAt = ++_time };

			if (outcome == UndoOutcome.Failed)
				EndAt(taken.Changes, $"the failed revert of \"{group.Name}\"");
			else if (group.HasLost)
				outcome = UndoOutcome.Incomplete;

			group.Changes.Clear();

			// Nobody can make the changes again, so they leave as an undone step does.
			if (outcome != UndoOutcome.Failed)
			{
				Turn(taken.Changes);
				_steps.Add(taken);
				Leave([taken], []);
			}
		}

		Close(group);
		return outcome;
	}

	private UndoCaptureOutcome End(RuleOpenChange capture, FakeCaptureEnd end)
	{
		RuleSave? save = _histories[capture.History].Save;
		RuleChange change = capture.Change with { Last = ++_time };

		if (end.IsSaidUnchanged)
			return UndoCaptureOutcome.Unchanged;

		// Another capture that began meanwhile can have read what this one changed and took back.
		bool isReadByOther = _captures.Values.Any(other => other.Change.First > change.First && other.Change.Overlaps(change));

		if (end.IsEqual && !capture.IsTouched && !capture.IsCovered && !isReadByOther)
		{
			save?.Miss();
			return UndoCaptureOutcome.Unchanged;
		}

		if (!capture.IsCovered)
		{
			Record(change, capture.Group);
			return UndoCaptureOutcome.Recorded;
		}

		string text = capture.CoveringText ?? $"\"{change.Name}\", which could not be recorded";
		EndAt([change], text);

		if (FindCollector(capture.Group) is { } collector)
			collector.Lost.Add(new RuleLoss([capture.History]) { Named = { [capture.History] = text } });

		return UndoCaptureOutcome.NoStep;
	}

	private void Save(int history)
	{
		RuleHistory own = _histories[history];

		if (own.Save is { } save)
		{
			own.Saved = null;

			if (!save.IsReading)
				save.Read = null;
		}
		else
			own.Saved = FindSaved(history);
	}

	private void EndReading(int history)
	{
		if (_histories[history].Save is not { IsReading: true } save)
			return;

		save.IsReading = false;
		save.Read = save.IsExact ? FindSaved(history) : null;
		_histories[history].Saved = null;
	}

	/// <summary>
	/// Finds the changes that a file holds which is written now, or <see langword="null"/> while a capture is in the middle
	/// of its change.
	/// </summary>
	private HashSet<RuleChange>? FindSaved(int history) =>
		_captures.Values.Any(capture => capture.History == history) ? null : [.. DoneChangesOf(history)];

	/// <summary>One change at places of one or several histories, which can take a while.</summary>
	/// <param name="Name">The name of the entry.</param>
	/// <param name="Author">Who made it.</param>
	/// <param name="Histories">The indices of the histories that it is on.</param>
	/// <param name="Places">What it changed there.</param>
	/// <param name="First">When it began.</param>
	private sealed record RuleChange(string Name, string? Author, IReadOnlyList<int> Histories, UndoPlaces Places, long First)
	{
		public long Last { get; init; } = First;

		public ScriptedFault Fault { get; init; }

		public bool IsCapture { get; init; }

		/// <summary>Whether the change is undone and redone without a look at the document.</summary>
		public bool IsBlind => IsCapture || Fault == ScriptedFault.ChecksNothing;

		public bool IsWriting => Fault is not (ScriptedFault.IsGoneAtUndo or ScriptedFault.IsGoneAtRedo);

		public bool Overlaps(RuleChange other) => Histories.Intersect(other.Histories).Any() && Places.Overlaps(other.Places);

		public bool LiesOver(RuleChange other) => this != other && Last > other.First && Overlaps(other);
	}

	private sealed class RuleStep(string name, IEnumerable<string?> authors, IEnumerable<RuleChange> changes)
	{
		public string Name => name;

		public IReadOnlySet<string?> Authors { get; } = authors.ToHashSet();

		public IReadOnlyList<RuleChange> Changes { get; } = [.. changes.OrderBy(change => change.First)];

		/// <summary>The histories in which the action did something without a way back, as its own barrier said.</summary>
		public HashSet<int> Barriers { get; init; } = [];

		/// <summary>The part of the step with some of its changes.</summary>
		public RuleStep PartOf(IEnumerable<RuleChange> part)
		{
			RuleStep cut = new(name, Authors, part);
			return new RuleStep(name, Authors, cut.Changes) { Barriers = [.. Barriers.Where(history => cut.Histories.Contains(history) || !Histories.Contains(history))] };
		}

		/// <summary>The step without changes that nothing takes back or makes again.</summary>
		public RuleStep Without(IReadOnlyList<RuleChange> gone) => new(name, Authors, Changes.Except(gone))
		{
			Barriers = [.. Barriers, .. IsDone ? gone.SelectMany(change => change.Histories) : []],
			UndoneAt = UndoneAt,
		};

		/// <summary>The histories of the step, in the order in which their limits count.</summary>
		public IEnumerable<int> Histories => Changes.SelectMany(change => change.Histories).Distinct().Order();

		public long First => Changes[0].First;

		public long Last => Changes.Max(change => change.Last);

		/// <summary>When the step was undone, or <see langword="null"/> while it is done.</summary>
		public long? UndoneAt { get; set; }

		public bool IsDone => UndoneAt is null;

		/// <summary>
		/// Whether the changes can be made again, for which no order exists when one came in the middle of a capture.
		/// </summary>
		public bool HasRedo =>
			!Changes.Any(change => change.Fault == ScriptedFault.HasNoRedo) && !IsAnyInMiddle(Changes);

		/// <summary>Whether one of some changes came in the middle of a capture among them.</summary>
		public static bool IsAnyInMiddle(IReadOnlyList<RuleChange> changes) =>
			changes.Any(capture => capture.IsCapture && changes.Any(other => IsInMiddleOf(other, capture)));

		private static bool IsInMiddleOf(RuleChange other, RuleChange capture) =>
			!other.IsCapture && other.LiesOver(capture) && capture.LiesOver(other);

		public bool LiesOver(RuleStep other) => this != other && Changes.Any(change => other.Changes.Any(change.LiesOver));
	}

	/// <param name="name">The name of the group.</param>
	/// <param name="author">Who makes it.</param>
	/// <param name="outer">The group in whose flow it opened, or <see langword="null"/> for none.</param>
	private sealed class RuleGroup(string name, string? author, RuleGroup? outer)
	{
		public string Name => name;

		public string? Author => author;

		public RuleGroup? Outer => outer;

		/// <summary>The group with every one around it, from the innermost.</summary>
		public IEnumerable<RuleGroup> Flow => [this, .. outer?.Flow ?? []];

		/// <summary>Whether the group gives its changes to the one around it, which it does for the same author.</summary>
		public bool IsJoined => outer?.Author == author && outer is not null;

		/// <summary>The group with the ones around it that take in its changes.</summary>
		public IEnumerable<RuleGroup> WithJoined => IsJoined ? outer!.WithJoined.Prepend(this) : [this];

		/// <summary>The places that the group asked for.</summary>
		public RuleChange? Claim { get; init; }

		/// <summary>The groups whose places were free to it when it asked.</summary>
		public IReadOnlyList<RuleGroup> FreeGroups { get; init; } = [];

		public List<RuleChange> Changes { get; } = [];

		/// <summary>What of the group stays in a document for good.</summary>
		public List<RuleLoss> Lost { get; } = [];

		/// <summary>What the group did before a history was cleared under it, which is no part of what it did later.</summary>
		public HashSet<RuleChange> Leaving { get; } = [];

		public RuleLoss? LeavingLoss { get; set; }

		/// <summary>Whether a history was cleared that held something of the group.</summary>
		public bool IsCleared { get; set; }

		/// <summary>Whether no revert takes back all of the group.</summary>
		public bool HasLost => IsCleared || Lost.Count > 0;

		/// <summary>Some changes with those of the group that they lie over.</summary>
		public HashSet<RuleChange> WithUnder(IEnumerable<RuleChange> some)
		{
			HashSet<RuleChange> found = [.. Changes.Intersect(some)];

			while (Changes.Find(change => !found.Contains(change) && found.Any(over => over.LiesOver(change))) is { } under)
				_ = found.Add(under);

			return found;
		}
	}

	/// <summary>A part of a group that has no way back.</summary>
	private sealed class RuleLoss(HashSet<int> histories)
	{
		/// <summary>The histories whose document still holds the part.</summary>
		public HashSet<int> Histories => histories;

		/// <summary>What some histories say of their end since then.</summary>
		public Dictionary<int, string?> Named { get; } = [];

		public bool IsOwnBarrier { get; init; }
	}

	/// <summary>The change of a capture that has not ended.</summary>
	private sealed class RuleOpenChange(RuleChange change, RuleGroup? group)
	{
		public RuleChange Change => change;

		public int History => change.Histories[0];

		/// <summary>The group that takes in the change.</summary>
		public RuleGroup? Group => group;

		/// <summary>Whether somebody recorded at the places of the capture since it began.</summary>
		public bool IsTouched { get; set; }

		/// <summary>
		/// Whether something at the places of the capture has no way back, so the capture has none either.
		/// </summary>
		public bool IsCovered { get; private set; }

		public string? CoveringText { get; private set; }

		public void Cover(string? text) => (IsCovered, CoveringText) = (true, text);
	}

	private sealed class RuleHistory
	{
		/// <summary>The changes that the file holds, or <see langword="null"/> while nobody can say.</summary>
		public HashSet<RuleChange>? Saved { get; set; } = [];

		/// <summary>The save that is on its way.</summary>
		public RuleSave? Save { get; set; }

		/// <summary>When the last change was made that is next to one that left alone.</summary>
		public long UnsureUntil { get; set; }

		/// <summary>What the history says of the end of its list.</summary>
		public string? Barrier { get; set; }

		/// <summary>
		/// Notes that a change is no longer there to turn. The file and the document stay comparable when they agree on it.
		/// </summary>
		public void Forget(RuleChange change, bool isDone)
		{
			Saved = Without(Saved);

			if (Save is not null)
				Save.Read = Without(Save.Read);

			HashSet<RuleChange>? Without(HashSet<RuleChange>? held) => held is null || held.Remove(change) != isDone ? null : held;
		}

		public void LoseSaved()
		{
			Saved = null;
			Save?.Miss();

			if (Save is not null)
				Save.Read = null;
		}
	}

	private sealed class RuleSave
	{
		public bool IsReading { get; set; } = true;

		/// <summary>Whether nothing changed while the save read, so it is known what it read.</summary>
		public bool IsExact { get; private set; } = true;

		/// <summary>The changes that the save read.</summary>
		public HashSet<RuleChange>? Read { get; set; }

		public void Miss() => IsExact &= !IsReading;
	}
}
