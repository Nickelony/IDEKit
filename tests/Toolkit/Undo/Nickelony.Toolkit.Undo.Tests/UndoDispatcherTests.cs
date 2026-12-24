namespace Nickelony.Toolkit.Undo.Tests;

/// <summary>On which thread the code of an entry runs, and what a dispatcher that fails does to the step.</summary>
[TestClass]
public sealed class UndoDispatcherTests
{
	private static readonly TimeSpan s_timeout = TimeSpan.FromSeconds(10);

	public TestContext TestContext { get; set; } = null!;

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	[DataRow("rejects the call", UndoOutcome.Refused)]
	[DataRow("loses the call", UndoOutcome.Refused)]
	[DataRow("fails after the check", UndoOutcome.Refused)]
	[DataRow("fails after the entry", UndoOutcome.Failed)]
	public async Task ADispatcherThatFails_KeepsTheStep_UnlessTheEntryRan(string fault, UndoOutcome outcome)
	{
		RecordingUndoEntry entry = new("move");

		ScriptedDispatcher dispatcher = new()
		{
			OnCall = callback =>
			{
				bool isEntry = entry.Log.Count > 0;

				if (fault.StartsWith("fails after", StringComparison.Ordinal))
					callback();

				if (fault != "loses the call" && (fault != "fails after the entry" || isEntry))
					throw new InvalidOperationException("The window is closing.");
			},
		};

		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { Dispatcher = dispatcher });
		history.Record(entry);

		Assert.AreEqual(outcome, (await history.UndoAsync(Token)).Outcome);
		Assert.AreEqual(outcome == UndoOutcome.Refused, history.CanUndo);
		Assert.AreEqual(outcome == UndoOutcome.Failed, entry.Log.Contains("undo move"));
	}

	[TestMethod]
	public async Task ACallOnTheThreadOfTheDispatcher_RunsTheEntryAndItsDisposalAtOnce()
	{
		using FakePumpDispatcher window = new();
		ScriptedDispatcher here = new() { HasAccess = true, OnCall = _ => Assert.Fail("The call is there already.") };

		RecordingUndoEntry entry = new("move") { Dispatcher = here };
		RecordingUndoEntry other = new("paint");
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { Dispatcher = window });

		history.Record(entry);
		_ = await history.UndoAsync(Token);
		history.Clear();

		Assert.AreSequenceEqual(["check-undo move", "undo move", "dispose move"], entry.Log);

		history.Record(other);
		int disposals = 0;

		await window.InvokeAsync(
			() =>
			{
				history.Clear();
				disposals = other.DisposeCount;
			},
			Token
		);

		Assert.AreEqual(1, disposals, "The call returned with the entry disposed.");
	}

	[TestMethod]
	public async Task ADisposalFromAnotherThread_RunsOnTheDispatcherOfTheHistory_WhenTheEntryNamesNone()
	{
		using FakePumpDispatcher window = new();
		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { Dispatcher = window });
		RecordingUndoEntry entry = new("move");
		int windowThreadId = 0;

		history.Record(entry);
		history.Clear();
		await window.InvokeAsync(() => windowThreadId = Environment.CurrentManagedThreadId, Token);

		Assert.AreSequenceEqual([("dispose", windowThreadId)], entry.Calls);
	}

	[TestMethod]
	public async Task ASpanningEntry_RunsOnTheDispatcherOfTheOldestHistoryThatHasOne()
	{
		UndoTracker tracker = new();
		ScriptedDispatcher ofMiddle = new();
		ScriptedDispatcher ofNewest = new();

		UndoHistory oldest = tracker.CreateHistory("oldest");
		UndoHistory middle = tracker.CreateHistory("middle", new UndoHistoryOptions { Dispatcher = ofMiddle });
		UndoHistory newest = tracker.CreateHistory("newest", new UndoHistoryOptions { Dispatcher = ofNewest });

		tracker.RecordSpanning(new RecordingUndoEntry("rename"), [newest, middle, oldest]);

		Assert.AreEqual(UndoOutcome.Applied, (await newest.UndoAsync(Token)).Outcome);
		Assert.IsGreaterThan(0, ofMiddle.Calls);
		Assert.AreEqual(0, ofNewest.Calls);
	}

	// Each call of the entries goes on on a pool thread, and the next one starts on the window thread all the same.
	[TestMethod]
	public async Task TheEntriesOfAGroupWithoutADispatcher_StartOnTheThreadOfTheCaller_WhereverTheOneBeforeEnded()
	{
		using DedicatedThreadDispatcher thread = new();

		IUiDispatcher window = thread;
		UndoTracker tracker = new();
		UndoHistory history = tracker.CreateHistory("level");
		List<bool> isOnWindowThread = [];

		using (tracker.BeginGroup("batch"))
		{
			history.Record(new WanderingUndoEntry(Note));
			history.Record(new WanderingUndoEntry(Note));
		}

		await await window.InvokeAsync(
			async () =>
			{
				_ = await history.UndoAsync(Token);
				_ = await history.RedoAsync(Token);
			},
			Token
		);

		Assert.HasCount(8, isOnWindowThread);
		Assert.IsTrue(isOnWindowThread.TrueForAll(isThere => isThere));

		void Note()
		{
			lock (isOnWindowThread)
				isOnWindowThread.Add(window.CheckAccess());
		}
	}

	[TestMethod]
	public async Task AnUndoStartedWithoutTheExecutionContext_KnowsWhatItsEntryRecordsAfterAnAwait_AndKeepsTheFlowSuppressed()
	{
		UndoHistory history = new UndoTracker().CreateHistory("level");
		Task<UndoResult> run;

		history.Record(
			UndoEntryFactory.Create(
				"move",
				async _ =>
				{
					await Task.Delay(TimeSpan.FromMilliseconds(1), Token).ConfigureAwait(false);
					history.Record(new RecordingUndoEntry("part of the undo"));
				},
				_ => ValueTask.CompletedTask
			)
		);

		using (ExecutionContext.SuppressFlow())
		{
			run = history.UndoAsync(Token).AsTask();
			Assert.IsTrue(ExecutionContext.IsFlowSuppressed());
		}

		Assert.AreEqual(UndoOutcome.Applied, (await run).Outcome);
		Assert.IsEmpty(history.UndoSteps);
	}

	[TestMethod]
	public async Task WorkThatADispatcherThreadDoesWhileAnEntryWaits_IsNoPartOfTheRun()
	{
		using FakePumpDispatcher window = new();

		UndoHistory history = new UndoTracker().CreateHistory("level", new UndoHistoryOptions { Dispatcher = window });
		GatedUndoEntry gated = new("move") { Places = UndoPlaces.Of("r1") };

		history.Record(gated);

		Task<UndoResult> run = history.UndoAsync(Token).AsTask();
		await gated.UndoStarted.WaitAsync(s_timeout, Token);

		await window.InvokeAsync(() => history.Record(new RecordingUndoEntry("own") { Places = UndoPlaces.Of("r2"), Author = "bob" }), Token);

		gated.ReleaseUndo();
		_ = await run.WaitAsync(s_timeout, Token);

		Assert.AreEqual("own", UndoTestHost.Show(history.UndoSteps));
	}

	/// <summary>A dispatcher that runs each call at once, or does with it what the test says.</summary>
	private sealed class ScriptedDispatcher : IUiDispatcher
	{
		public bool HasAccess { get; init; }

		public Action<Action>? OnCall { get; init; }

		public int Calls { get; private set; }

		public bool CheckAccess() => HasAccess;

		public void VerifyAccess() => throw new NotSupportedException();

		public void Invoke(Action callback) => Run(callback);

		public TResult Invoke<TResult>(Func<TResult> callback) => throw new NotSupportedException();

		public Task InvokeAsync(Action callback, CancellationToken cancellationToken = default)
		{
			Run(callback);
			return Task.CompletedTask;
		}

		public void Post(Action callback, UiDispatcherPriority priority = UiDispatcherPriority.Normal) => Run(callback);

		public IDisposable Schedule(TimeSpan delay, Action callback) => throw new NotSupportedException();

		private void Run(Action callback)
		{
			Calls++;
			(OnCall ?? (call => call()))(callback);
		}
	}

	/// <summary>An entry that notes where each call starts and ends it on another thread.</summary>
	private sealed class WanderingUndoEntry(Action note) : IUndoEntry
	{
		public string Description => "wandering";

		public async ValueTask<UndoReadiness> CheckUndoAsync(CancellationToken cancellationToken)
		{
			await WanderAsync().ConfigureAwait(false);
			return UndoReadiness.Ready;
		}

		public async ValueTask<UndoReadiness> CheckRedoAsync(CancellationToken cancellationToken)
		{
			await WanderAsync().ConfigureAwait(false);
			return UndoReadiness.Ready;
		}

		public async ValueTask UndoAsync(CancellationToken cancellationToken) => await WanderAsync().ConfigureAwait(false);

		public async ValueTask RedoAsync(CancellationToken cancellationToken) => await WanderAsync().ConfigureAwait(false);

		private async Task WanderAsync()
		{
			note();
			await Task.Delay(TimeSpan.FromMilliseconds(1)).ConfigureAwait(false);
		}
	}
}
