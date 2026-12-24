using System.Runtime.CompilerServices;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Plays the calls of a random session on real histories beside a document, and checks after each call that the two agree.
/// </summary>
/// <remarks>
/// Every call runs in a flow of its own, as the calls of several authors do, so no call sees the group or the run of
/// another one. The world checks these properties: <list type="bullet"> <item><description>The document is the one that
/// results from making only the changes that are done, in order.</description></item> <item><description>A history
/// without unsaved changes shows what the last save wrote.</description></item> <item><description>An entry is disposed
/// once, when no list and no open group holds it any more.</description></item> <item><description>The events of the
/// steps tell the same story as the lists.</description></item> <item><description>What asks for places gets none that
/// something else holds that began earlier and has not ended.</description></item> <item><description>An undo that
/// names no author is not refused for a step of one history while nothing is in progress.</description></item>
/// <item><description>What a refusal names can run at once, or is in progress, and a host that hands it over comes to the
/// step that it asked for.</description></item> <item><description>A history shows every step that it holds, and it holds
/// more than its limits allow only while the oldest step would take a newest one along. A limit of a history never takes
/// the step with its last change, nor the one that an undo takes next.</description></item>
/// <item><description>Every step can be undone at the end, and every undone step can be redone.</description></item>
/// </list>
/// </remarks>
internal sealed class SessionTestHost
{
	private const int HistoryCount = 2;
	private const int MaxRounds = 200;

	private readonly object _sync = new();
	private readonly ExecutionContext _flow = ExecutionContext.Capture() ?? throw new InvalidOperationException("The flow of the test is suppressed.");

	private readonly UndoTracker _tracker;
	private readonly UndoHistory[] _histories;

	private readonly List<ScriptedUndoEntry> _entries = [];
	private readonly Dictionary<string, (UndoGroup Group, ExecutionContext Flow)> _groups = [];
	private readonly Dictionary<string, HeldPlaces> _held = [];
	private readonly Dictionary<string, OpenCaptureState> _captures = [];

	private readonly Dictionary<string, WaitingGroup> _waiting = [];

	// What the file holds of each history, or null while nobody can say.
	private readonly Dictionary<FakeCell, long>?[] _saved;
	private readonly (UndoSaveHandle Save, Dictionary<FakeCell, long> Content, bool IsRead)?[] _saves = new (UndoSaveHandle, Dictionary<FakeCell, long>, bool)?[HistoryCount];

	private readonly bool[] _isOutsideUnsaved = new bool[HistoryCount];
	private readonly Dictionary<UndoStep, bool> _stepsOfEvents = [];
	private readonly Dictionary<(UndoHistory History, string? Limit), long> _excesses = [];

	// Why steps left during the call, and the last change that each history had to keep at its begin: the one of its steps, which
	// can lie in the other history, and the one that lies in this history.
	private readonly HashSet<(UndoHistory History, UndoDropKind? Kind)> _drops = [];
	private readonly (long OfSteps, long Here)[] _lastChanges = new (long, long)[HistoryCount];

	// Whether a group ended during the call that a limit had taken a part of. The rest leaves then, however new it is.
	private bool _hasEndedBrokenGroup;

	// The done steps that a limit took during the call.
	private readonly HashSet<UndoStep> _taken = [];

	// The step that an undo of each history would have taken at the begin of the call.
	private readonly (UndoStep? Next, UndoNode? Node)[] _nextSteps = new (UndoStep?, UndoNode?)[HistoryCount];
	private readonly List<Task> _pending = [];
	private readonly List<UndoChange[]> _reverted = [];

	// The captures that read their state, each inside the one before it, and what the last one read.
	private readonly HashSet<string> _reading = [];
	private Dictionary<FakeCell, long> _lastRead = [];

	// The calls that other flows make while the call goes on.
	private ScriptedCall? _during;
	private int _momentsUntilDuring;
	private bool _isRunning;
	private bool _isPassing;

	// How far the document was when the first entry of the run of a flow was called.
	private readonly AsyncLocal<StrongBox<int?>?> _start = new();

	private bool _hasQueuedRuns;
	private bool _hasCut;
	private int _entryCount;
	private string? _broken;

	public SessionTestHost(UndoHistoryOptions options, UndoHistoryOptions? otherOptions = null)
	{
		_tracker = new UndoTracker(reportFault: exception => Report($"a fault was contained: {exception.Message}"));
		_tracker.RunCompleted += (_, run) => _hasCut |= run.Result.Outcome == UndoOutcome.Incomplete;
		_histories = [_tracker.CreateHistory("x", options), _tracker.CreateHistory("y", otherOptions ?? options)];
		_saved = [ReadHistory(0), ReadHistory(1)];

		foreach (UndoHistory history in _histories)
			history.StepChanged += (_, args) => Follow(args);
	}

	public FakeCellDocument Document { get; } = new();

	/// <summary>Whether something outside the rules touched the document, after which only the checks of the entries hold.</summary>
	public bool AreEntriesChecking { get; private set; }

	public IReadOnlyList<UndoHistory> Histories => _histories;

	/// <summary>What the last call was told to wait for when it asked for places, or <see langword="null"/>.</summary>
	public UndoStep? Holder { get; private set; }

	/// <summary>How the last call ended a capture, or <see langword="null"/> when it ended none.</summary>
	public FakeCaptureEnd? CaptureEnd { get; private set; }

	/// <summary>The names of the groups, the captures and the reading saves that are open.</summary>
	public IEnumerable<string> InProgress => _held.Keys;

	/// <summary>The names of the groups that opened, while nobody expected it, after a wait.</summary>
	public IEnumerable<string> OpenedUnexpectedly => _waiting.Where(wait => wait.Value.Opened.IsCompletedSuccessfully).Select(wait => wait.Key);

	/// <summary>
	/// Plays the calls, and returns the first property that broke, or <see langword="null"/> when all held.
	/// </summary>
	/// <param name="calls">The calls.</param>
	/// <param name="afterEach">Looks at the histories after each call and at the answer that it had.</param>
	public async Task<string?> PlayAsync(IReadOnlyList<ScriptedCall> calls, Func<ScriptedCall, UndoResult?, Task>? afterEach = null)
	{
		foreach (ScriptedCall call in calls)
		{
			(Holder, CaptureEnd) = (null, null);

			ExpectDuring(call.During);
			UndoResult? result = await MakeAsync(call).ConfigureAwait(false);
			ExpectDuring(null);

			while (TakePending() is { } pending)
				await pending.WaitAsync(TimeSpan.FromSeconds(10.0)).ConfigureAwait(false);

			Check();

			if (afterEach is not null)
				await afterEach(call, result).ConfigureAwait(false);

			if (_broken is not null)
				return _broken;
		}

		await EndAsync().ConfigureAwait(false);
		return _broken;
	}

	/// <summary>Goes on in the flow of a waiting group, whose places the last call set free.</summary>
	public async Task OpenAsync(string slot)
	{
		if (!_waiting.Remove(slot, out WaitingGroup? wait))
			return;

		try
		{
			UndoGroup group = await wait.Opened.WaitAsync(TimeSpan.FromSeconds(10.0)).ConfigureAwait(false);
			_groups[slot] = (group, wait.Flow);

			Hold(slot, wait.Call, group.Author, asks: true);
		}
		catch (TimeoutException)
		{
			Report("a group whose places are free goes on waiting");
		}
	}

	public void Report(string broken)
	{
		lock (_sync)
			_broken ??= broken;
	}

	/// <summary>Makes the calls of other flows for which a moment of the call came.</summary>
	public void Pass(ScriptedMoment moment)
	{
		if (moment is ScriptedMoment.BeforeChange or ScriptedMoment.AfterChange && _start.Value is { } start)
			start.Value ??= Document.LastNumber;

		lock (_sync)
		{
			// The entries of a run that such a call starts tell nothing about how far the first run is.
			if (_isPassing)
				return;

			_isPassing = true;
			_isRunning = true;
		}

		while (TakeDuring(moment) is { } call)
		{
			// A run that the call starts waits for this one, so the world awaits it once this one ended.
			Task made = moment == ScriptedMoment.Read ? OnAnotherThread(() => MakeAsync(call)) : MakeAsync(call);

			lock (_sync)
			{
				_pending.Add(made);
				_hasQueuedRuns |= !made.IsCompleted;
			}
		}

		lock (_sync)
			_isPassing = false;
	}

	/// <summary>
	/// Makes a call on another thread and waits for it, because a call that a capture makes from its own reading is a
	/// part of the capture.
	/// </summary>
	private static T OnAnotherThread<T>(Func<T> call)
	{
		TaskCompletionSource<T> made = new();

		new Thread(() =>
		{
			try
			{
				made.SetResult(call());
			}
			catch (Exception exception)
			{
				made.SetException(exception);
			}
		}).Start();

		return made.Task.GetAwaiter().GetResult();
	}

	/// <summary>
	/// Accepts that an entry wrote over what another flow changed after the first entry of the run was called. The history
	/// cannot refuse the run any more then, so it has to drop every step that would build on the lost change.
	/// </summary>
	/// <param name="writes">The writes of the entry that ran.</param>
	/// <param name="written">The cells that the entry set.</param>
	public void AcceptOverwritten(IReadOnlyList<FakeWrite> writes, IEnumerable<FakeCell> written)
	{
		if (_start.Value?.Value is not { } start)
			return;

		FakeCell[] cells = [.. Document.CellsChangedSince(start, except: writes).Intersect(written)];

		if (cells.Length > 0)
			Document.Accept(cells);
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

		if (!step.Any(change => change.IsCapture) || (isRefusal && step.Where(change => change.Entry is not ScriptedUndoEntry { IsEmpty: true }).MaxBy(change => change.First)?.Entry == entry))
			return;

		foreach (UndoChange change in step)
		{
			foreach (UndoStepList list in change.Lists)
				Document.Accept(FakeCellDocument.CellsOf(Array.IndexOf(_histories, list.History), change.Places));
		}
	}

	private void ExpectDuring(ScriptedCall? call)
	{
		lock (_sync)
		{
			_during = call;
			_momentsUntilDuring = call?.Delay ?? 0;

			_isRunning = false;
		}
	}

	private ScriptedCall? TakeDuring(ScriptedMoment moment)
	{
		lock (_sync)
		{
			// What another flow writes while an entry is halfway can be under its change or over it, which no history can tell. A host that wants
			// more takes the place first, so the calls that write wait for the end of the entry.
			if (_during is not { } call || _momentsUntilDuring-- > 0 || (moment == ScriptedMoment.BeforeChange && call.IsWriting))
				return null;

			_during = call.Next;
			_momentsUntilDuring = call.Next?.Delay ?? 0;

			return call;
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

		// A group opens inside the group that it names, and an undo comes from inside its own one.
		string? inside =
			call.Kind is ScriptedCallKind.BeginGroup or ScriptedCallKind.WaitForGroup ? call.Group
			: call.IsAlternative ? call.Slot
			: null;

		ExecutionContext flow = inside is not null && _groups.TryGetValue(inside, out var group) ? group.Flow : _flow;

		ExecutionContext.Run(flow, _ => made = MakeInFlowAsync(call), state: null);
		return made ?? throw new InvalidOperationException("The call did not start.");
	}

	private async Task<UndoResult?> MakeInFlowAsync(ScriptedCall call)
	{
		UndoHistory history = _histories[call.History];
		_start.Value = new StrongBox<int?>();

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
				_hasCut = true;

				return await RunAsync(call, step: null, token => history.UndoHereOnlyAsync(cut, token)).ConfigureAwait(false);

			case ScriptedCallKind.FollowRefusals when (call.IsAlternative ? history.RedoSteps : history.UndoSteps) is { Count: > 0 } steps:
				await FollowRefusalsAsync(steps[call.StepIndex % steps.Count], call.IsAlternative).ConfigureAwait(false);
				return null;

			case ScriptedCallKind.Discard when history.UndoSteps is { Count: > 0 } steps:
				history.Discard(steps[call.StepIndex % steps.Count], "a discarded step");
				return null;

			case ScriptedCallKind.Save:
				Save(history, call.History);
				return null;

			case ScriptedCallKind.BeginSave when _saves[call.History] is null:
				BeginSave(call, history);
				return null;

			case ScriptedCallKind.CopySave when _saves[call.History] is { IsRead: false } copying:
				_saves[call.History] = copying with { Content = ReadHistory(call.History) };
				return null;

			case ScriptedCallKind.ReadSave when _saves[call.History] is { } read:
				EndReading(call.History, isLate: !call.IsAlternative);
				read.Save.EndReading();

				return null;

			case ScriptedCallKind.EndSave when _saves[call.History] is not null:
				EndSave(call.History, isWritten: !call.IsAlternative);
				return null;

			case ScriptedCallKind.Clear:
				Clear(call, history);
				return null;

			case ScriptedCallKind.ClearOwnEntries when !HasCapture(isSpanning: true):
				AreEntriesChecking = true;
				history.ClearOwnEntries();

				return null;

			case ScriptedCallKind.ChangeOutside when !_isRunning:
				ChangeOutside(history);
				return null;

			case ScriptedCallKind.BeginGroup when call.Slot is { } slot && !_groups.ContainsKey(slot) && !_waiting.ContainsKey(slot):
				BeginGroup(call, history, slot);
				return null;

			case ScriptedCallKind.WaitForGroup when call.Slot is { } slot && !_groups.ContainsKey(slot) && !_waiting.ContainsKey(slot):
				CancellationTokenSource stop = new();
				Task<UndoGroup> opened = history.BeginGroupAsync(slot, call.Places, call.Author, stop.Token);
				_waiting[slot] = new WaitingGroup(opened, stop, call, ExecutionContext.Capture() ?? _flow);

				return null;

			case ScriptedCallKind.StopWaiting when call.Slot is { } slot:
				StopWaiting(slot);
				return null;

			case ScriptedCallKind.CloseGroup when call.Slot is { } slot && _groups.Remove(slot, out var closed):
			case ScriptedCallKind.RevertGroup when call.Slot is { } nested && _groups.TryGetValue(nested, out closed) && closed.Group.IsNested && _groups.Remove(nested):
				LetGo(closed.Group.Content.Description);
				Close(closed.Group);

				return null;

			case ScriptedCallKind.RevertGroup when call.Slot is { } slot && _groups.Remove(slot, out var reverted):
				LetGo(slot);
				_reverted.Add([.. reverted.Group.Content.Changes]);

				UndoResult result = await reverted.Group.RevertAsync().ConfigureAwait(false);
				_hasEndedBrokenGroup |= reverted.Group.Content.Loss is not null;

				return result;

			case ScriptedCallKind.BeginCapture when call.Slot is { } slot && !_captures.ContainsKey(slot) && !_reading.Contains(slot):
				BeginCapture(call, history, slot);
				return null;

			case ScriptedCallKind.CommitCapture when call.Slot is { } slot && _captures.Remove(slot, out var capture):
				LetGo(slot);
				capture.Log.Add(Document.Write(FakeCellDocument.CellsOf(capture.Call.History, capture.Call.Places)));
				CaptureEnd = new FakeCaptureEnd(IsSaidUnchanged: false, IsEqual: false) { Outcome = capture.Handle.Commit() };

				return null;

			case ScriptedCallKind.DropCapture when call.Slot is { } slot && _captures.Remove(slot, out var dropped):
				LetGo(slot);
				GiveUp(call, dropped);

				return null;

			default:
				return null;
		}
	}

	private UndoGroup? FindGroup(string? slot) => slot is not null && _groups.TryGetValue(slot, out var open) ? open.Group : null;

	private string? FindAuthor(ScriptedCall call) =>
		call.Slot is { } slot && _groups.ContainsKey(slot) && _held.TryGetValue(slot, out HeldPlaces? held) ? held.Author : call.Author;

	private void Record(ScriptedCall call)
	{
		UndoGroup? group = FindGroup(call.Slot);
		FakeCell[] cells = CellsOf(call);
		Dictionary<FakeCell, long> before = Document.Read(cells);
		ScriptedUndoEntry entry = new(this, call, Document.Write(cells), before) { Description = NameNextEntry(), StepAuthor = FindAuthor(call) };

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

	private string NameNextEntry() => $"#{Interlocked.Increment(ref _entryCount)}";

	private void Amend(ScriptedCall call, UndoHistory history)
	{
		UndoGroup? group = FindGroup(call.Slot);

		ScriptedUndoEntry? newest = group?.FindCollector()?.Content.Changes.LastOrDefault()?.Entry as ScriptedUndoEntry
			?? (history.ForAuthor(call.Author).NextUndo?.Node?.Changes[^1].Entry as ScriptedUndoEntry);

		if (newest is null)
			return;

		// The change comes first and the history then says whether the entry may cover it, as for a view that goes on typing.
		bool isEmpty = newest.IsEmpty || call.IsEmpty;
		FakeCell[] cells = isEmpty ? [] : FakeCellDocument.CellsOf(call.History, newest.Places);
		Dictionary<FakeCell, long> before = Document.Read(cells);
		FakeWrite write = Document.Write(cells);

		if (history.TryAmendNewest(newest, () => newest.Extend(write), group))
			return;

		ScriptedCall recorded = call with
		{
			Kind = ScriptedCallKind.Record,
			Places = newest.Places,
			MergeKey = null,
			Fault = isEmpty ? ScriptedFault.IsGoneAtUndo : call.Fault,
		};

		ScriptedUndoEntry own = new(this, recorded, write, before)
		{
			Description = NameNextEntry(),
			StepAuthor = FindAuthor(call),
		};

		lock (_sync)
			_entries.Add(own);

		history.Record(own, group);
	}

	private async Task<UndoResult?> RunAsync(ScriptedCall call, UndoStep? step, Func<CancellationToken, ValueTask<UndoResult>> runAsync)
	{
		UndoStep? expected = step?.FindBlockingStep();
		bool isJoint = call.Kind is ScriptedCallKind.UndoOwn or ScriptedCallKind.RedoOwn && step?.Authors.Count > 1;
		bool isFree = _groups.Count == 0 && _captures.Count == 0 && _saves.All(save => save is null) && step?.Node?.IsSpanning == false;
		bool isAlone = !_hasQueuedRuns && !_isRunning && call.During is null;

		UndoResult result = await runAsync(CancellationToken.None).ConfigureAwait(false);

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

	/// <summary>Asks for a step again and again, and runs what each refusal names, as a host does for its user.</summary>
	private async Task FollowRefusalsAsync(UndoStep step, bool redo)
	{
		for (int refusals = 0; ; refusals++)
		{
			UndoResult result = await RunStepAsync(step, redo).ConfigureAwait(false);

			if (result.BlockingStep is not { IsInProgress: false } blocking)
				return;

			result = await RunStepAsync(blocking, redo: blocking.Node?.IsDone == false).ConfigureAwait(false);

			if (_hasQueuedRuns)
				return;

			if (result.BlockingStep is not null)
				Report("what a refusal names was refused for another step");

			// An entry that refuses is no matter of the order.
			if (result.Outcome is not (UndoOutcome.Applied or UndoOutcome.Incomplete))
				return;

			if (refusals > _entries.Count * 2)
			{
				Report("the refusals lead around and never to the step");
				return;
			}
		}
	}

	private static ValueTask<UndoResult> RunStepAsync(UndoStep step, bool redo) => redo ? step.History.RedoAsync(step) : step.History.UndoAsync(step);

	/// <summary>
	/// Forgets the steps, as a host does that closes the document or loads another one, which it can mark as saved.
	/// </summary>
	private void Clear(ScriptedCall call, UndoHistory history)
	{
		if (!call.IsAlternative)
			_ = Document.Write(FakeCellDocument.CellsOf(call.History, UndoPlaces.Everything));

		history.Clear();

		if (call.IsAlternative)
			return;

		_isOutsideUnsaved[call.History] = true;

		if (call.StepIndex % 2 == 0)
			Save(history, call.History);
	}

	private void Save(UndoHistory history, int index)
	{
		_saved[index] = ReadHistory(index);
		_isOutsideUnsaved[index] = false;

		history.MarkSaved();
	}

	private void BeginSave(ScriptedCall call, UndoHistory history)
	{
		bool isBegun = history.TryBeginSave("save", out UndoSaveHandle? save, out UndoStep? holder);
		Holder = holder;

		if (isBegun != save is not null || isBegun != holder is null)
			Report("TryBeginSave gave neither a save nor a holder, or both");

		if (save is null)
			return;

		// The flow stands still in the groups that it is in, whoever opened them, so a save goes past all of them.
		ScriptedCall held = call with { Places = UndoPlaces.Everything, Group = call.IsAlternative ? call.Slot : null };
		Hold($"save {call.History}", held, author: null, asks: true);

		_saves[call.History] = (save, ReadHistory(call.History), IsRead: false);
	}

	/// <summary>
	/// Notes what a save read: the document as it is when the reading ends, or as it was when the save began.
	/// </summary>
	private void EndReading(int history, bool isLate)
	{
		if (_saves[history] is not { IsRead: false } save)
			return;

		_saves[history] = save with { Content = isLate ? ReadHistory(history) : save.Content, IsRead = true };
		LetGo($"save {history}");
	}

	private void EndSave(int history, bool isWritten)
	{
		EndReading(history, isLate: true);

		if (_saves[history] is not { } save)
			return;

		_saves[history] = null;
		_saved[history] = isWritten ? save.Content : null;

		if (isWritten)
		{
			_isOutsideUnsaved[history] = false;
			save.Save.Complete();
		}

		save.Save.Dispose();
	}

	/// <summary>
	/// Whether a step holds a capture, which has no check that could tell that the document changed outside the rules.
	/// </summary>
	private bool HasCapture(bool isSpanning) => _histories
		.SelectMany(history => history.List.Done.Concat(history.List.Undone))
		.Any(node => (node.IsSpanning || !isSpanning) && node.Changes.Any(change => change.IsCapture));

	private void ChangeOutside(UndoHistory history)
	{
		if (_groups.Count > 0 || _captures.Count > 0 || _saves.Any(save => save is not null) || HasCapture(isSpanning: false) || history.NextUndo is not { Node: { } node } step || step.FindBlockingStep() is not null)
			return;

		if (node.Changes.Reverse().FirstOrDefault(change => change.Entry is ScriptedUndoEntry entry && entry.TryTakeBackOutside()) is not { } gone)
			return;

		foreach (UndoStepList list in gone.Lists)
			_isOutsideUnsaved[Array.IndexOf(_histories, list.History)] = true;

		AreEntriesChecking = true;
	}

	private void BeginGroup(ScriptedCall call, UndoHistory history, string slot)
	{
		UndoGroup? group = null;

		if (call.IsAlternative)
		{
			bool isOpen = history.TryBeginGroup(slot, call.Places, out group, out UndoStep? holder, call.Author);
			Holder = holder;

			if (isOpen != group is not null || isOpen != holder is null)
				Report("TryBeginGroup gave neither a group nor a holder, or both");
		}
		else
			group = _tracker.BeginGroup(slot, call.Author);

		if (group is null)
			return;

		// A call that names nobody works for the author of the group around it.
		string? author = call.Author ?? (call.Group is { } outer ? _held.GetValueOrDefault(outer)?.Author : null);

		Hold(slot, call, author, asks: call.IsAlternative);
		_groups[slot] = (group, ExecutionContext.Capture() ?? _flow);
	}

	private void StopWaiting(string slot)
	{
		if (!_waiting.Remove(slot, out WaitingGroup? wait))
			return;

		wait.Stop.Cancel();
		wait.Stop.Dispose();
	}

	private void Close(UndoGroup group)
	{
		foreach (UndoChange change in group.Content.Changes)
		{
			foreach (UndoStepList list in change.Lists)
			{
				int history = Array.IndexOf(_histories, list.History);
				(long ofSteps, long here) = _lastChanges[history];
				_lastChanges[history] = (Math.Max(ofSteps, group.Content.Changes.Max(other => other.Last)), Math.Max(here, change.Last));
			}
		}

		_hasEndedBrokenGroup |= group.Content.Loss is not null;
		group.Dispose();
	}

	/// <summary>Notes the places that a group or a capture took, and checks that nothing else holds one of them.</summary>
	private void Hold(string slot, ScriptedCall call, string? author, bool asks, Dictionary<string, HeldPlaces>? heldBefore = null)
	{
		heldBefore ??= _held;

		HeldPlaces? outer = call.Group is { } group ? heldBefore.GetValueOrDefault(group) : null;
		UndoPlaces? places = asks || call.Kind == ScriptedCallKind.BeginCapture ? call.Places : null;
		HeldPlaces held = new(call.History, places, author, outer) { IsSave = call.Kind == ScriptedCallKind.BeginSave };

		if (asks && heldBefore.Values.Any(other => other.Overlaps(held) && !held.IsInside(other)))
			Report("a place was given away while something else held it");

		_held[slot] = held;
	}

	private void LetGo(string slot) => _held.Remove(slot);

	private void BeginCapture(ScriptedCall call, UndoHistory history, string slot)
	{
		FakeCell[] cells = FakeCellDocument.CellsOf(call.History, call.Places);
		List<FakeWrite> log = [];
		bool isRecorded = false;

		UndoCaptureRequest<long[]> request = new()
		{
			Description = slot,
			Author = call.Author,
			Places = call.Places,
			Group = FindGroup(call.Group),
			Comparer = EqualityComparer<long[]>.Create((left, right) => left.AsSpan().SequenceEqual(right)),
			CaptureState = () => ReadSlowly(cells),

			// The history asks for the size of a change that it takes in, and only of such a one.
			EstimateBytes = _ =>
			{
				isRecorded = true;
				return 0;
			},

			ApplyState = state =>
			{
				Pass(ScriptedMoment.BeforeChange);
				Document.Restore(cells.Zip(state).ToDictionary(cell => cell.First, cell => cell.Second));

				log.ForEach(write => write.IsDone = !write.IsDone);

				AcceptOverwritten(log, cells);
				Pass(ScriptedMoment.AfterChange);
			},

			CheckState = _ =>
			{
				Pass(ScriptedMoment.Check);
				return UndoReadiness.Ready;
			},
		};

		// What others take or let go while the capture reads comes after it.
		Dictionary<string, HeldPlaces> heldBefore = new(_held);
		UndoCaptureHandle<long[]>? handle;

		_ = _reading.Add(slot);

		if (call.IsAlternative)
		{
			bool isOpen = history.TryBeginCapture(request, out handle, out UndoStep? holder);
			Holder = holder;

			if (isOpen != handle is not null || isOpen != holder is null)
				Report("TryBeginCapture gave neither a capture nor a holder, or both");
		}
		else
			handle = history.BeginCapture(request);

		_ = _reading.Remove(slot);

		if (handle is null)
			return;

		// The host knows the state from before its change as the capture read it.
		Dictionary<FakeCell, long> before = _lastRead;

		// A capture belongs to the group that it commits into, whoever makes it.
		Hold(slot, call, request.Group is { } group ? group.Author : call.Author, asks: call.IsAlternative, heldBefore);
		_captures[slot] = new OpenCaptureState(handle, call, cells, log, before, () => isRecorded);

		// A drag changes the document all the time and not only when it ends.
		if (call.StepIndex % 2 == 0)
			log.Add(Document.Write(cells));
	}

	/// <summary>Reads cells one after the other, while other flows go on.</summary>
	private long[] ReadSlowly(FakeCell[] cells)
	{
		// What an undo or a redo reads belongs to its turn, and nothing knows an order inside that one.
		if (_tracker.RunningEntry is not null)
			return [.. cells.Select(cell => Document[cell])];

		Dictionary<FakeCell, long> read = [];

		foreach (FakeCell cell in cells)
		{
			Pass(ScriptedMoment.Read);
			read[cell] = Document[cell];
		}

		Pass(ScriptedMoment.Read);

		_lastRead = read;
		return [.. read.Values];
	}

	/// <summary>
	/// Ends a capture as a host does that puts the old state back without a look at what others changed meanwhile, or
	/// as one that an exception ended in the middle. A host that changed nothing says so.
	/// </summary>
	private void GiveUp(ScriptedCall call, OpenCaptureState capture)
	{
		if (capture.Log.Count == 0 && !call.IsAlternative)
		{
			capture.Handle.EndUnchanged();
			CaptureEnd = new FakeCaptureEnd(IsSaidUnchanged: true, IsEqual: true);

			return;
		}

		if (!call.IsAlternative)
		{
			Document.Restore(capture.Before);

			capture.Log.ForEach(write => write.IsDone = false);
			capture.Log.Clear();

			// What others changed meanwhile is gone there, so the state that the host put back is a change as well.
			if (Document.FindDifferences(capture.Before.Keys) is { Length: > 0 } cells)
				capture.Log.Add(Document.Accept(cells));
		}

		CaptureEnd = new FakeCaptureEnd(IsSaidUnchanged: false, IsEqual: capture.Before.All(cell => Document[cell.Key] == cell.Value));
		capture.Handle.Dispose();

		// A capture that is open around this one covers what this one leaves without a step.
		if (!capture.IsRecorded && _captures.Values.FirstOrDefault(around => capture.Log.TrueForAll(around.Covers)) is { } outer)
			outer.Log.AddRange(capture.Log);
	}

	private void Check()
	{
		if (Document.FindDifferences(FakeCellDocument.AllCells) is [var cell, ..])
			Report($"{cell.Name} of {"xy"[cell.History]} is not what the done changes leave");

		for (int index = 0; index < HistoryCount; index++)
		{
			// A history learns what an open capture changed only when the capture ends.
			bool isChanging = _isOutsideUnsaved[index] || _captures.Values.Any(capture => capture.Call.History == index && capture.Log.Count > 0);

			if (!_histories[index].IsDirty && !isChanging && (_saved[index] is not { } saved || !ReadHistory(index).SequenceEqual(saved)))
				Report($"{"xy"[index]} reports no unsaved changes and does not show what was saved");

			CheckLimits(_histories[index]);
			CheckNextStep(index);
			CheckLastChange(index);
		}

		_drops.Clear();
		_taken.Clear();
		_hasEndedBrokenGroup = false;
		CheckEntries();

		if (_hasQueuedRuns)
			return;

		HashSet<(UndoStep Step, bool IsDone)> listed = [.. _histories.SelectMany(history => history.UndoSteps.Select(step => (step, true)).Concat(history.RedoSteps.Select(step => (step, false))))];

		foreach ((UndoStep step, _) in listed)
		{
			CheckAuthors(step);

			if (step.FindBlockingStep() is { IsInProgress: false } first && first.FindBlockingStep() is not null)
				Report("a step waits for another one that cannot run either");
		}

		if (_histories.SelectMany(history => history.List.Done.Concat(history.List.Undone)).Any(node => !node.Lists.Any(list => list.KeepsSteps)))
			Report("a list holds a step that no history shows");

		if (listed.Any(step => !step.IsDone && step.Step.IsPermanentlyRefused))
			Report("a redo can never run");

		if (_histories.Any(history => history.List.KeepsSteps && (history.UndoSteps.Count != history.List.Done.Count || history.RedoSteps.Count != history.List.Undone.Count)))
			Report("a history holds a step that it does not show");

		if (!listed.SetEquals(_stepsOfEvents.Select(step => (step.Key, step.Value))))
			Report("the events of the steps and the lists do not agree");
	}

	private void CheckLimits(UndoHistory history)
	{
		UndoHistoryOptions options = history.List.Options;
		IReadOnlyList<UndoNode> done = history.List.Done;

		foreach (string? author in done.SelectMany(node => node.Authors).Distinct().Where(_ => options.MaxDepth > 0))
		{
			UndoNode[] own = [.. done.Where(node => node.Authors.Contains(author))];

			if (IsBeyond(history, $"depth of {author}", own.Length, options.MaxDepth, own[0], [own[^1], done[^1], history.NextUndo?.Node, history.ForAuthor(author).NextUndo?.Node]))
				Report("an author has more steps than the depth allows");
		}

		// A history without depth shows none of the steps that it shares with the other one, whose limits count them.
		if (options.MaxDepth == 0)
			return;

		long bytes = history.UndoSteps.Concat(history.RedoSteps).Sum(step => step.Node?.Changes.Sum(change => change.Entry.EstimatedBytes) ?? 0);

		if (bytes != history.List.Bytes)
			Report("the history counts other bytes than its steps hold");

		UndoNode[] all = [.. done.Concat(history.List.Undone).OrderBy(node => node.Last)];

		if (all.Length > 0 && IsBeyond(history, "budget", bytes, options.MaxEstimatedBytes ?? long.MaxValue, all[0], [.. done.TakeLast(1), all[^1], history.NextUndo?.Node]))
			Report("the history holds more bytes than its budget allows");
	}

	private void CheckLastChange(int index)
	{
		UndoStepList list = _histories[index].List;

		UndoNode[] steps = [.. list.Done, .. list.Undone];
		long last = steps.Select(node => node.Last).DefaultIfEmpty().Max();
		long lastHere = steps.SelectMany(node => node.Changes).Where(change => change.IsOn(list)).Select(change => change.Last).DefaultIfEmpty().Max();

		// A step can owe its last change to the other history. Once a run cuts that change off, the rest is as old as its own.
		bool isNewestGone = last < _lastChanges[index].OfSteps && lastHere < _lastChanges[index].Here;

		// A step of both histories leaves them together, so the limit of one can take the last step of the other.
		if (!_hasEndedBrokenGroup && list.KeepsSteps && isNewestGone && _drops.SetEquals([(_histories[index], UndoDropKind.LimitReached)]))
			Report("a limit took the step with the last change");

		_lastChanges[index] = (last, lastHere);
	}

	private void CheckNextStep(int index)
	{
		UndoHistory history = _histories[index];
		(UndoStep? next, UndoNode? node) = _nextSteps[index];

		if (!_hasEndedBrokenGroup && node is not null && next is not null && _taken.Contains(next) && _drops.SetEquals([(history, UndoDropKind.LimitReached)]))
		{
			// The call can have made a step that an undo takes before that one, or taken back what lay over such a step. A call
			// with others inside can have done both, and the limit counted the new step before it was undone.
			IEnumerable<UndoNode> newAndUndone = history.List.Undone.Where(step => step.First > _lastChanges[index].OfSteps);
			UndoNode[] steps = [.. history.List.Done.Concat(newAndUndone).Append(node).OrderByDescending(step => step.Last)];

			if (steps.First(step => !steps.Any(other => other != step && other.LiesOver(step))) == node)
				Report("a limit took the step that an undo takes next");
		}

		_nextSteps[index] = (history.NextUndo, history.NextUndo?.Node);
	}

	/// <summary>
	/// Whether a history holds more than a limit allows although the oldest step could leave. A history that was above the
	/// limit for a reason can stay there until the next record, and it does not grow meanwhile.
	/// </summary>
	private bool IsBeyond(UndoHistory history, string limit, long size, long allowed, UndoNode oldest, UndoNode?[] newest)
	{
		long before = _excesses.GetValueOrDefault((history, limit), allowed);
		_excesses[(history, limit)] = size;

		return size > allowed && size > before && !newest.OfType<UndoNode>().Any(LeavingWith(oldest).Contains);
	}

	/// <summary>
	/// Finds what leaves with a step: the done steps and the open groups with a change under a done one, and the undone steps
	/// over an undone one.
	/// </summary>
	private HashSet<UndoNode> LeavingWith(UndoNode node)
	{
		HashSet<UndoNode> leaving = [node];
		Queue<UndoNode> queue = new([node]);
		UndoNode[] open = [.. _groups.Values.Select(group => group.Group.Content).Where(content => content.Changes.Count > 0).Select(content => content.ToNode())];

		while (queue.TryDequeue(out UndoNode? next))
		{
			IEnumerable<UndoNode> others = next.IsDone
				? next.Lists.SelectMany(list => list.Done).Concat(open).Where(next.LiesOver)
				: next.Lists.SelectMany(list => list.Undone.Where(other => other.LiesOver(next, list)));

			foreach (UndoNode other in others.Where(leaving.Add).ToArray())
				queue.Enqueue(other);
		}

		return leaving;
	}

	/// <summary>Compares the authors of a step with those that the world noted when they made the changes of it.</summary>
	private void CheckAuthors(UndoStep step)
	{
		ScriptedUndoEntry[] entries = [.. step.Node?.Changes.Select(change => change.Entry).OfType<ScriptedUndoEntry>() ?? []];

		if (entries.Select(entry => entry.StepAuthor).Except(step.Authors).Any())
			Report($"{step.Description} does not name everybody who made it");

		// What is left of a step that was cut, or that lost an entry, is still the work of everybody who made the whole.
		if (!_hasCut && entries.Length == step.Node?.Changes.Count && step.Authors.Except(entries.Select(entry => entry.StepAuthor)).Any())
			Report($"{step.Description} names somebody who made nothing of it");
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
		foreach (string slot in _waiting.Keys.ToArray())
			StopWaiting(slot);

		foreach (string slot in _groups.Keys.ToArray())
		{
			_ = _groups.Remove(slot, out (UndoGroup Group, ExecutionContext) open);
			Close(open.Group);

			// A limit counts the steps that are there when the group ends, and not those of the groups that end after it.
			Check();
		}

		for (int index = 0; index < HistoryCount; index++)
			EndSave(index, isWritten: false);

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
		for (int round = 0; _broken is null; round++)
		{
			// Each round runs or drops a step of a history, so a session never needs as many rounds as this.
			if (round == MaxRounds)
				Report(redo ? "the redo of everything goes round in a circle" : "the undo of everything goes round in a circle");

			UndoHistory[] waiting = [.. _histories.Where(history => redo ? history.CanRedo : history.CanUndo)];

			if (waiting.Length == 0)
				return;

			bool isStuck = true;

			foreach (UndoHistory history in waiting)
			{
				UndoResult result = redo ? await history.RedoAsync().ConfigureAwait(false) : await history.UndoAsync().ConfigureAwait(false);
				Check();

				if (result.BlockingStep is { } blocking)
				{
					result = await RunStepAsync(blocking, redo: blocking.Node?.IsDone == false).ConfigureAwait(false);
					Check();
				}

				isStuck &= result.BlockingStep is not null;

				// An entry that refuses keeps its step, so the host drops it, or gives the redo up.
				if (result.Outcome != UndoOutcome.Refused || result.BlockingStep is not null)
					continue;

				if (result.Step is not { } refused)
					continue;

				if (redo)
					refused.History.Clear();
				else
					refused.History.Discard(refused, "a refused step");

				Check();
			}

			if (isStuck)
				Report(redo ? "nobody can redo any more" : "nobody can undo any more");
		}
	}

	private void Follow(StepChangedEventArgs args)
	{
		if (args.Kind == UndoStepChangeKind.Dropped)
			_ = _drops.Add((args.Step.History, args.DropKind));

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

		if (args.DropKind == UndoDropKind.LimitReached && wasDone)
			_ = _taken.Add(args.Step);

		if (args.Kind is UndoStepChangeKind.Joined or UndoStepChangeKind.Dropped)
			_ = _stepsOfEvents.Remove(args.Step);
		else
			_stepsOfEvents[args.Step] = args.Kind != UndoStepChangeKind.Undone;
	}

	private Dictionary<FakeCell, long> ReadHistory(int index) => Document.Read(FakeCellDocument.CellsOf(index, UndoPlaces.Everything));

	private static FakeCell[] CellsOf(ScriptedCall call)
	{
		if (call.IsEmpty)
			return [];

		FakeCell[] cells = FakeCellDocument.CellsOf(call.History, call.Places);
		return call.Kind == ScriptedCallKind.RecordSpanning ? [.. cells, .. FakeCellDocument.CellsOf(1 - call.History, call.Places)] : cells;
	}

	/// <summary>A capture of the session that did not end yet.</summary>
	/// <param name="Handle">What ends it.</param>
	/// <param name="Call">The call that began it.</param>
	/// <param name="Cells">The cells whose state it holds.</param>
	/// <param name="Log">What it wrote until now.</param>
	/// <param name="Before">The state that it read at its begin.</param>
	/// <param name="AskWhetherRecorded">Tells whether the history took the change in at the end.</param>
	private sealed record OpenCaptureState(
		UndoCaptureHandle<long[]> Handle,
		ScriptedCall Call,
		FakeCell[] Cells,
		List<FakeWrite> Log,
		Dictionary<FakeCell, long> Before,
		Func<bool> AskWhetherRecorded
	)
	{
		public bool IsRecorded => AskWhetherRecorded();

		public bool Covers(FakeWrite write) => write.Cells.All(Cells.Contains);
	}

	/// <summary>A group that waits for its places.</summary>
	/// <param name="Opened">Ends when the group opens.</param>
	/// <param name="Stop">Ends the wait.</param>
	/// <param name="Call">The call that asked for the group.</param>
	/// <param name="Flow">The flow that the group belongs to.</param>
	private sealed record WaitingGroup(Task<UndoGroup> Opened, CancellationTokenSource Stop, ScriptedCall Call, ExecutionContext Flow);

	/// <summary>The places that a group or a capture asked for.</summary>
	/// <param name="History">The index of the history.</param>
	/// <param name="Places">The places, or <see langword="null"/> for a group that named none.</param>
	/// <param name="Author">Who makes the change.</param>
	/// <param name="Outer">The group that the change is inside of.</param>
	private sealed record HeldPlaces(int History, UndoPlaces? Places, string? Author, HeldPlaces? Outer)
	{
		public bool IsSave { get; init; }

		public bool Overlaps(HeldPlaces other) =>
			History == other.History && Places is { } places && other.Places is { } others && places.Overlaps(others);

		/// <summary>Whether a save, or a change of the same author, came from inside a group.</summary>
		public bool IsInside(HeldPlaces group)
		{
			HeldPlaces? around = Outer;

			while (around is not null && !ReferenceEquals(around, group))
				around = around.Outer;

			return around is not null && (IsSave || group.Author == Author);
		}
	}
}

/// <summary>How a host ended a capture, as far as only the host can know it.</summary>
/// <param name="IsSaidUnchanged">Whether the host said that it changed nothing.</param>
/// <param name="IsEqual">Whether the state at the end is the one that the capture read at its begin.</param>
internal sealed record FakeCaptureEnd(bool IsSaidUnchanged, bool IsEqual)
{
	/// <summary>What the capture answered, or <see langword="null"/> when its end gives no answer.</summary>
	public UndoCaptureOutcome? Outcome { get; init; }
}
