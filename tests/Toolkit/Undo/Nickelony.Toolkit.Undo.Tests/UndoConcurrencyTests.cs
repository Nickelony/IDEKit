namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoConcurrencyTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	public required TestContext TestContext { get; set; }

	[TestMethod]
	public async Task UndoAsync_Twice_QueuesTheSecondRunBehindTheFirstOnOneHistory()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		List<string> log = [];
		GatedUndoEntry gated = new("gated");

		history.Record(new RecordingUndoEntry("older", log));
		history.Record(gated);

		Task<UndoResult> first = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		Task<UndoResult> second = history.UndoAsync().AsTask();

		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsFalse(second.IsCompleted, "The second run waits for the run before it on the same history.");
		Assert.DoesNotContain("undo older", log);

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await first.WaitAsync(s_timeout)).Outcome);

		UndoResult secondResult = await second.WaitAsync(s_timeout);

		Assert.AreEqual("older", secondResult.Description);
		Assert.AreEqual(UndoOutcome.Applied, secondResult.Outcome);
	}

	[TestMethod]
	public async Task UndoAsync_OnTwoHistories_RunsBothAtOnce()
	{
		UndoTracker tracker = new();

		UndoHistory explorer = tracker.CreateHistory("explorer");
		UndoHistory document = tracker.CreateHistory("document");

		GatedUndoEntry slow = new("slow explorer undo");
		GatedUndoEntry typing = new("typing");

		explorer.Record(slow);
		document.Record(typing);

		Task<UndoResult> first = explorer.UndoAsync().AsTask();
		Task<UndoResult> second = document.UndoAsync().AsTask();

		await Task.WhenAll(slow.UndoStarted, typing.UndoStarted).WaitAsync(s_timeout);

		Assert.IsFalse(first.IsCompleted, "A slow undo of the explorer does not hold back the typing undo of a document.");

		typing.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await second.WaitAsync(s_timeout)).Outcome);
		Assert.IsFalse(first.IsCompleted);

		slow.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await first.WaitAsync(s_timeout)).Outcome);
	}

	[TestMethod]
	public async Task UndoAsync_OfTwoSpanningEntriesOverTheSameHistories_RunsInOrderWithoutADeadlock()
	{
		for (int round = 0; round < 40; round++)
		{
			UndoTracker tracker = new();

			UndoHistory a = tracker.CreateHistory("a.lua");
			UndoHistory b = tracker.CreateHistory("b.lua");

			List<string> log = [];

			RecordSpanningRename(tracker, a, b, log, name: "older");
			RecordSpanningRename(tracker, a, b, log, name: "newer");

			Task<UndoResult> fromA = Task.Run(() => a.UndoAsync().AsTask());
			Task<UndoResult> fromB = Task.Run(() => b.UndoAsync().AsTask());

			UndoResult[] results = await Task.WhenAll(fromA, fromB).WaitAsync(s_timeout);

			Assert.IsTrue(
				results.All(result => result.Outcome == UndoOutcome.Applied),
				$"Round {round}: {string.Join(", ", results.Select(r => r.Outcome))}"
			);

			Assert.AreSequenceEqual(
				["newer", "older"],
				results.Select(result => result.Description).ToArray(),
				Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
			);

			Assert.IsFalse(a.CanUndo);
			Assert.IsFalse(b.CanUndo);

			int newer = log.IndexOf("undo newer b");
			int older = log.IndexOf("undo older b");

			Assert.IsTrue(newer >= 0 && older > newer, $"Round {round}: the newer entry runs first.");
		}
	}

	// The second call wants a step that is on the free history too, and the calls behind it do not pass it.
	[TestMethod]
	public async Task CallsOnOneHistory_KeepTheirOrder_WhenTheNextStepSpansAnotherOne()
	{
		UndoTracker tracker = new();

		UndoHistory free = tracker.CreateHistory("free");
		UndoHistory level = tracker.CreateHistory("level");
		GatedUndoEntry import = new("import");

		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [free, level]);
		level.Record(import);

		Task<UndoResult>[] calls = [level.UndoAsync().AsTask(), level.UndoAsync().AsTask(), level.RedoAsync().AsTask(), level.RedoAsync().AsTask()];

		import.ReleaseUndo();
		import.ReleaseRedo();
		UndoResult[] results = await Task.WhenAll(calls).WaitAsync(s_timeout);

		Assert.AreSequenceEqual(["import", "rename", "rename", "import"], [.. results.Select(result => result.Description)]);
		Assert.AreEqual("import | rename", UndoTestHost.Show(level.UndoSteps));
		Assert.IsFalse(level.CanRedo);
	}

	[TestMethod]
	public async Task ACallBehindOneThatWaitsForAnotherHistory_WaitsToo()
	{
		UndoTracker tracker = new();

		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory busy = tracker.CreateHistory("busy");
		GatedUndoEntry import = new("import");

		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [level, busy]);
		busy.Record(import);

		Task<UndoResult> running = busy.UndoAsync().AsTask();
		await import.UndoStarted.WaitAsync(s_timeout);

		Task<UndoResult> undo = level.UndoAsync().AsTask();
		Task<UndoResult> redo = level.RedoAsync().AsTask();

		await Task.Delay(TestPolling.AbsenceWindow);
		Assert.IsFalse(undo.IsCompleted || redo.IsCompleted);

		import.ReleaseUndo();
		UndoResult[] results = await Task.WhenAll(running, undo, redo).WaitAsync(s_timeout);

		Assert.IsTrue(results.All(result => result.Outcome == UndoOutcome.Applied), string.Join(", ", results.Select(result => result.Message)));
		Assert.AreEqual("rename", UndoTestHost.Show(level.UndoSteps));
	}

	// The call waits for its own history only, because nobody knows yet which step is the next one there.
	[TestMethod]
	public async Task ACallThatWaitsForItsHistory_LeavesTheOtherOnesOfTheStepBelowFree()
	{
		UndoTracker tracker = new();

		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory text = tracker.CreateHistory("text");
		GatedUndoEntry import = new("import") { Places = UndoPlaces.Of("rooms") };

		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [level, text]);
		level.Record(import);
		text.Record(new RecordingUndoEntry("typing"));

		Task<UndoResult> running = level.UndoAsync().AsTask();
		Task<UndoResult> waiting = level.UndoAsync().AsTask();

		Assert.AreEqual("typing", (await text.UndoAsync().AsTask().WaitAsync(s_timeout)).Description);
		Assert.IsFalse(waiting.IsCompleted);

		import.ReleaseUndo();
		_ = await running.WaitAsync(s_timeout);

		Assert.AreEqual(UndoOutcome.Applied, (await waiting.WaitAsync(s_timeout)).Outcome);
	}

	[TestMethod]
	public async Task ACallThatIsCanceledWhileItsStepWaitsForAnotherHistory_LetsTheOnesBehindItGoOn()
	{
		UndoTracker tracker = new();

		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory busy = tracker.CreateHistory("busy");
		GatedUndoEntry import = new("import");
		using CancellationTokenSource source = new();

		level.Record(new RecordingUndoEntry("move") { Author = "ada", Places = UndoPlaces.Of("rooms/1") });
		tracker.RecordSpanning(new RecordingUndoEntry("rename") { Places = UndoPlaces.Of("rooms/2") }, [level, busy]);
		busy.Record(import);

		Task<UndoResult> running = busy.UndoAsync().AsTask();
		await import.UndoStarted.WaitAsync(s_timeout);

		Task<UndoResult> canceled = level.UndoAsync(source.Token).AsTask();
		Task<UndoResult> behind = level.ForAuthor("ada").UndoAsync().AsTask();

		Assert.IsFalse(behind.IsCompleted);
		await source.CancelAsync();

		Assert.AreEqual(UndoOutcome.Canceled, (await canceled.WaitAsync(s_timeout)).Outcome);
		Assert.AreEqual("move", (await behind.WaitAsync(s_timeout)).Description);
		Assert.IsFalse(running.IsCompleted);

		import.ReleaseUndo();
		_ = await running.WaitAsync(s_timeout);
	}

	// The call was made for the document before, and the step on the list now belongs to another one.
	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task AnUndoThatWaitsOverAClear_RunsNoStepOfTheNextDocument(bool isOwn)
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		GatedUndoEntry slow = new("slow");
		RecordingUndoEntry next = new("next") { Author = "ada" };

		history.Record(new RecordingUndoEntry("under") { Author = "ada" });
		history.Record(slow);

		ValueTask<UndoResult> first = history.UndoAsync(TestContext.CancellationToken);
		await slow.UndoStarted;

		ValueTask<UndoResult> waiting = isOwn
			? history.ForAuthor("ada").UndoAsync(TestContext.CancellationToken)
			: history.UndoAsync(TestContext.CancellationToken);

		history.Clear();
		history.Record(next);
		slow.ReleaseUndo();

		_ = await first;

		Assert.AreEqual(UndoOutcome.NothingToApply, (await waiting).Outcome);
		Assert.IsEmpty(next.Log);
		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync(TestContext.CancellationToken)).Outcome);
	}

	[TestMethod]
	public async Task Record_DuringAnUndo_IsOnTheListAtOnce_AndClearsTheRedoListWhenTheRunEnds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		GatedUndoEntry gated = new("gated");
		RecordingUndoEntry during = new("recorded during the run");

		history.Record(gated);

		Task<UndoResult> run = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		history.Record(during);

		Assert.AreSequenceEqual(["recorded during the run", "gated"], [.. history.UndoSteps.Select(step => step.Description)]);

		gated.ReleaseUndo();
		Assert.AreEqual(UndoOutcome.Applied, (await run.WaitAsync(s_timeout)).Outcome);

		Assert.AreSequenceEqual(["recorded during the run"], [.. history.UndoSteps.Select(step => step.Description)]);

		Assert.IsFalse(history.CanRedo, "The undone entry would sit above a state that came after it, so the record dropped it.");
		Assert.AreEqual(0, during.DisposeCount);
	}

	[TestMethod]
	public async Task Record_DuringARedo_LeavesTheRedoneEntryBelowTheRecord()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		GatedUndoEntry gated = new("gated");

		history.Record(gated);

		Task<UndoResult> undo = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);
		gated.ReleaseUndo();
		await undo.WaitAsync(s_timeout);

		Task<UndoResult> redo = history.RedoAsync().AsTask();
		await gated.RedoStarted.WaitAsync(s_timeout);

		history.Record(new RecordingUndoEntry("recorded during the redo"));

		gated.ReleaseRedo();
		Assert.AreEqual(UndoOutcome.Applied, (await redo.WaitAsync(s_timeout)).Outcome);

		Assert.AreSequenceEqual(["recorded during the redo", "gated"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsFalse(history.CanRedo);
	}

	[TestMethod]
	public async Task RecordBarrier_DuringAnUndo_CountsAtOnce_AndTheRunningStepLeavesWhenTheRunEnds()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		GatedUndoEntry gated = new("gated");

		history.Record(new RecordingUndoEntry("older"));
		history.Record(gated);

		Task<UndoResult> run = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		history.RecordBarrier("a permanent delete");

		Assert.AreSequenceEqual(["gated"], [.. history.UndoSteps.Select(step => step.Description)], "The run still uses its entry.");

		gated.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout);

		Assert.IsFalse(history.CanUndo);
		Assert.IsFalse(history.CanRedo, "The step of the run lies under the barrier.");
	}

	[TestMethod]
	public async Task BarrierDescription_ReadFromAnotherThreadDuringARun_ShowsTheBarrierOnceTheListIsEmpty()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		GatedUndoEntry gated = new("gated");

		history.Record(new RecordingUndoEntry("older"));
		history.Record(gated);

		Task<UndoResult> run = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		history.RecordBarrier("a permanent delete");

		Assert.IsNull(await Task.Run(() => history.BarrierDescription).WaitAsync(s_timeout), "The step of the run is still on the list.");

		gated.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout);

		Assert.AreEqual("a permanent delete", await Task.Run(() => history.BarrierDescription).WaitAsync(s_timeout));
	}

	[TestMethod]
	public void BarrierDescription_ReadInAChangedHandlerFromAnotherThread_DoesNotWaitForTheLockOfTheTracker()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		string? readFromAnotherThread = null;
		bool completed = false;

		history.Changed += (_, _) =>
		{
			Task<string?> read = Task.Run(() => history.BarrierDescription);

			completed = read.Wait(s_timeout);
			readFromAnotherThread = completed ? read.Result : null;
		};

		history.RecordBarrier("a permanent delete");

		Assert.IsTrue(completed, "The event is raised outside the lock, so another thread can read.");
		Assert.AreEqual("a permanent delete", readFromAnotherThread);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryThatAwaitsOnAPoolThread_ContinuesAndCompletes()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		PoolThreadEntry entry = new();

		history.Record(entry);

		UndoResult result = await history.UndoAsync().AsTask().WaitAsync(s_timeout);

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.AreNotEqual(0, entry.PoolThread, "The entry continued after its await on a pool thread.");
		Assert.AreEqual("entry", history.NextRedo?.Description);
	}

	[TestMethod]
	public async Task Record_FromManyThreads_KeepsEveryEntry()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { MaxDepth = 10_000 });

		await Task.WhenAll(
			Enumerable
				.Range(0, 8)
				.Select(worker =>
					Task.Run(() =>
					{
						for (int index = 0; index < 250; index++)
							history.Record(new RecordingUndoEntry($"{worker}-{index}"));
					})
				)
		);

		Assert.HasCount(2000, history.UndoSteps.Select(step => step.Description));
	}

	[TestMethod]
	public async Task Changed_IsRaisedOutsideTheLockOfTheTracker()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		bool readFromAnotherThread = false;

		history.Changed += (_, _) => readFromAnotherThread = Task.Run(() => history.CanUndo).Wait(s_timeout);

		history.Record(new RecordingUndoEntry("a"));

		Assert.IsTrue(readFromAnotherThread);
		_ = await history.UndoAsync();
	}

	[TestMethod]
	public async Task UndoAsync_CanceledWhileItWaitsForTheLane_IsCanceledAndTheFirstRunCompletes()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		GatedUndoEntry gated = new("gated");

		using CancellationTokenSource source = new();

		history.Record(new RecordingUndoEntry("older"));
		history.Record(gated);

		Task<UndoResult> first = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		Task<UndoResult> second = history.UndoAsync(source.Token).AsTask();

		await source.CancelAsync();

		Assert.AreEqual(UndoOutcome.Canceled, (await second.WaitAsync(s_timeout)).Outcome);

		gated.ReleaseUndo();

		Assert.AreEqual(UndoOutcome.Applied, (await first.WaitAsync(s_timeout)).Outcome);
		Assert.AreEqual("older", history.NextUndo?.Description);
	}

	[TestMethod]
	public async Task Group_DisposedDuringARun_CommitsAtOnce()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		GatedUndoEntry gated = new("gated");

		history.Record(gated);

		Task<UndoResult> run = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		using (UndoGroup group = tracker.BeginGroup("Step"))
			history.Record(new RecordingUndoEntry("child"), group);

		Assert.AreSequenceEqual(["Step", "gated"], [.. history.UndoSteps.Select(step => step.Description)]);

		gated.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout);

		Assert.AreSequenceEqual(["Step"], [.. history.UndoSteps.Select(step => step.Description)]);
		Assert.IsFalse(history.CanRedo, "The commit cleared the redo list that held the undone entry.");
	}

	[TestMethod]
	public async Task RemoveHistory_DuringAnUndo_FreesTheKeyAtOnce()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		GatedUndoEntry gated = new("gated");

		history.Record(gated);

		Task<UndoResult> run = history.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		tracker.RemoveHistory("document");

		Assert.IsFalse(tracker.TryGetHistory("document", out _));

		UndoHistory opened = tracker.CreateHistory("document");
		opened.Record(new RecordingUndoEntry("typing"));

		gated.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout);

		Assert.IsFalse(history.CanRedo, "The step of the removed history left when its run ended.");
		Assert.AreEqual("typing", opened.NextUndo?.Description, "The document that was opened again has a history of its own.");
	}

	// A document that takes the name of another one removes the history of that one first.
	[TestMethod]
	public async Task Rekey_OntoAKeyThatWasFreedDuringAnUndo_MovesTheHistory()
	{
		UndoTracker tracker = new();
		UndoHistory overwritten = tracker.CreateHistory("new.lua");
		UndoHistory renamed = tracker.CreateHistory("old.lua");
		GatedUndoEntry gated = new("gated");

		overwritten.Record(gated);

		Task<UndoResult> run = overwritten.UndoAsync().AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout);

		tracker.RemoveHistory("new.lua");
		tracker.Rekey("old.lua", "new.lua");

		gated.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout);

		Assert.IsTrue(tracker.TryGetHistory("new.lua", out UndoHistory? found));
		Assert.AreSame(renamed, found);
	}

	private static void RecordSpanningRename(UndoTracker tracker, UndoHistory a, UndoHistory b, List<string> log, string name)
	{
		using (tracker.BeginGroup(name))
		{
			a.Record(new RecordingUndoEntry($"{name} a", log));
			b.Record(new RecordingUndoEntry($"{name} b", log));
		}
	}

	private sealed class PoolThreadEntry : IUndoEntry
	{
		public string Description => "entry";

		public int PoolThread { get; private set; }

		public async ValueTask UndoAsync(CancellationToken cancellationToken)
		{
			await Task.Run(
				async () =>
				{
					await Task.Delay(10, cancellationToken);
					PoolThread = Environment.CurrentManagedThreadId;
				},

				cancellationToken
			);
		}

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}
}
