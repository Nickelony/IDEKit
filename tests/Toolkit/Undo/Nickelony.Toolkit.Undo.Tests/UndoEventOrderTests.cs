namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>
/// Covers the order of the events: every listener hears of the changes in the order in which they were made, also when code
/// of the host calls the history while another call still has events to raise.
/// </summary>
[TestClass]
public sealed class UndoEventOrderTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	private readonly List<string> _log = [];

	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	private void Follow(UndoHistory history, string prefix = "")
	{
		history.StepChanged += (_, args) => _log.Add($"{prefix}{args.Kind} {args.Step.Description}");
		history.Changed += (_, _) => _log.Add($"{prefix}Changed");
	}

	[TestMethod]
	public void AnUndoInAHandler_IsReportedAfterTheRecord_ToTheListenerThatComesLater()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.StepChanged += (_, args) =>
		{
			if (args.Kind == UndoStepChangeKind.Recorded)
			{
				Assert.IsTrue(history.UndoAsync(Token).IsCompletedSuccessfully);
				_log.Add("undo returned");
			}
		};

		Follow(history);
		tracker.RunCompleted += (_, args) => _log.Add($"run {args.Result.Outcome}");

		history.Record(new RecordingUndoEntry("bad"));

		Assert.AreSequenceEqual(["undo returned", "Recorded bad", "Changed", "Undone bad", "Changed", "run Applied"], _log);
	}

	[TestMethod]
	public async Task TheResultOfARun_IsOutdated_OnceAStepOfItsHistoryChangedAfterTheRun()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		RunCompletedEventArgs? completed = null;

		tracker.RunCompleted += (_, args) => completed = args;
		history.Record(new RecordingUndoEntry("one"));

		_ = await history.UndoAsync(Token);
		Assert.IsFalse(completed?.IsOutdated, "The step that the run moved is a part of its result.");

		tracker.CreateHistory("script").Record(new RecordingUndoEntry("elsewhere"));
		Assert.IsFalse(completed?.IsOutdated);

		history.Record(new RecordingUndoEntry("two"));
		Assert.IsTrue(completed?.IsOutdated);
	}

	/// <summary>A status bar shows the last result that it hears of, so that has to be the one of the later undo.</summary>
	[TestMethod]
	public void AnUndoInAHandlerOfAnotherUndo_ReportsItsResultAfterTheOneOfThatUndo()
	{
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");

		history.Record(new RecordingUndoEntry("one"));
		history.Record(new RecordingUndoEntry("two"));

		history.StepChanged += (_, args) =>
		{
			if (args.Step.Description == "two")
				Assert.IsTrue(history.UndoAsync(Token).IsCompletedSuccessfully);
		};

		history.StepChanged += (_, args) => _log.Add($"{args.Kind} {args.Step.Description}");
		tracker.RunCompleted += (_, args) => _log.Add($"run {args.Result.Description}");

		_ = history.UndoAsync(Token);

		Assert.AreSequenceEqual(["Undone two", "run two", "Undone one", "run one"], _log);
	}

	[TestMethod]
	public void AnUndoInAHandler_IsReportedInOrder_ToTheOtherHistoriesOfTheStep()
	{
		UndoTracker tracker = new();
		UndoHistory a = tracker.CreateHistory("a");
		UndoHistory b = tracker.CreateHistory("b");

		a.StepChanged += (_, args) =>
		{
			if (args.Kind == UndoStepChangeKind.Recorded)
				_ = a.UndoAsync(Token);
		};

		Follow(b);
		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [a, b]);

		Assert.AreSequenceEqual(["Recorded rename", "Changed", "Undone rename", "Changed"], _log);
		Assert.IsTrue(b.CanRedo);
	}

	[TestMethod]
	public async Task ADisposalThatDropsAStep_IsReportedAfterTheRecordThatDisposed()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");

		history.Record(new DisposableUndoEntry("one", () => history.Discard(history.UndoSteps[0], "the end of one")));
		_ = await history.UndoAsync(Token);

		Follow(history);
		history.Record(new RecordingUndoEntry("two"));

		Assert.AreSequenceEqual(["Dropped one", "Recorded two", "Changed", "Dropped two", "Changed"], _log);
		Assert.IsFalse(history.CanUndo);
	}

	[TestMethod]
	public async Task ARecordWhileAnEntryIsExtended_IsReportedAfterTheRedoThatTheExtensionEnded()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		RecordingUndoEntry typing = new("typing") { Places = UndoPlaces.Of("r1") };

		history.Record(typing);
		history.Record(new RecordingUndoEntry("undone") { Places = UndoPlaces.Of("r2") });
		_ = await history.UndoAsync(Token);

		Follow(history);

		Assert.IsTrue(history.TryAmendNewest(
			typing,
			() => history.Record(new RecordingUndoEntry("nested") { Author = "grace", Places = UndoPlaces.Of("r3") })
		));

		Assert.AreSequenceEqual(
			["Dropped undone", "Recorded nested", "Extended typing"],
			[.. _log.Where(line => line != "Changed")]
		);
	}

	[TestMethod]
	public void AHandlerThatThrows_LosesNoEventOfTheCallsThatHandlersMade()
	{
		List<Exception> faults = [];
		UndoHistory history = new UndoTracker(reportFault: faults.Add).CreateHistory("level");

		history.StepChanged += (_, args) =>
		{
			if (args.Kind == UndoStepChangeKind.Recorded && args.Step.Description == "first")
				history.Record(new RecordingUndoEntry("second"));

			throw new InvalidOperationException("The journal is closed.");
		};

		Follow(history);
		history.Record(new RecordingUndoEntry("first"));

		Assert.AreSequenceEqual(["Recorded first", "Changed", "Recorded second", "Changed"], _log);
		Assert.HasCount(2, faults);

		_log.Clear();
		history.RecordBarrier("purge");

		Assert.AreSequenceEqual(["Dropped first", "Dropped second", "Changed"], _log, "The next call raises its events itself.");
	}

	[TestMethod]
	public async Task ACallOnAnotherThread_RaisesItsEventsWhileAHandlerOfThisOneStillRuns()
	{
		UndoTracker tracker = new();
		UndoHistory level = tracker.CreateHistory("level");
		UndoHistory tree = tracker.CreateHistory("tree");
		bool isHeard = false;

		Follow(tree);

		level.StepChanged += (_, _) =>
		{
			Task other;

			using (ExecutionContext.SuppressFlow())
				other = Task.Run(() => tree.Record(new RecordingUndoEntry("other")), Token);

			isHeard = other.Wait(s_timeout);
		};

		await Task.Run(() => level.Record(new RecordingUndoEntry("first")), Token);

		Assert.IsTrue(isHeard);
		Assert.AreSequenceEqual(["Recorded other", "Changed"], _log);
	}

	[TestMethod]
	public void ACallOfAHandlerIntoAnotherTracker_RaisesTheEventsOfThatTrackerAtOnce()
	{
		UndoHistory level = new UndoTracker().CreateHistory("level");
		UndoHistory other = new UndoTracker().CreateHistory("other");

		level.StepChanged += (_, _) =>
		{
			other.Record(new RecordingUndoEntry("note"));
			_log.Add("noted");
		};

		Follow(other);
		level.Record(new RecordingUndoEntry("first"));

		Assert.AreSequenceEqual(["Recorded note", "Changed", "noted"], _log);
	}

	/// <summary>
	/// A window posts each continuation when its context is another object for each operation, so other work of the window can
	/// run between any two awaits of the history. It must not find a change whose events nobody raised yet.
	/// </summary>
	[TestMethod]
	[DataRow("undo")]
	[DataRow("revert")]
	public void TheEventsOfARun_ComeInTheOperationOfTheWindowThatChangedTheLists(string kind)
	{
		FakeOperationLoop window = new();
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		TaskCompletionSource gate = new();
		Task<UndoResult>? run = null;

		IUndoEntry entry = UndoEntryFactory.Create("walls", async _ => await gate.Task, _ => ValueTask.CompletedTask);

		window.Post(() =>
		{
			history.Record(new RecordingUndoEntry("older") { Places = UndoPlaces.Of("r1") });

			if (kind == "undo")
			{
				history.Record(entry);
				run = history.UndoAsync(Token).AsTask();
				return;
			}

			UndoGroup group = tracker.BeginGroup("command");
			history.Record(entry);
			run = group.RevertAsync(Token).AsTask();
		});

		window.RunAll();
		int raisedCount = 0;
		int completedCount = 0;

		history.Changed += (_, _) => raisedCount++;
		tracker.RunCompleted += (_, _) => completedCount++;

		gate.SetResult();

		while (window.RunOne())
		{
			Assert.AreEqual(IsEnded(), raisedCount > 0, "The lists changed, and the window went on before the events.");
			Assert.AreEqual(IsEnded() && kind == "undo", completedCount > 0, "The lists changed, and the window went on before the result.");
		}

		Assert.IsTrue(IsEnded());
		Assert.AreEqual(UndoOutcome.Applied, run?.Result.Outcome);

		bool IsEnded() => kind == "undo" ? history.CanRedo : history.UndoSteps[^1].FindBlockingStep() is null;
	}

	private sealed class DisposableUndoEntry(string description, Action dispose) : IUndoEntry, IDisposable
	{
		public string Description => description;

		public ValueTask UndoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public ValueTask RedoAsync(CancellationToken cancellationToken) => ValueTask.CompletedTask;

		public void Dispose() => dispose();
	}

	/// <summary>The loop of a window that gives each operation a context object of its own, which a test runs step by step.</summary>
	private sealed class FakeOperationLoop
	{
		private readonly Queue<Action> _operations = [];

		public void Post(Action operation) => _operations.Enqueue(operation);

		public bool RunOne()
		{
			if (!_operations.TryDequeue(out Action? operation))
				return false;

			SynchronizationContext? before = SynchronizationContext.Current;
			SynchronizationContext.SetSynchronizationContext(new OperationContext(this));

			try
			{
				operation();
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(before);
			}

			return true;
		}

		public void RunAll()
		{
			while (RunOne()) { }
		}

		private sealed class OperationContext(FakeOperationLoop loop) : SynchronizationContext
		{
			public override void Post(SendOrPostCallback d, object? state) => loop.Post(() => d(state));

			public override SynchronizationContext CreateCopy() => this;
		}
	}
}
