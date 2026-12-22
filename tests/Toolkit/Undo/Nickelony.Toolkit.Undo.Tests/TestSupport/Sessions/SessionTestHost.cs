namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Plays the calls of a random session on real histories beside a document, and checks after each call that the two agree.
/// </summary>
/// <remarks>
/// Every call runs in a flow of its own, as the calls of several authors do, so no call sees the group or the run of
/// another one. The world checks these properties:
/// <list type="bullet">
/// <item><description>The document is the one that results from making only the changes that are done, in order.</description></item>
/// <item><description>A history without unsaved changes shows what the last save wrote.</description></item>
/// <item><description>An entry is disposed once, when no list and no open group holds it any more.</description></item>
/// <item><description>The events of the steps tell the same story as the lists.</description></item>
/// <item><description>An undo that names no author is not refused for a step of one history while nothing is in progress.</description></item>
/// <item><description>Every step can be undone at the end, and every undone step can be redone.</description></item>
/// </list>
/// </remarks>
internal sealed class SessionTestHost
{
	private const int HistoryCount = 2;

	private readonly object _sync = new();
	private readonly ExecutionContext _flow = ExecutionContext.Capture() ?? throw new InvalidOperationException("The flow of the test is suppressed.");

	private readonly UndoTracker _tracker;
	private readonly UndoHistory[] _histories;
	private readonly UndoHistoryOptions _options;

	private readonly List<ScriptedUndoEntry> _entries = [];
	private readonly Dictionary<string, (UndoGroup Group, ExecutionContext Flow)> _groups = [];
	private readonly Dictionary<string, (UndoCaptureHandle<long[]> Handle, ScriptedCall Call, List<FakeWrite> Log)> _captures = [];

	private readonly Dictionary<FakeCell, long>[] _saved;
	private readonly bool[] _isOutsideUnsaved = new bool[HistoryCount];
	private readonly Dictionary<UndoStep, bool> _stepsOfEvents = [];
	private readonly List<Task> _pending = [];
	private readonly List<UndoChange[]> _reverted = [];

	private ScriptedCall? _during;
	private int _runsUntilDuring;
	private bool _hasQueuedRuns;
	private string? _broken;

	public SessionTestHost(UndoHistoryOptions options)
	{
		_options = options;
		_tracker = new UndoTracker(reportFault: exception => Report($"a fault was contained: {exception.Message}"));
		_histories = [_tracker.CreateHistory("x", options), _tracker.CreateHistory("y", options)];
		_saved = [ReadHistory(0), ReadHistory(1)];

		foreach (UndoHistory history in _histories)
			history.StepChanged += (_, args) => Follow(args);
	}

	public FakeCellDocument Document { get; } = new();

	/// <summary>Whether something outside the rules touched the document, after which only the checks of the entries hold.</summary>
	public bool AreEntriesChecking { get; private set; }

	public IReadOnlyList<UndoHistory> Histories => _histories;

	/// <summary>Plays the calls, and returns the first property that broke, or <see langword="null"/> when all held.</summary>
	public async Task<string?> PlayAsync(IReadOnlyList<ScriptedCall> calls, Action<ScriptedCall, UndoResult?>? afterEach = null)
	{
		foreach (ScriptedCall call in calls)
		{
			UndoResult? result = await MakeAsync(call).ConfigureAwait(false);

			while (TakePending() is { } pending)
				await pending.WaitAsync(TimeSpan.FromSeconds(10.0)).ConfigureAwait(false);

			Check();
			afterEach?.Invoke(call, result);

			if (_broken is not null)
				return _broken;
		}

		await EndAsync().ConfigureAwait(false);
		return _broken;
	}

	public void Report(string broken)
	{
		lock (_sync)
			_broken ??= broken;
	}

	/// <summary>Makes the calls that wait for a run, once the last entry of the step changed the document.</summary>
	public void NoteRun()
	{
		ScriptedCall? during;

		lock (_sync)
		{
			if (_during is null || --_runsUntilDuring > 0)
				return;

			during = _during;
			_during = null;
		}

		for (ScriptedCall? call = during; call is not null; call = call.Next)
		{
			// A run that the call starts waits for this one, so the world awaits it once this one ended.
			Task made = MakeAsync(call);

			lock (_sync)
				_pending.Add(made);
		}
	}

	/// <summary>
	/// Accepts what a run left behind that ended in the middle of a step. The entries that ran before in a step that holds a
	/// capture restored states of the time in which the capture was open, which no change of the session made.
	/// </summary>
	/// <param name="entry">The entry that ended the run.</param>
	/// <param name="isRefusal">Whether the entry changed nothing, so the run ended in the middle only when others ran before.</param>
	public void AcceptFailure(ScriptedUndoEntry entry, bool isRefusal)
	{
		IReadOnlyList<UndoChange> step = _histories
			.SelectMany(history => history.List.Done.Concat(history.List.Undone))
			.Select(node => node.Changes)
			.Concat(_reverted)
			.FirstOrDefault(changes => changes.Any(change => change.Entry == entry)) ?? [];

		if (!step.Any(change => change.IsCapture) || (isRefusal && step.MaxBy(change => change.First)?.Entry == entry))
			return;

		foreach (UndoChange change in step)
		{
			foreach (UndoStepList list in change.Lists)
				Document.Accept(FakeCellDocument.CellsOf(Array.IndexOf(_histories, list.History), change.Places));
		}
	}

	private Task? TakePending()
	{
		lock (_sync)
		{
			if (_pending.Count == 0)
				return null;

			Task pending = _pending[0];
			_pending.RemoveAt(0);

			return pending;
		}
	}

	private Task<UndoResult?> MakeAsync(ScriptedCall call)
	{
		Task<UndoResult?>? made = null;
		ExecutionContext flow = call.IsAlternative && call.Slot is not null && _groups.TryGetValue(call.Slot, out var group) ? group.Flow : _flow;

		ExecutionContext.Run(flow, _ => made = MakeInFlowAsync(call), state: null);
		return made ?? throw new InvalidOperationException("The call did not start.");
	}

	private async Task<UndoResult?> MakeInFlowAsync(ScriptedCall call)
	{
		UndoHistory history = _histories[call.History];

		switch (call.Kind)
		{
			case ScriptedCallKind.Record:
			case ScriptedCallKind.RecordSpanning:
				Record(call);
				return null;

			case ScriptedCallKind.Amend:
				Amend(call, history);
				return null;

			case ScriptedCallKind.Barrier:
				_ = Document.Write(FakeCellDocument.CellsOf(call.History, call.Places));
				history.RecordBarrier("a change without a way back", call.Places);

				return null;

			case ScriptedCallKind.Undo:
				return await RunAsync(call, history.NextUndo, history.UndoAsync).ConfigureAwait(false);

			case ScriptedCallKind.Redo:
				return await RunAsync(call, history.NextRedo, history.RedoAsync).ConfigureAwait(false);

			case ScriptedCallKind.UndoOwn:
				UndoAuthorHistory undone = history.ForAuthor(call.Author);
				return await RunAsync(call, undone.NextUndo, undone.UndoAsync).ConfigureAwait(false);

			case ScriptedCallKind.RedoOwn:
				UndoAuthorHistory redone = history.ForAuthor(call.Author);
				return await RunAsync(call, redone.NextRedo, redone.RedoAsync).ConfigureAwait(false);

			case ScriptedCallKind.UndoStep when history.UndoSteps is { Count: > 0 } steps:
				UndoStep done = steps[call.StepIndex % steps.Count];
				return await RunAsync(call, done, token => history.UndoAsync(done, token)).ConfigureAwait(false);

			case ScriptedCallKind.RedoStep when history.RedoSteps is { Count: > 0 } steps:
				UndoStep taken = steps[call.StepIndex % steps.Count];
				return await RunAsync(call, taken, token => history.RedoAsync(taken, token)).ConfigureAwait(false);

			case ScriptedCallKind.UndoHereOnly when history.UndoSteps is { Count: > 0 } steps:
				UndoStep cut = steps[call.StepIndex % steps.Count];
				return await RunAsync(call, step: null, token => history.UndoHereOnlyAsync(cut, token)).ConfigureAwait(false);

			case ScriptedCallKind.Discard when history.UndoSteps is { Count: > 0 } steps:
				history.Discard(steps[call.StepIndex % steps.Count], "a discarded step");
				return null;

			case ScriptedCallKind.Save:
				Save(history, call.History);
				return null;

			case ScriptedCallKind.Clear:
				history.Clear();
				return null;

			case ScriptedCallKind.ClearOwnEntries when !HasCapture(isSpanning: true):
				AreEntriesChecking = true;
				history.ClearOwnEntries();

				return null;

			case ScriptedCallKind.ChangeOutside:
				ChangeOutside(history);
				return null;

			case ScriptedCallKind.BeginGroup when call.Slot is { } slot && !_groups.ContainsKey(slot):
				BeginGroup(call, history, slot);
				return null;

			case ScriptedCallKind.CloseGroup when call.Slot is { } slot && _groups.Remove(slot, out var closed):
				closed.Group.Dispose();
				return null;

			case ScriptedCallKind.RevertGroup when call.Slot is { } slot && _groups.Remove(slot, out var reverted):
				UndoChange[] changes = [.. reverted.Group.Content.Changes];
				_reverted.Add(changes);
				Expect(call, changes.Length);

				UndoResult revert = await reverted.Group.RevertAsync().ConfigureAwait(false);
				lock (_sync)
					_during = null;

				return revert;

			case ScriptedCallKind.BeginCapture when call.Slot is { } slot && !_captures.ContainsKey(slot):
				BeginCapture(call, history, slot);
				return null;

			case ScriptedCallKind.CommitCapture when call.Slot is { } slot && _captures.Remove(slot, out var capture):
				capture.Log.Add(Document.Write(FakeCellDocument.CellsOf(capture.Call.History, capture.Call.Places)));
				_ = capture.Handle.Commit();

				return null;

			case ScriptedCallKind.DropCapture when call.Slot is { } slot && _captures.Remove(slot, out var dropped):
				dropped.Handle.Dispose();

				// What the capture changed before the host gave it up stays in the document without a step.
				if (dropped.Log.Count > 0)
					_histories[dropped.Call.History].RecordBarrier("a change that was given up", dropped.Call.Places);

				return null;

			default:
				return null;
		}
	}

	private UndoGroup? FindGroup(string? slot) => slot is not null && _groups.TryGetValue(slot, out var open) ? open.Group : null;

	private void Record(ScriptedCall call)
	{
		UndoGroup? group = FindGroup(call.Slot);
		FakeCell[] cells = CellsOf(call);
		Dictionary<FakeCell, long> before = Document.Read(cells);
		ScriptedUndoEntry entry = new(this, call, Document.Write(cells), before);

		lock (_sync)
			_entries.Add(entry);

		if (call.Kind == ScriptedCallKind.RecordSpanning)
		{
			if (group is null)
				_tracker.RecordSpanning(entry, _histories);
			else
				_tracker.RecordSpanning(entry, _histories, group);
		}
		else
			_histories[call.History].Record(entry, group);
	}

	private void Amend(ScriptedCall call, UndoHistory history)
	{
		UndoGroup? group = FindGroup(call.Slot);

		ScriptedUndoEntry? newest = group?.Content.Changes.LastOrDefault()?.Entry as ScriptedUndoEntry
			?? (history.ForAuthor(call.Author).NextUndo?.Node?.Changes[^1].Entry as ScriptedUndoEntry);

		if (newest is null)
			return;

		// The change comes first and the history then says whether the entry may cover it, as for a view that goes on typing.
		FakeCell[] cells = FakeCellDocument.CellsOf(call.History, newest.Places);
		Dictionary<FakeCell, long> before = Document.Read(cells);
		FakeWrite write = Document.Write(cells);

		if (history.TryAmendNewest(newest, group))
		{
			newest.Extend(write);
			return;
		}

		ScriptedUndoEntry own = new(this, call with { Kind = ScriptedCallKind.Record, Places = newest.Places, MergeKey = null }, write, before);

		lock (_sync)
			_entries.Add(own);

		history.Record(own, group);
	}

	private async Task<UndoResult?> RunAsync(ScriptedCall call, UndoStep? step, Func<CancellationToken, ValueTask<UndoResult>> runAsync)
	{
		UndoStep? expected = step?.FindBlockingStep();
		bool isJoint = call.Kind is ScriptedCallKind.UndoOwn or ScriptedCallKind.RedoOwn && step?.Authors.Count > 1;
		bool isFree = _groups.Count == 0 && _captures.Count == 0 && step?.Node?.IsSpanning == false;
		bool isAlone = !_hasQueuedRuns && call.During is null;

		if (step?.Node is { } node)
			Expect(call, node.Changes.Count);

		UndoResult result = await runAsync(CancellationToken.None).ConfigureAwait(false);

		lock (_sync)
			_during = null;

		if (!isAlone || step is null)
			return result;

		if (isJoint)
		{
			if (result.Outcome != UndoOutcome.Refused)
				Report("one author ran a step that several made");
		}
		else if (result.BlockingStep?.Description != expected?.Description || (expected is not null && result.Outcome != UndoOutcome.Refused))
			Report("the call did not give the answer that the step gave before it");

		if (call.Kind is ScriptedCallKind.Undo or ScriptedCallKind.Redo && isFree && result.BlockingStep is not null)
			Report("a call without an author was refused for a step of one history");

		return result;
	}

	/// <summary>Lets another flow make a call when the last of some entries ran.</summary>
	private void Expect(ScriptedCall call, int entryCount)
	{
		lock (_sync)
		{
			_during = call.During;
			_runsUntilDuring = entryCount;
			_hasQueuedRuns |= call.During is not null;
		}
	}

	private void Save(UndoHistory history, int index)
	{
		// The file holds the document of the call, also when the history learns of the save only after the run on it.
		_saved[index] = ReadHistory(index);
		_isOutsideUnsaved[index] = false;

		history.MarkSaved();
	}

	/// <summary>
	/// Whether a step holds a capture, which has no check that could tell that the document changed outside the rules.
	/// </summary>
	private bool HasCapture(bool isSpanning) => _histories
		.SelectMany(history => history.List.Done.Concat(history.List.Undone))
		.Any(node => (node.IsSpanning || !isSpanning) && node.Changes.Any(change => change.IsCapture));

	private void ChangeOutside(UndoHistory history)
	{
		if (_groups.Count > 0 || _captures.Count > 0 || HasCapture(isSpanning: false) || history.NextUndo is not { Node: { } node } step || step.FindBlockingStep() is not null)
			return;

		if (node.Changes is not [{ Entry: ScriptedUndoEntry entry }] || !entry.TryTakeBackOutside())
			return;

		foreach (UndoStepList list in node.Lists)
			_isOutsideUnsaved[Array.IndexOf(_histories, list.History)] = true;

		AreEntriesChecking = true;
	}

	private void BeginGroup(ScriptedCall call, UndoHistory history, string slot)
	{
		UndoGroup? group = null;

		if (call.IsAlternative)
		{
			bool isOpen = history.TryBeginGroup(slot, call.Places, out group, out UndoStep? holder, call.Author);

			if (isOpen != group is not null || isOpen != holder is null)
				Report("TryBeginGroup gave neither a group nor a holder, or both");
		}
		else
			group = _tracker.BeginGroup(slot, call.Author);

		if (group is not null)
			_groups[slot] = (group, ExecutionContext.Capture() ?? _flow);
	}

	private void BeginCapture(ScriptedCall call, UndoHistory history, string slot)
	{
		FakeCell[] cells = FakeCellDocument.CellsOf(call.History, call.Places);
		List<FakeWrite> log = [];

		UndoCaptureRequest<long[]> request = new()
		{
			Description = slot,
			Author = call.Author,
			Places = call.Places,
			Group = FindGroup(call.Group),
			Comparer = EqualityComparer<long[]>.Create((left, right) => left.AsSpan().SequenceEqual(right)),
			CaptureState = () => [.. cells.Select(cell => Document[cell])],

			ApplyState = state =>
			{
				Document.Restore(cells.Zip(state).ToDictionary(cell => cell.First, cell => cell.Second));

				log.ForEach(write => write.IsDone = !write.IsDone);

				NoteRun();
			},
		};

		UndoCaptureHandle<long[]>? handle;

		if (call.IsAlternative)
		{
			bool isOpen = history.TryBeginCapture(request, out handle, out UndoStep? holder);

			if (isOpen != handle is not null || isOpen != holder is null)
				Report("TryBeginCapture gave neither a capture nor a holder, or both");
		}
		else
			handle = history.BeginCapture(request);

		if (handle is null)
			return;

		_captures[slot] = (handle, call, log);

		// A drag changes the document all the time and not only when it ends.
		if (call.StepIndex % 2 == 0)
			log.Add(Document.Write(cells));
	}

	private void Check()
	{
		if (Document.FindDifference() is { } cell)
			Report($"{cell} is not what the done changes leave");

		for (int index = 0; index < HistoryCount; index++)
		{
			// A history learns what an open capture changed only when the capture ends.
			bool isChanging = _isOutsideUnsaved[index] || _captures.Values.Any(capture => capture.Call.History == index);

			if (!_histories[index].IsDirty && !isChanging && !ReadHistory(index).SequenceEqual(_saved[index]))
				Report($"{"xy"[index]} reports no unsaved changes and does not show what was saved");

			CheckLimits(_histories[index]);
		}

		CheckEntries();

		if (_hasQueuedRuns)
			return;

		HashSet<(UndoStep, bool)> listed = [.. _histories.SelectMany(history => history.UndoSteps.Select(step => (step, true)).Concat(history.RedoSteps.Select(step => (step, false))))];

		if (!listed.SetEquals(_stepsOfEvents.Select(step => (step.Key, step.Value))))
			Report("the events of the steps and the lists do not agree");
	}

	private void CheckLimits(UndoHistory history)
	{
		if (history.UndoSteps.SelectMany(step => step.Authors).GroupBy(author => author ?? string.Empty).Any(steps => steps.Count() > _options.MaxDepth))
			Report("an author has more steps than the depth allows");

		long bytes = history.UndoSteps.Concat(history.RedoSteps).Sum(step => step.Node?.Changes.Sum(change => change.Entry.EstimatedBytes) ?? 0);

		if (bytes != history.List.Bytes)
			Report("the history counts other bytes than its steps hold");

		// A step can grow over the budget while the oldest one runs, and only the next record then drops that one.
		if (bytes > _options.MaxEstimatedBytes && history.UndoSteps.Count + history.RedoSteps.Count > 1 && !_hasQueuedRuns)
			Report("the history holds more bytes than its budget allows");
	}

	private void CheckEntries()
	{
		HashSet<IUndoEntry> held =
		[
			.. _histories
				.SelectMany(history => history.List.Done.Concat(history.List.Undone))
				.SelectMany(node => node.Changes)
				.Concat(_groups.Values.SelectMany(group => group.Group.Content.Changes))
				.Select(change => change.Entry),
		];

		foreach (ScriptedUndoEntry entry in _entries)
		{
			if (entry.DisposeCount != (held.Contains(entry) ? 0 : 1))
				Report($"{entry.Description} was disposed {entry.DisposeCount} times while {(held.Contains(entry) ? "a list holds it" : "nothing holds it")}");
		}
	}

	/// <summary>Closes what is open, undoes everything, does it again, and forgets it.</summary>
	private async Task EndAsync()
	{
		foreach ((UndoGroup group, _) in _groups.Values)
			group.Dispose();

		_groups.Clear();

		foreach (string slot in _captures.Keys.ToArray())
			_ = await MakeAsync(new ScriptedCall(ScriptedCallKind.DropCapture) { Slot = slot }).ConfigureAwait(false);

		Check();

		await ExhaustAsync(redo: false).ConfigureAwait(false);
		await ExhaustAsync(redo: true).ConfigureAwait(false);

		foreach (UndoHistory history in _histories)
			history.Clear();

		Check();
	}

	private async Task ExhaustAsync(bool redo)
	{
		while (_broken is null)
		{
			UndoHistory[] waiting = [.. _histories.Where(history => redo ? history.CanRedo : history.CanUndo)];

			if (waiting.Length == 0)
				return;

			bool isStuck = true;

			foreach (UndoHistory history in waiting)
			{
				UndoResult result = redo ? await history.RedoAsync().ConfigureAwait(false) : await history.UndoAsync().ConfigureAwait(false);
				Check();

				isStuck &= result.BlockingStep is not null;

				// An entry that refuses keeps its step, so the host drops it, or gives the redo up.
				if (result.Outcome != UndoOutcome.Refused || result.BlockingStep is not null)
					continue;

				if (redo)
					history.Clear();
				else if (result.Step is { } refused)
					history.Discard(refused, "a refused step");

				Check();
			}

			if (isStuck)
				Report(redo ? "nobody can redo any more" : "nobody can undo any more");
		}
	}

	private void Follow(StepChangedEventArgs args)
	{
		if (_hasQueuedRuns)
			return;

		bool wasListed = _stepsOfEvents.TryGetValue(args.Step, out bool wasDone);

		bool isExpected = args.Kind switch
		{
			UndoStepChangeKind.Recorded => !wasListed,
			UndoStepChangeKind.Extended => wasListed && wasDone,
			UndoStepChangeKind.Redone => wasListed && !wasDone,
			UndoStepChangeKind.Undone or UndoStepChangeKind.Joined => wasListed && wasDone,
			_ => wasListed,
		};

		if (!isExpected || (args.Kind == UndoStepChangeKind.Dropped) != args.DropKind is not null)
			Report($"the event {args.Kind} of {args.Step.Description} does not follow from the events before it");

		if (args.Kind is UndoStepChangeKind.Joined or UndoStepChangeKind.Dropped)
			_ = _stepsOfEvents.Remove(args.Step);
		else
			_stepsOfEvents[args.Step] = args.Kind != UndoStepChangeKind.Undone;
	}

	private Dictionary<FakeCell, long> ReadHistory(int index) => Document.Read(FakeCellDocument.CellsOf(index, UndoPlaces.Everything));

	private static FakeCell[] CellsOf(ScriptedCall call)
	{
		FakeCell[] cells = FakeCellDocument.CellsOf(call.History, call.Places);
		return call.Kind == ScriptedCallKind.RecordSpanning ? [.. cells, .. FakeCellDocument.CellsOf(1 - call.History, call.Places)] : cells;
	}
}
