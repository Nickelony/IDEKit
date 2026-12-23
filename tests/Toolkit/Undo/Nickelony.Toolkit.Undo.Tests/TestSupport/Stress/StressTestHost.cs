using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Lets threads, async flows and two dispatchers work on four histories at once, and checks what holds whatever order they
/// come in.
/// </summary>
/// <remarks>
/// <para>
/// Each worker takes the places before it changes them, as the guide asks of a host whose authors work at the same time. A
/// change that meets a state it does not know is therefore a defect of the history. Entries, handlers and disposals fail,
/// refuse and call the histories back at random.
/// </para>
/// <para>
/// Three phases follow one another. After each one everything has ended, so the lists, the disposals, the events, the saved
/// points and the places must agree, and everything can be undone and redone.
/// </para>
/// </remarks>
internal sealed class StressTestHost : IDisposable
{
	private const int PhaseCount = 3;
	private const int CallCount = 25;

	// Entries call into the last history from inside their run, so no spanning step touches it.
	private const int InnerHistory = FakeStressDocument.HistoryCount - 1;

	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(60);

	private readonly DedicatedThreadDispatcher _dispatcher = new();
	private readonly DedicatedThreadDispatcher _otherDispatcher = new();

	private readonly ConcurrentBag<FakeStressUndoEntry> _entries = [];
	private readonly ConcurrentQueue<Task> _tails = [];
	private readonly ConcurrentQueue<string> _broken = [];

	// How often each step was recorded more than it left, and undone more than redone, because the events of two threads can come in any order.
	private readonly Dictionary<UndoStep, (int Listed, int Undone)>[] _stepsOfEvents = [[], [], [], []];

	// A flow that holds places may change them again, so what a handler starts inside it leaves the flow.
	private readonly AsyncLocal<bool> _holdsPlaces = new();

	private readonly UndoGroup _closedGroup;

	private int _random;
	private int _name;
	private int _callCount;
	private int _completedCount;

	public StressTestHost(int seed)
	{
		_random = seed * 7919;

		Tracker = new UndoTracker(reportFault: exception => Expect(exception is DeliberateException, exception.ToString()));

		Tracker.RunCompleted += (_, _) =>
		{
			_ = Interlocked.Increment(ref _completedCount);
			FailAtTimes(one: 50, "RunCompleted");
		};

		_closedGroup = Tracker.BeginGroup("closed");
		_closedGroup.Dispose();

		Histories =
		[
			.. Enumerable.Range(0, FakeStressDocument.HistoryCount).Select(index => Tracker.CreateHistory(
				$"history {index}",
				new UndoHistoryOptions
				{
					MaxDepth = 6 + index,
					MaxEstimatedBytes = index == 2 ? 150 : null,
					Dispatcher = index == 1 ? _dispatcher : null,
				}
			)),
		];

		for (int index = 0; index < Histories.Length; index++)
		{
			Dictionary<UndoStep, (int, int)> steps = _stepsOfEvents[index];

			Histories[index].StepChanged += (_, args) => Follow(steps, args);

			Histories[index].Changed += (_, _) =>
			{
				CallFromHandler(one: 60);
				FailAtTimes(one: 60, "Changed");
			};
		}
	}

	public UndoTracker Tracker { get; }

	public UndoHistory[] Histories { get; }

	public FakeStressDocument Document { get; } = new();

	/// <summary>Whether nothing goes wrong on purpose, as in the part of a phase that checks what the workers left.</summary>
	public bool IsCalm { get; private set; }

	/// <summary>Plays all phases, and returns what broke.</summary>
	public async Task<IReadOnlyCollection<string>> PlayAsync()
	{
		for (int phase = 0; phase < PhaseCount && _broken.IsEmpty; phase++)
		{
			IsCalm = false;

			await Task.WhenAll(Enumerable.Range(0, 8).Select(StartWorker)).WaitAsync(s_timeout);

			// The checks change the histories as well, so from here on no handler starts another call.
			IsCalm = true;

			await SettleAsync();
			await UndoAndRedoAllAsync().WaitAsync(s_timeout);
			await SettleAsync();
		}

		return _broken;
	}

	public void Dispose()
	{
		_dispatcher.Dispose();
		_otherDispatcher.Dispose();
	}

	// ---- What the entries need.

	public void Expect(bool holds, string broken)
	{
		if (!holds)
			_broken.Enqueue(broken);
	}

	public bool Happens(int one) => CreateRandom().Next(one) == 0;

	public void FailAtTimes(int one, string where)
	{
		if (!IsCalm && Happens(one))
			throw new DeliberateException(where);
	}

	/// <summary>Starts an undo from a handler or a disposal, which the history must not wait for.</summary>
	public void CallFromHandler(int one)
	{
		if (IsCalm || !Happens(one))
			return;

		UndoHistory history = Histories[CreateRandom().Next(Histories.Length)];

		if (!_holdsPlaces.Value)
		{
			_tails.Enqueue(Task.Run(() => CallAsync(() => history.UndoAsync())));
			return;
		}

		using (ExecutionContext.SuppressFlow())
			_tails.Enqueue(Task.Run(() => CallAsync(() => history.UndoAsync())));
	}

	/// <summary>Lets an entry call its own history, which refuses, and at times another one, which runs.</summary>
	public async ValueTask CallFromEntryAsync(int history)
	{
		if (IsCalm || !Happens(one: 15))
			return;

		UndoResult own = await CallAsync(() => Histories[history].UndoAsync());
		Expect(own.Outcome == UndoOutcome.Refused, $"An undo inside a run of its history answers {own.Outcome}.");

		if (history != InnerHistory)
			_ = await CallAsync(() => Histories[InnerHistory].UndoAsync());

		CallFromHandler(one: 2);
	}

	// ---- What the workers do.

	private Task StartWorker(int index)
	{
		TaskCompletionSource ended = new(TaskCreationOptions.RunContinuationsAsynchronously);

		if (index < 4)
			new Thread(() => RunAsync().GetAwaiter().GetResult()) { IsBackground = true }.Start();
		else if (index < 7)
			_ = Task.Run(RunAsync);
		else
			_otherDispatcher.Post(() => _ = RunAsync());

		return ended.Task;

		async Task RunAsync()
		{
			try
			{
				await WorkAsync(author: index % 4 == 3 ? null : $"author {index}");
				ended.SetResult();
			}
			catch (Exception exception)
			{
				ended.SetException(exception);
			}
		}
	}

	private async Task WorkAsync(string? author)
	{
		for (int call = 0; call < CallCount; call++)
		{
			Random random = CreateRandom();
			UndoHistory history = Histories[random.Next(Histories.Length)];

			await (random.Next(100) switch
			{
				< 8 => RecordPlainAsync(random, author),
				< 45 => RecordGroupAsync(random, author),
				< 60 => CaptureAsync(random, author),
				< 88 => UndoOrRedoAsync(random, author),
				< 92 => SaveAsync(random),
				< 95 => RecordBarrierAsync(random),
				< 97 => RunAsync(() => DiscardAny(random, history)),
				< 98 => RunAsync(history.Clear),
				< 99 => RunAsync(Tracker.Clear),
				_ => Task.Delay(1),
			});
		}

		static Task RunAsync(Action action)
		{
			action();
			return Task.CompletedTask;
		}
	}

	private static void DiscardAny(Random random, UndoHistory history)
	{
		if (history.UndoSteps is { Count: > 0 } steps)
			history.Discard(steps[random.Next(steps.Count)], "a reload");
	}

	/// <summary>Records steps of their own, which merge, while a group of the flow holds the place.</summary>
	private async Task RecordPlainAsync(Random random, string? author)
	{
		_holdsPlaces.Value = true;

		int history = random.Next(Histories.Length);
		int cell = random.Next(FakeStressDocument.CellCount);
		string name = CreateName("typing");

		UndoGroup? holder;

		if (random.Next(2) == 0)
			holder = await Histories[history].BeginGroupAsync(name, PlaceOf(cell), author);
		else if (!Histories[history].TryBeginGroup(name, PlaceOf(cell), out holder, out _, author))
			return;

		using (holder)
		{
			for (int count = random.Next(4); count >= 0; count--)
			{
				// A group that was closed keeps the record out of the one that holds the place.
				Histories[history].Record(CreateEntry(name, author, [Document.Write(history, cell)]), _closedGroup);

				if (Happens(one: 3))
					await Task.Yield();
			}
		}
	}

	private async Task RecordGroupAsync(Random random, string? author)
	{
		_holdsPlaces.Value = true;

		string name = CreateName("batch");
		List<(int History, int[] Cells)> held = [];
		List<UndoGroup> groups = [];

		foreach (int history in ChooseHistories(random))
		{
			int[] cells = [.. Enumerable.Range(0, FakeStressDocument.CellCount).OrderBy(_ => random.Next()).Take(random.Next(12) == 0 ? FakeStressDocument.CellCount : 1 + random.Next(2))];
			UndoPlaces places = cells.Length == FakeStressDocument.CellCount ? UndoPlaces.Everything : UndoPlaces.Union([.. cells.Select(PlaceOf)]);

			if (random.Next(3) == 0)
			{
				// Two workers can wait for each other here, so the wait has an end.
				using CancellationTokenSource source = new(TimeSpan.FromMilliseconds(random.Next(4)));

				try
				{
					groups.Add(await Histories[history].BeginGroupAsync(name, places, author, source.Token));
				}
				catch (OperationCanceledException)
				{
					continue;
				}
			}
			else if (Histories[history].TryBeginGroup(name, places, out UndoGroup? group, out UndoStep? holder, author))
				groups.Add(group);
			else
			{
				Expect(holder is not null, "A refused group names no holder.");
				continue;
			}

			held.Add((history, cells));
		}

		if (groups is not [UndoGroup outer, ..])
			return;

		bool isNamed = random.Next(2) == 0;

		// Another author starts inside the group, as work does that a command of a person starts, and waits for a place that the group can hold.
		Task started = random.Next(4) == 0 ? Task.Run(() => RecordPlainAsync(CreateRandom(), "started")) : Task.CompletedTask;

		foreach ((int history, int[] cells) in held)
			await RecordCellsAsync(random, author, name, history, cells, isNamed ? outer : null);

		if (held.Count > 1 && random.Next(3) == 0)
		{
			FakeStressWrite[] writes = [.. held.Select(part => Document.Write(part.History, part.Cells[0]))];
			Tracker.RecordSpanning(CreateEntry(name, author, writes), [.. held.Select(part => Histories[part.History])], outer);
		}

		if (random.Next(3) == 0)
		{
			using CancellationTokenSource source = new();

			if (random.Next(6) == 0)
				await source.CancelAsync();

			_ = await outer.RevertAsync(source.Token);
		}
		else if (random.Next(7) == 0)
			await Task.Run(outer.Dispose);

		foreach (UndoGroup group in random.Next(2) == 0 ? groups : Enumerable.Reverse(groups))
			group.Dispose();

		await started;
	}

	private async Task RecordCellsAsync(Random random, string? author, string name, int history, int[] cells, UndoGroup? group)
	{
		FakeStressUndoEntry? last = null;

		foreach (int cell in cells)
		{
			for (int count = random.Next(3); count >= 0; count--)
			{
				FakeStressWrite write = Document.Write(history, cell);

				if (random.Next(3) == 0 && last is { } amended && amended.TryExtend(write, extend => Histories[history].TryAmendNewest(amended, extend, group)))
					continue;

				FakeStressUndoEntry entry = CreateEntry(name, author, [write]);

				if (group is null)
					Histories[history].Record(entry);
				else
					await Task.Run(() => Histories[history].Record(entry, group));

				last = entry;
			}
		}
	}

	private async Task CaptureAsync(Random random, string? author)
	{
		int history = random.Next(Histories.Length);
		int cell = random.Next(FakeStressDocument.CellCount);

		UndoCaptureRequest<int> request = new()
		{
			Description = CreateName("drag"),
			Author = author,
			Places = PlaceOf(cell),
			MergeKey = random.Next(3) == 0 ? null : (author, cell),
			CaptureState = () => Document[history, cell],

			ApplyState = value =>
			{
				int now = Document[history, cell];
				Expect(Document.IsBefore(value, now) || Document.IsBefore(now, value), "A capture brings back a state of another line of changes.");
				Document.Set(history, cell, value);
			},
		};

		if (!Histories[history].TryBeginCapture(request, out UndoCaptureHandle<int>? capture, out _))
			return;

		using (capture)
		{
			int start = Document[history, cell];

			for (int count = 0; count < 2; count++)
			{
				_ = Document.Write(history, cell);

				if (Happens(one: 4))
					await Task.Yield();
			}

			if (random.Next(6) == 0)
				Document.Set(history, cell, start);
			else if (random.Next(6) == 0)
				return;
			else if (random.Next(4) == 0)
				_ = await Task.Run(capture.Commit);
			else
				_ = capture.Commit();
		}
	}

	private async Task UndoOrRedoAsync(Random random, string? author)
	{
		UndoHistory history = Histories[random.Next(Histories.Length)];
		UndoAuthorHistory own = history.ForAuthor(author);
		bool isRedo = random.Next(5) < 2;

		using CancellationTokenSource source = new();

		if (random.Next(10) == 0)
			await source.CancelAsync();
		else if (random.Next(10) == 0)
			source.CancelAfter(1);

		IReadOnlyList<UndoStep> steps = isRedo ? history.RedoSteps : history.UndoSteps;
		UndoStep? step = steps.Count > 0 ? steps[random.Next(steps.Count)] : null;

		switch (random.Next(6))
		{
			case < 2:
				_ = await CallAsync(() => isRedo ? history.RedoAsync(source.Token) : history.UndoAsync(source.Token));
				break;

			case < 4:
				UndoResult result = await CallAsync(() => isRedo ? own.RedoAsync(source.Token) : own.UndoAsync(source.Token));

				Expect(
					result.Outcome != UndoOutcome.Applied || result.Step is { Authors: [var only] } && only == author,
					"An undo of one author ran a step of another one."
				);

				break;

			case 4 when step is not null:
				_ = step.FindBlockingStep();
				_ = await CallAsync(() => isRedo ? history.RedoAsync(step, source.Token) : history.UndoAsync(step, source.Token));

				break;

			case 5 when !isRedo && step is { Node.IsSpanning: true }:
				_ = await CallAsync(() => history.UndoHereOnlyAsync(step, source.Token));
				break;
		}
	}

	private async Task SaveAsync(Random random)
	{
		_holdsPlaces.Value = true;
		int history = random.Next(Histories.Length);

		if (!Histories[history].TryBeginSave("save", out UndoSaveHandle? save, out _))
			return;

		using (save)
		{
			Document.Save(history);
			await Task.Yield();

			save.EndReading();
			await Task.Yield();

			// A save that fails loses the saved point, so nothing asks then what the file holds.
			if (random.Next(4) > 0)
				save.Complete();
		}
	}

	private async Task RecordBarrierAsync(Random random)
	{
		_holdsPlaces.Value = true;

		int history = random.Next(Histories.Length);
		int cell = random.Next(FakeStressDocument.CellCount);
		UndoPlaces places = random.Next(4) == 0 ? UndoPlaces.Everything : PlaceOf(cell);

		if (!Histories[history].TryBeginGroup("barrier", places, out UndoGroup? holder, out _))
			return;

		using (holder)
		{
			_ = Document.Write(history, cell);
			await Task.Yield();
			Histories[history].RecordBarrier("a permanent delete", places);
		}
	}

	// ---- What holds once everything ended.

	private async Task SettleAsync()
	{
		// A disposal that a dispatcher runs late can start another undo, so both are drained until neither has anything left.
		for (int quietCount = 0; quietCount < 3; quietCount++)
		{
			while (_tails.TryDequeue(out Task? tail))
			{
				await tail.WaitAsync(s_timeout);
				quietCount = 0;
			}

			await _dispatcher.InvokeAsync(() => { });
			await _otherDispatcher.InvokeAsync(() => { });
		}

		Expect(_callCount == _completedCount, $"{_callCount} calls raised RunCompleted {_completedCount} times.");

		HashSet<IUndoEntry> listed = [];

		for (int index = 0; index < Histories.Length; index++)
		{
			UndoHistory history = Histories[index];

			CheckIsFree(history);
			CheckIsSaved(index);

			foreach (UndoStep step in history.UndoSteps.Concat(history.RedoSteps))
				listed.UnionWith(step.Node?.Changes.Select(change => change.Entry) ?? []);

			CheckEvents(_stepsOfEvents[index], history);
		}

		foreach (FakeStressUndoEntry entry in _entries)
			Expect(entry.IsDisposed != listed.Contains(entry), $"{entry.Description} is {(entry.IsDisposed ? "disposed on a list" : "neither on a list nor disposed")}.");
	}

	private void CheckEvents(Dictionary<UndoStep, (int Listed, int Undone)> steps, UndoHistory history)
	{
		lock (steps)
		{
			HashSet<(UndoStep, (int, int))> told = [.. steps.Where(step => step.Value.Listed != 0).Select(step => (step.Key, step.Value))];

			Expect(
				told.SetEquals([.. history.UndoSteps.Select(step => (step, (1, 0))), .. history.RedoSteps.Select(step => (step, (1, 1)))]),
				"The events of the steps and the lists do not agree."
			);
		}
	}

	private void CheckIsFree(UndoHistory history)
	{
		if (!history.TryBeginGroup("check", UndoPlaces.Everything, out UndoGroup? group, out UndoStep? holder))
		{
			Expect(holds: false, $"{holder.Description} still holds a place.");
			return;
		}

		group.Dispose();
	}

	private void CheckIsSaved(int history) =>
		Expect(Histories[history].IsDirty || Document.IsSaved(history), "A history reports no unsaved changes, and its file holds another state.");

	private async Task UndoAndRedoAllAsync()
	{
		int[] start = Document.Copy();

		// A step whose entry has no redo leaves with its undo, and what lies over it cannot come back either.
		bool isRoundTrip = Histories.All(history => history.UndoSteps.All(step => step.Node is { HasWayBack: true } node && node.Changes.All(change => change.Entry.CanRedo)));

		await RepeatAsync(history => history.UndoAsync());
		Expect(Histories.All(history => !history.CanUndo), "Nobody can undo any more, and steps are left.");
		Expect(IsBefore(Document.Copy(), start), "The undo of all steps ends at a state that is no older one.");

		await RepeatAsync(history => history.RedoAsync());
		Expect(Histories.All(history => !history.CanRedo), "Nobody can redo any more, and steps are left.");

		// The redo also makes what was undone before, so it can end after the start.
		Expect(!isRoundTrip || IsBefore(start, Document.Copy()), "The redo of all steps does not come back.");

		bool IsBefore(int[] values, int[] later) => values.Zip(later).All(cell => Document.IsBefore(cell.First, cell.Second));

		async Task RepeatAsync(Func<UndoHistory, ValueTask<UndoResult>> callAsync)
		{
			bool hasMoved = true;

			while (hasMoved)
			{
				hasMoved = false;

				foreach (UndoHistory history in Histories)
				{
					UndoResult result = await CallAsync(() => callAsync(history));
					hasMoved |= result.Outcome == UndoOutcome.Applied;

					for (int index = 0; index < Histories.Length; index++)
						CheckIsSaved(index);
				}
			}
		}
	}

	private static void Follow(Dictionary<UndoStep, (int Listed, int Undone)> steps, StepChangedEventArgs args)
	{
		lock (steps)
		{
			(int listed, int undone) = steps.GetValueOrDefault(args.Step);

			steps[args.Step] = args.Kind switch
			{
				UndoStepChangeKind.Recorded => (listed + 1, undone),
				UndoStepChangeKind.Joined or UndoStepChangeKind.Dropped => (listed - 1, undone),
				UndoStepChangeKind.Undone => (listed, undone + 1),
				UndoStepChangeKind.Redone => (listed, undone - 1),
				_ => (listed, undone),
			};
		}
	}

	private async Task<UndoResult> CallAsync(Func<ValueTask<UndoResult>> callAsync)
	{
		_ = Interlocked.Increment(ref _callCount);
		return await callAsync();
	}

	private FakeStressUndoEntry CreateEntry(string name, string? author, IReadOnlyList<FakeStressWrite> writes)
	{
		UndoPlaces places = UndoPlaces.Union([.. writes.Select(write => PlaceOf(write.Cell))]);

		FakeStressUndoEntry entry = new(this, CreateName(name), author, places, writes)
		{
			CanRedo = !Happens(one: 40),
			Dispatcher = Happens(one: 5) ? _otherDispatcher : null,
		};

		_entries.Add(entry);
		return entry;
	}

	private static int[] ChooseHistories(Random random)
	{
		int first = random.Next(FakeStressDocument.HistoryCount);
		int second = random.Next(InnerHistory);

		return first == InnerHistory || first == second || random.Next(3) > 0 ? [first] : [first, second];
	}

	private static UndoPlaces PlaceOf(int cell) => UndoPlaces.Of($"cells/{cell}");

	private string CreateName(string name) => $"{name} {Interlocked.Increment(ref _name)}";

	[SuppressMessage("Security", "CA5394:Do not use insecure randomness", Justification = "The seed makes a run repeatable.")]
	private Random CreateRandom() => new(Interlocked.Add(ref _random, 104_729));
}
