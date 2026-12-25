namespace Nickelony.Toolkit.Undo.Tests;

[TestClass]
public sealed class UndoCheckTests
{
	[TestMethod]
	public async Task UndoAsync_OfABlockedEntry_RefusesAndKeepsIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("move") { UndoReadiness = UndoReadiness.Blocked("The path exists.") };

		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The path exists.", result.Message);
		Assert.AreEqual("move", result.Description);
		Assert.AreEqual("move", history.NextUndo?.Description);
		Assert.AreEqual(0, entry.DisposeCount);

		entry.UndoReadiness = UndoReadiness.Ready;

		Assert.AreEqual(UndoOutcome.Applied, (await history.UndoAsync()).Outcome, "A blocked entry runs once the condition passes.");
	}

	[TestMethod]
	public async Task UndoAsync_OfAnObsoleteEntry_RefusesAndDropsIt()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");

		RecordingUndoEntry older = new("older") { ChecksContent = true };
		RecordingUndoEntry entry = new("delete") { UndoReadiness = UndoReadiness.Obsolete("The trash lost the item.") };

		history.Record(older);
		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The trash lost the item.", result.Message);
		Assert.AreEqual("older", history.NextUndo?.Description, "The older entry checks itself and stays.");
		Assert.AreEqual(1, entry.DisposeCount);
		Assert.IsFalse(history.CanRedo);
	}

	// An entry that compares what it finds needs to know who changes the same thing before it.
	[TestMethod]
	public async Task EntriesAhead_OfOneCheck_AreOneListThatGrows_AndThoseOfTheNextCheckAnother()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<IReadOnlyList<IUndoEntry>> seen = [];

		using (tracker.BeginGroup("Rename"))
		{
			foreach (string name in new[] { "first", "second" })
			{
				history.Record(
					new RecordingUndoEntry(name)
					{
						UndoCheck = () =>
						{
							seen.Add(tracker.EntriesAhead);
							return Task.FromResult(name == "first" ? UndoReadiness.Blocked("Not now.") : UndoReadiness.Ready);
						},
					}
				);
			}
		}

		_ = await history.UndoAsync();
		_ = await history.UndoAsync();

		Assert.HasCount(4, seen);
		Assert.AreSame(seen[0], seen[1]);
		Assert.AreSame(seen[2], seen[3]);
		Assert.AreNotSame(seen[0], seen[2]);
		Assert.AreEqual("second", seen[1][0].Description);
	}

	[TestMethod]
	public async Task EntriesAhead_AreThoseThatRunBeforeTheCheckedOne_AndNoneWhileOneRuns()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> seen = [];

		using (tracker.BeginGroup("Rename"))
		{
			foreach (string name in new[] { "first", "gone", "second", "third" })
			{
				history.Record(
					new RecordingUndoEntry(name)
					{
						Places = UndoPlaces.Of(name),

						UndoCheck = () =>
						{
							Note(name);
							return Task.FromResult(name == "gone" ? UndoReadiness.Obsolete("It is gone.") : UndoReadiness.Ready);
						},

						OnUndo = () => Note($"run {name}"),
					}
				);
			}
		}

		_ = await history.UndoAsync();

		Assert.AreSequenceEqual(
			["third: ", "second: third", "gone: third, second", "first: third, second", "run third: ", "run second: ", "run first: "],
			seen
		);
		Assert.IsEmpty(tracker.EntriesAhead);

		void Note(string name) => seen.Add($"{name}: {string.Join(", ", tracker.EntriesAhead.Select(entry => entry.Description))}");
	}

	[TestMethod]
	public async Task RedoAsync_OfABlockedEntry_RefusesAndKeepsItOnTheRedoList()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("move") { RedoReadiness = UndoReadiness.Blocked("A program holds the file.") };

		history.Record(entry);
		_ = await history.UndoAsync();

		UndoResult result = await history.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("move", history.NextRedo?.Description);
	}

	[TestMethod]
	public async Task Group_WithOnlyABlockedChild_IsBlockedAndStays()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];

		using (tracker.BeginGroup("Step"))
		{
			history.Record(new RecordingUndoEntry("ready child", log));
			history.Record(new RecordingUndoEntry("blocked child", log) { UndoReadiness = UndoReadiness.Blocked("busy") });
		}

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("blocked child: busy", result.Message);
		Assert.AreEqual("Step", history.NextUndo?.Description);

		Assert.DoesNotContain("undo ready child", log, "Every check runs before any child does.");
	}

	[TestMethod]
	public async Task Group_AsksEachChildInTheOrderTheChildrenWouldRun()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		List<string> log = [];

		using (tracker.BeginGroup("Step"))
		{
			history.Record(new RecordingUndoEntry("one", log));
			history.Record(new RecordingUndoEntry("two", log));
			history.Record(new RecordingUndoEntry("three", log));
		}

		_ = await history.UndoAsync();

		Assert.AreSequenceEqual(["check-undo three", "check-undo two", "check-undo one"], [.. log.Take(3)]);
	}

	// Nothing ran, so nothing is damaged, whatever a check throws.
	[TestMethod]
	[DataRow("defect", false)]
	[DataRow("defect", true)]
	[DataRow("time limit", false)]
	[DataRow("time limit", true)]
	public async Task ACheckThatThrows_IsReportedAndRefusesTheRun_WhichLosesNoStep(string kind, bool isRedo)
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");

		Exception failure = kind == "defect" ? new IOException("The network is down.") : new OperationCanceledException("The network is down.");
		RecordingUndoEntry entry = new("move");

		history.Record(new RecordingUndoEntry("older"));
		history.Record(entry);
		history.MarkSaved();

		if (isRedo)
			_ = await history.UndoAsync();

		entry.CheckFailure = failure;

		using CancellationTokenSource source = new();
		UndoResult result = await (isRedo ? history.RedoAsync(source.Token) : history.UndoAsync(source.Token));

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("The network is down.", result.Message);
		Assert.IsFalse(result.IsPermanent);
		Assert.AreSame(failure, faults.Single());
		Assert.AreEqual(isRedo ? "older" : "move | older", UndoTestHost.Show(history.UndoSteps));
		Assert.AreEqual(isRedo ? "move" : string.Empty, UndoTestHost.Show(history.RedoSteps));
		Assert.IsNull(history.BarrierDescription);
		Assert.AreEqual(isRedo, history.IsDirty);

		entry.CheckFailure = null;
		Assert.AreEqual(UndoOutcome.Applied, (await (isRedo ? history.RedoAsync() : history.UndoAsync())).Outcome);
	}

	[TestMethod]
	public async Task ACheckThatRefusesByItsException_AnswersAsTheExceptionSays()
	{
		List<Exception> faults = [];
		UndoTracker tracker = new(reportFault: faults.Add);
		UndoHistory history = tracker.CreateHistory("document");

		history.Record(new RecordingUndoEntry("move") { CheckFailure = new UndoRefusedException(UndoReadiness.Obsolete("It is gone.")) });

		Assert.AreEqual("It is gone.", (await history.UndoAsync()).Message);
		Assert.IsEmpty(history.UndoSteps);
		Assert.IsEmpty(faults);
	}

	[TestMethod]
	public async Task ARevertOfAGroupWhoseCheckThrows_CommitsTheGroup()
	{
		UndoTestHost host = new();
		UndoGroup group = host.Tracker.BeginGroup("batch");

		host.Level.Record(new RecordingUndoEntry("older"));
		host.Level.Record(new RecordingUndoEntry("entry") { CheckFailure = new IOException("The network is down.") });

		UndoResult result = await group.RevertAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("entry: The network is down.", result.Message);
		Assert.AreEqual("batch", UndoTestHost.Show(host.Level.UndoSteps));
	}

	[TestMethod]
	public async Task UndoAsync_AwaitsACheckThatAwaits()
	{
		UndoHistory history = new UndoTracker().CreateHistory("document");
		AwaitingCheckEntry entry = new();

		history.Record(entry);

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.IsTrue(entry.Ran, "The run waited for the check that finished on a pool thread.");
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryOfADispatcher_ChecksRunsAndDisposesThereAndNowhereElse()
	{
		using DedicatedThreadDispatcher dispatcher = new("undo test thread");
		int dispatcherThread = dispatcher.Invoke(() => Environment.CurrentManagedThreadId);

		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("on the ui thread") { Dispatcher = dispatcher };

		entry.Log.Clear();
		history.Record(entry);

		_ = await history.UndoAsync();

		Assert.AreSequenceEqual(["check-undo on the ui thread", "undo on the ui thread"], entry.Log);

		Assert.AreSequenceEqual(
			[dispatcherThread, dispatcherThread],
			[.. entry.Calls.Select(call => call.ThreadId)],
			"The check and the undo ran on the dispatcher of the entry."
		);

		history.Clear();

		await TestPolling.UntilAsync(() => entry.DisposeCount == 1, TestPolling.DefaultTimeout);

		Assert.AreEqual(("dispose", dispatcherThread), entry.Calls[^1], "The disposal ran on the dispatcher of the entry.");
		Assert.AreNotEqual(Environment.CurrentManagedThreadId, dispatcherThread);
	}

	[TestMethod]
	public async Task UndoAsync_OfAnEntryOfAHistoryWithADispatcher_UsesTheDispatcherOfTheHistory()
	{
		using DedicatedThreadDispatcher dispatcher = new();
		int dispatcherThread = dispatcher.Invoke(() => Environment.CurrentManagedThreadId);

		UndoHistory history = new UndoTracker().CreateHistory("document", new UndoHistoryOptions { Dispatcher = dispatcher });
		RecordingUndoEntry entry = new("entry");

		history.Record(entry);
		_ = await history.UndoAsync();

		Assert.HasCount(2, entry.Calls);

		Assert.AreSequenceEqual(
			[dispatcherThread, dispatcherThread],
			[.. entry.Calls.Select(call => call.ThreadId)],
			"The check and the undo ran on the dispatcher of the history."
		);
	}

	[TestMethod]
	public async Task Group_HopsToTheDispatcherOfEachChildForItsCheckAndItsRun()
	{
		using DedicatedThreadDispatcher first = new("first");
		using DedicatedThreadDispatcher second = new("second");

		int firstThread = first.Invoke(() => Environment.CurrentManagedThreadId);
		int secondThread = second.Invoke(() => Environment.CurrentManagedThreadId);

		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");

		RecordingUndoEntry childOne = new("one") { Dispatcher = first };
		RecordingUndoEntry childTwo = new("two") { Dispatcher = second };

		using (tracker.BeginGroup("Step"))
		{
			history.Record(childOne);
			history.Record(childTwo);
		}

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Applied, result.Outcome);
		Assert.HasCount(2, childOne.Calls);
		Assert.HasCount(2, childTwo.Calls);
		Assert.IsTrue(childOne.Calls.All(call => call.ThreadId == firstThread), "The check and the undo of the first child ran on its dispatcher.");
		Assert.IsTrue(childTwo.Calls.All(call => call.ThreadId == secondThread), "The check and the undo of the second child ran on its dispatcher.");
	}

	[TestMethod]
	public async Task UndoAsync_CanceledDuringTheCheck_RunsNoEntry()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document");
		using CancellationTokenSource source = new();
		RecordingUndoEntry last = new("last");

		using (tracker.BeginGroup("Step"))
		{
			history.Record(
				new RecordingUndoEntry("first")
				{
					UndoCheck = async () =>
					{
						await source.CancelAsync();
						return UndoReadiness.Ready;
					},
				}
			);

			history.Record(last);
		}

		Assert.AreEqual(UndoOutcome.Canceled, (await history.UndoAsync(source.Token)).Outcome);
		Assert.DoesNotContain("undo last", last.Log);
		Assert.IsTrue(history.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_WhenTheDispatcherShutsDownBetweenTwoEntries_FailsBecauseTheStepIsHalfDone()
	{
		DedicatedThreadDispatcher dispatcher = new();
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("document", new UndoHistoryOptions { Dispatcher = dispatcher });

		using (tracker.BeginGroup("Step"))
		{
			history.Record(new RecordingUndoEntry("first"));
			history.Record(new RecordingUndoEntry("last") { OnUndo = dispatcher.Dispose });
		}

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Failed, result.Outcome);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task UndoAsync_WhenTheDispatcherHasShutDown_RefusesInsteadOfRunningOnTheCaller()
	{
		DedicatedThreadDispatcher dispatcher = new();
		UndoHistory history = new UndoTracker().CreateHistory("document");
		RecordingUndoEntry entry = new("entry") { Dispatcher = dispatcher };

		history.Record(entry);
		dispatcher.Dispose();

		UndoResult result = await history.UndoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.StartsWith("The dispatcher of 'entry' did not take the call: ", result.Message);
		Assert.IsFalse(entry.Log.Contains("undo entry"));
		Assert.IsTrue(history.CanUndo, "No entry ran, so nothing is damaged.");
	}

	[TestMethod]
	public async Task ARefusalOfAGroup_GivesTheReasonOfTheFirstEntryThatIsBlocked()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		using (tracker.BeginGroup("group"))
		{
			history.Record(new RecordingUndoEntry("older") { UndoReadiness = UndoReadiness.Blocked("The file is open.") });
			history.Record(new RecordingUndoEntry("newer") { UndoReadiness = UndoReadiness.Blocked("The disk is away.") });
		}

		Assert.Contains("The disk is away.", (await history.UndoAsync()).Message!);
	}

	[TestMethod]
	public async Task AnUndoThatIsChecked_GoesOnAndKeepsItsRedo_WhenTheUndoneStepOverItLeaves()
	{
		UndoTestHost host = new();
		bool isUndone = false;

		void RecordBeside()
		{
			if (isUndone)
				_ = host.InOwnFlow(() => host.Write("bob", "r2/a", "beside"));

			isUndone = false;
		}

		_ = host.Write("ada", "r1/a", "under", onCheck: RecordBeside);
		_ = host.Write("bob", "r1/a", "over");
		_ = await host.Level.ForAuthor("bob").UndoAsync();
		isUndone = true;

		Assert.AreEqual(UndoOutcome.Applied, (await host.Level.ForAuthor("ada").UndoAsync()).Outcome);
		Assert.AreEqual("- - beside", host.Values);
		Assert.AreEqual("under", UndoTestHost.Show(host.Level.RedoSteps));
	}

	[TestMethod]
	[DataRow("r1/a", "new - -")]
	[DataRow("r2/a", "- - new")]
	public async Task ARedoThatARecordEndsWhileItIsChecked_IsRefusedAndRunsNothing(string place, string values)
	{
		UndoTestHost host = new();
		bool isRedo = false;

		void RecordMeanwhile()
		{
			if (isRedo)
				_ = host.InOwnFlow(() => host.Write("ada", place, "new"));
		}

		_ = host.Write("ada", "r1/a", "move", onCheck: RecordMeanwhile);
		_ = await host.Level.UndoAsync();
		isRedo = true;

		UndoResult result = await host.Level.RedoAsync();

		Assert.AreEqual(UndoOutcome.Refused, result.Outcome);
		Assert.AreEqual("'move' left the history in the meantime.", result.Message);
		Assert.IsNull(result.BlockingStep, "To undo the new step first would not bring the redo back.");

		Assert.AreEqual(values, host.Values);
		Assert.AreEqual("new", UndoTestHost.Show(host.Level.UndoSteps));
		Assert.IsFalse(host.Level.CanRedo);
	}

	private sealed class AwaitingCheckEntry : IUndoEntry
	{
		public string Description => "awaiting";

		public bool Ran { get; private set; }

		public async ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken)
		{
			await Task.Delay(20, cancellationToken).ConfigureAwait(false);
			return UndoReadiness.Ready;
		}

		public ValueTask UndoAsync(CancellationToken cancellationToken)
		{
			Ran = true;
			return ValueTask.CompletedTask;
		}

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;
	}
}
