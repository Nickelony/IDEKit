namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task InvokeOnHandlerThreadAsync_WithADispatcher_RunsTheCallbackOnItsThread()
	{
		using var dispatcher = new FakeThreadDispatcher();

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		int callbackThread = 0;

		await Task.Run(() => runner.InvokeOnHandlerThreadAsync(() => callbackThread = Environment.CurrentManagedThreadId));

		Assert.AreEqual(dispatcher.ThreadId, callbackThread);
	}

	[TestMethod]
	public async Task InvokeOnHandlerThreadAsync_WithoutADispatcher_RunsTheCallbackOnTheCallingThread()
	{
		CommandRunner runner = CreateRunner(CommandRunnerOptions.Default);
		int callbackThread = 0;

		await runner.InvokeOnHandlerThreadAsync(() => callbackThread = Environment.CurrentManagedThreadId);

		Assert.AreEqual(Environment.CurrentManagedThreadId, callbackThread);
	}

	[TestMethod]
	public void PostToHandlerThread_WithADispatcher_QueuesTheCallbackBehindTheTurnThatIsRunning()
	{
		using var dispatcher = new FakeThreadDispatcher();

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		using var held = new ManualResetEventSlim();

		_ = dispatcher.InvokeAsync(() => held.Wait(TimeSpan.FromSeconds(10)));

		int callbackThread = 0;

		runner.PostToHandlerThread(() => callbackThread = Environment.CurrentManagedThreadId);

		Assert.AreEqual(0, callbackThread, "The callback waits for the turn that runs.");

		held.Set();
		dispatcher.InvokeAsync(() => { }).GetAwaiter().GetResult();

		Assert.AreEqual(dispatcher.ThreadId, callbackThread);
	}

	[TestMethod]
	public void PostToHandlerThread_WithoutADispatcher_RunsTheCallbackAtOnceOnTheCallingThread()
	{
		CommandRunner runner = CreateRunner(CommandRunnerOptions.Default);
		int callbackThread = 0;

		runner.PostToHandlerThread(() => callbackThread = Environment.CurrentManagedThreadId);

		Assert.AreEqual(Environment.CurrentManagedThreadId, callbackThread);
		Assert.ThrowsExactly<ArgumentNullException>(() => runner.PostToHandlerThread(null!));
	}

	[TestMethod]
	public async Task InvokeOnHandlerThreadAsync_ACallbackThatThrows_FaultsTheTaskOnEitherPath()
	{
		using var dispatcher = new FakeThreadDispatcher();

		CommandRunner with = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		CommandRunner without = CreateRunner(CommandRunnerOptions.Default);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			with.InvokeOnHandlerThreadAsync(() => throw new InvalidOperationException("with"))
		);

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() =>
			without.InvokeOnHandlerThreadAsync(() => throw new InvalidOperationException("without"))
		);

		Assert.ThrowsExactly<ArgumentNullException>(() => without.InvokeOnHandlerThreadAsync(null!));
	}

	[TestMethod]
	public async Task InvokeOnHandlerThreadAsync_WithATokenCanceledBeforeTheCall_CancelsTheTaskAndSkipsTheCallbackOnEitherPath()
	{
		using var dispatcher = new FakeThreadDispatcher();
		using var canceled = new CancellationTokenSource();

		await canceled.CancelAsync();

		CommandRunner with = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		CommandRunner without = CreateRunner(CommandRunnerOptions.Default);
		int calls = 0;

		await Assert.ThrowsAsync<TaskCanceledException>(() => with.InvokeOnHandlerThreadAsync(() => calls++, canceled.Token));
		await Assert.ThrowsAsync<TaskCanceledException>(() => without.InvokeOnHandlerThreadAsync(() => calls++, canceled.Token));

		Assert.AreEqual(0, calls);
		Assert.AreEqual(0, dispatcher.MarshaledCalls, "The dispatcher got the token and queued nothing.");
	}

	[TestMethod]
	public async Task InvokeOnHandlerThreadAsync_WithATokenCanceledWhileTheDispatcherIsBusy_CancelsTheTaskAndSkipsTheCallback()
	{
		using var dispatcher = new FakeThreadDispatcher();
		using var held = new ManualResetEventSlim();
		using var cancellation = new CancellationTokenSource();

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });

		_ = dispatcher.InvokeAsync(() => held.Wait(TimeSpan.FromSeconds(10)));

		int calls = 0;

		Task queued = Task.Run(() => runner.InvokeOnHandlerThreadAsync(() => calls++, cancellation.Token));

		await TestPolling.UntilAsync(() => dispatcher.MarshaledCalls == 2, TimeSpan.FromSeconds(10));

		await cancellation.CancelAsync();
		await Assert.ThrowsAsync<TaskCanceledException>(() => queued.WaitAsync(TimeSpan.FromSeconds(10)));

		held.Set();
		await dispatcher.InvokeAsync(() => { });

		Assert.AreEqual(0, calls, "The dispatcher thread skipped the callback of the canceled call.");
	}

	[TestMethod]
	public async Task InvokeOnHandlerThreadAsync_ADispatcherThatRefusesWork_FaultsTheTaskAndNeverRunsTheCallback()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		bool ran = false;

		await Assert.ThrowsExactlyAsync<InvalidOperationException>(() => runner.InvokeOnHandlerThreadAsync(() => ran = true));

		Assert.IsFalse(ran);
	}

	[TestMethod]
	public async Task RunAsync_FromABackgroundThread_StartsTheHandlerOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var history = new RecordingUndoHistory();

		int callerThread = 0;
		int handlerThread = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					handlerThread = Environment.CurrentManagedThreadId;
					return Task.FromResult(1);
				}
			)
		);

		CommandRunResult result = await Task.Run(() =>
		{
			callerThread = Environment.CurrentManagedThreadId;
			return runner.RunAsync(TestCommands.Request("view.reset"));
		});

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(dispatcher.ThreadId, handlerThread);
		Assert.AreNotEqual(dispatcher.ThreadId, callerThread);
		Assert.AreEqual(dispatcher.ThreadId, history.Scopes[0].OpenedOnThread);
		Assert.AreEqual(dispatcher.ThreadId, history.Scopes[0].ClosedOnThread);

		Assert.AreEqual(
			1,
			dispatcher.MarshaledCalls,
			"A handler that completes at once needs one visit to the dispatcher thread, which also closes the undo step."
		);
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatResumesOffTheDispatcherThread_StillClosesTheUndoStepOnIt()
	{
		using var dispatcher = new FakeThreadDispatcher();
		var history = new RecordingUndoHistory();

		int handlerEndedOn = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				async (_, cancellationToken) =>
				{
					await Task.Delay(10, cancellationToken).ConfigureAwait(false);

					handlerEndedOn = Environment.CurrentManagedThreadId;

					return 1;
				}
			)
		);

		CommandRunResult result = await Task.Run(() => runner.RunAsync(TestCommands.Request("view.reset")));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreNotEqual(dispatcher.ThreadId, handlerEndedOn);
		Assert.AreEqual(dispatcher.ThreadId, history.Scopes[0].OpenedOnThread);
		Assert.AreEqual(dispatcher.ThreadId, history.Scopes[0].ClosedOnThread);
		Assert.AreEqual(2, dispatcher.MarshaledCalls, "A handler that ends elsewhere needs a second visit to close the undo step where it opened.");
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatAwaitsOnTheCapturedContext_ResumesOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();
		int resumedOn = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher },

			TestCommands.Parameterless(
				"view.reset",

				async (_, _) =>
				{
					await Task.Yield();

					resumedOn = Environment.CurrentManagedThreadId;

					return 1;
				}
			)
		);

		CommandRunResult result = await Task.Run(() => runner.RunAsync(TestCommands.Request("view.reset")));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(dispatcher.ThreadId, resumedOn);
	}

	[TestMethod]
	public async Task RunAsync_WithNoDispatcher_StartsTheHandlerOnTheCallingThread()
	{
		int handlerThread = 0;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					handlerThread = Environment.CurrentManagedThreadId;
					return Task.FromResult(1);
				}
			)
		);

		int callerThread = Environment.CurrentManagedThreadId;

		await runner.RunAsync(TestCommands.Request("view.reset"));

		Assert.AreEqual(callerThread, handlerThread);
	}

	[TestMethod]
	public void RunAsync_WithNoDispatcherAndAHandlerThatNeverAwaits_ReturnsACompletedTaskBeforeTheCallEnds()
	{
		int runs = 0;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					runs++;
					return Task.FromResult(7);
				}
			)
		);

		Task<CommandRunResult> run = runner.RunAsync(TestCommands.Request("view.reset"));

		Assert.IsTrue(run.IsCompleted, "A caller that cannot await reads the result of the run at once.");
		Assert.AreEqual(1, runs);
		Assert.AreEqual(CommandRunOutcome.Completed, run.Result.Outcome);
		Assert.AreEqual("7", run.Result.Value?.GetRawText());
	}

	[TestMethod]
	public void RunAsync_WithNoDispatcherAndAHandlerThatThrowsAtOnce_ReturnsACompletedTaskThatHoldsTheException()
	{
		var thrown = new InvalidOperationException("The view is gone.");

		CommandRunner runner = CreateRunner(null, TestCommands.Parameterless("view.reset", (_, _) => throw thrown));

		Task<CommandRunResult> run = runner.RunAsync(TestCommands.Request("view.reset"));

		Assert.IsTrue(run.IsCompleted);
		Assert.AreEqual(CommandRunOutcome.Failed, run.Result.Outcome);
		Assert.AreSame(thrown, run.Result.Exception);
	}

	[TestMethod]
	public async Task RunAsync_FromTheDispatcherThread_RunsInlineWithoutMarshalingOrBlocking()
	{
		using var dispatcher = new FakeThreadDispatcher();
		var history = new RecordingUndoHistory();

		int handlerThread = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					handlerThread = Environment.CurrentManagedThreadId;
					return Task.FromResult(1);
				}
			)
		);

		// A caller that blocks the dispatcher thread on a run that completes inline would deadlock if the runner marshaled to the thread it is on.
		Task<CommandRunResult> blocking = dispatcher.StartAsync(() =>
			Task.FromResult(runner.RunAsync(TestCommands.Request("view.reset")).GetAwaiter().GetResult())
		);

		CommandRunResult result = await blocking.WaitAsync(TestPolling.DefaultTimeout);

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(dispatcher.ThreadId, handlerThread);
		Assert.AreEqual(1, dispatcher.MarshaledCalls, "Only the operation that started the run was marshaled, and the run itself was not.");
		Assert.AreSequenceEqual(["open view.reset", "close view.reset"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_AnAsyncRunStartedOnTheDispatcherThread_EndsThereWithoutDeadlock()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var history = new RecordingUndoHistory();
		var release = new TaskCompletionSource();

		int callerResumedOn = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				async (_, _) =>
				{
					await release.Task;
					return 1;
				}
			)
		);

		Task<CommandRunResult> run = dispatcher.StartAsync(async () =>
		{
			CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.reset"));

			callerResumedOn = Environment.CurrentManagedThreadId;

			return result;
		});

		release.SetResult();

		CommandRunResult completed = await run.WaitAsync(TestPolling.DefaultTimeout);

		Assert.AreEqual(CommandRunOutcome.Completed, completed.Outcome);
		Assert.AreEqual(dispatcher.ThreadId, callerResumedOn);
		Assert.AreEqual(dispatcher.ThreadId, history.Scopes[0].ClosedOnThread);
	}

	[TestMethod]
	public async Task RunAsync_ADispatcherThatRefusesTheWork_ReportsUnavailableAndStartsNothing()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };
		var history = new RecordingUndoHistory();

		int started = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					started++;
					return Task.FromResult(1);
				}
			)
		);

		CommandRunResult result = await Task.Run(() => runner.RunAsync(TestCommands.Request("view.reset")));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("dispatcher", result.Message);
		Assert.AreEqual(0, started);
		Assert.IsEmpty(history.Log);
	}

	[TestMethod]
	public async Task RunAsync_ADispatcherThatRefusesTheWork_EndsTheOperationWithTheRefusal()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };

		var tracker = new OperationTracker();
		List<OperationSnapshot> changes = [];

		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => changes.Add(e.Operation);

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, OperationTracker = tracker },
			TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1))
		);

		CommandRunResult result = await Task.Run(() => runner.RunAsync(TestCommands.Request("view.reset")));

		OperationSnapshot ended = changes[^1];

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreEqual(OperationState.Failed, ended.State);
		Assert.AreEqual(result.Message, ended.Message);
		Assert.IsEmpty(tracker.CaptureRunning());
	}

	[TestMethod]
	public async Task RunAsync_ADispatcherThatRefusesTheClosingVisit_ReportsTheResultAndStillClosesTheUndoStep()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var history = new RecordingUndoHistory();
		var running = new TaskCompletionSource();
		var release = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				async (_, _) =>
				{
					running.SetResult();
					await release.Task.ConfigureAwait(false);

					return 6;
				}
			)
		);

		Task<CommandRunResult> pending = Task.Run(() => runner.RunAsync(TestCommands.Request("view.reset")));

		await running.Task;

		// The handler began on the dispatcher thread; the dispatcher shuts down before the handler ends.
		dispatcher.RefusesWork = true;
		release.SetResult();

		CommandRunResult result = await pending;

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(6, result.Value?.GetInt32());
		Assert.AreSequenceEqual(["open view.reset", "close view.reset"], history.Log);
		Assert.AreEqual(1, history.Scopes[0].Disposals);
	}

	[TestMethod]
	public async Task RunAsync_ConcurrentRuns_EachGetTheirOwnAnswerAndTheirOwnUndoStepOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var history = new RecordingUndoHistory();
		var release = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, BeginUndoGroup = history.Factory },

			TestCommands.WithHandler(
				"rooms.rotate",

				async (arguments, _, _) =>
				{
					await release.Task.ConfigureAwait(false);
					return new TestCommands.RoomList([arguments.QuarterTurns]);
				}
			)
		);

		Task<CommandRunResult>[] runs =
		[
			.. Enumerable
				.Range(0, 24)
				.Select(turn => Task.Run(() => runner.RunAsync(TestCommands.Request("rooms.rotate", $$"""{"quarterTurns":{{turn}}}""")))),
		];

		// Every run has opened its undo step before any handler ends, so the steps overlap.
		await TestPolling.UntilAsync(() => history.Scopes.Count == runs.Length, TestPolling.DefaultTimeout, "Not every run opened its undo step.");

		release.SetResult();

		CommandRunResult[] results = await Task.WhenAll(runs);

		for (int turn = 0; turn < results.Length; turn++)
		{
			Assert.AreEqual(CommandRunOutcome.Completed, results[turn].Outcome);
			Assert.AreEqual($$"""{"rooms":[{{turn}}]}""", results[turn].Value?.GetRawText());
		}

		Assert.HasCount(runs.Length, history.Scopes);

		Assert.IsTrue(
			history.Scopes.All(scope =>
				scope.Disposals == 1 && scope.OpenedOnThread == dispatcher.ThreadId && scope.ClosedOnThread == dispatcher.ThreadId
			)
		);
	}

	[TestMethod]
	public async Task RunAsync_ConcurrentRunsWithNoDispatcher_DoNotInterfere()
	{
		var release = new TaskCompletionSource();
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { BeginUndoGroup = history.Factory },

			TestCommands.WithHandler(
				"rooms.rotate",

				async (arguments, _, _) =>
				{
					await release.Task.ConfigureAwait(false);
					return new TestCommands.RoomList([arguments.QuarterTurns]);
				}
			)
		);

		Task<CommandRunResult>[] runs =
		[
			.. Enumerable
				.Range(0, 24)
				.Select(turn => Task.Run(() => runner.RunAsync(TestCommands.Request("rooms.rotate", $$"""{"quarterTurns":{{turn}}}""")))),
		];

		await TestPolling.UntilAsync(() => history.Scopes.Count == runs.Length, TestPolling.DefaultTimeout, "Not every run opened its undo step.");

		release.SetResult();

		CommandRunResult[] results = await Task.WhenAll(runs);

		for (int turn = 0; turn < results.Length; turn++)
			Assert.AreEqual($$"""{"rooms":[{{turn}}]}""", results[turn].Value?.GetRawText());

		Assert.IsTrue(history.Scopes.All(scope => scope.Disposals == 1));
	}
}
