namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	// One command for each way a run can end, so a test can drive every outcome through the same runner.
	private static CommandDescriptor[] OutcomeCommands(Func<IReadOnlyList<int>> selection)
	{
		return
		[
			TestCommands.Rotate(selection),
			TestCommands.WithHandler("rooms.fail", (_, _, _) => throw new InvalidOperationException("The level is locked.")),

			TestCommands.WithHandler(
				"rooms.late",

				async (_, _, cancellationToken) =>
				{
					await Task.Delay(10, cancellationToken).ConfigureAwait(false);
					return new TestCommands.RoomList([1]);
				}
			),
		];
	}

	// The request and the token of each outcome: completed, unavailable, invalid arguments, not found, failed and canceled before the start.
	private static (string Name, CommandRunRequest Request, bool Canceled)[] OutcomeRequests()
	{
		return
		[
			("completed", TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""), false),
			("unavailable", TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""), false),
			("invalid arguments", TestCommands.Request("rooms.rotate", """{"quarterTurns":"x"}"""), false),
			("not found", TestCommands.Request("rooms.missing"), false),
			("failed", TestCommands.Request("rooms.fail", """{"quarterTurns":1}"""), false),
			("late completion", TestCommands.Request("rooms.late", """{"quarterTurns":1}"""), false),
			("canceled", TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""), true),
		];
	}

	[TestMethod]
	public async Task CommandRunCompleted_ForEveryOutcome_IsRaisedOnceWithTheRequestAndTheResultThatTheRunReturns()
	{
		CommandRunner runner = CreateRunner(null, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		List<CommandRunResult> returned = [];
		List<CommandRunRequest> sent = [];

		foreach ((_, CommandRunRequest request, bool canceled) in OutcomeRequests())
		{
			using var source = new CancellationTokenSource();

			if (canceled)
				await source.CancelAsync();

			sent.Add(request);
			returned.Add(await runner.RunAsync(request, source.Token));
		}

		CommandRunOutcome[] outcomes =
		[
			CommandRunOutcome.Completed,
			CommandRunOutcome.Unavailable,
			CommandRunOutcome.InvalidArguments,
			CommandRunOutcome.NotFound,
			CommandRunOutcome.Failed,
			CommandRunOutcome.Completed,
			CommandRunOutcome.Canceled,
		];

		Assert.HasCount(outcomes.Length, log.Entries);

		for (int index = 0; index < outcomes.Length; index++)
		{
			RecordingCommandRunCompletedLog.Entry entry = log.Entries[index];

			Assert.AreEqual(outcomes[index], returned[index].Outcome);
			Assert.AreSame(runner, entry.Sender);
			Assert.AreSame(sent[index], entry.Request);
			Assert.AreSame(returned[index], entry.Result);
		}
	}

	[TestMethod]
	public async Task CommandRunCompleted_IsRaisedBeforeTheTaskOfTheRunCompletes()
	{
		CommandRunner runner = CreateRunner(null, OutcomeCommands(() => s_noSelection));
		List<string> order = [];

		runner.CommandRunCompleted += (_, e) => order.Add($"ran {e.Result.Outcome}");

		await runner.RunAsync(TestCommands.Request("rooms.late", """{"quarterTurns":1}"""));
		order.Add("returned");

		Assert.AreSequenceEqual(["ran Completed", "returned"], order);
	}

	[TestMethod]
	public async Task CommandRunCompleted_IsRaisedAfterTheUndoStepClosed()
	{
		var history = new RecordingUndoHistory();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { BeginUndoGroup = history.Factory }, OutcomeCommands(() => [1]));

		runner.CommandRunCompleted += (_, e) => history.Note($"ran {e.Request.CommandId}");

		await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreSequenceEqual(["open rooms.rotate", "close rooms.rotate", "ran rooms.rotate"], history.Log);
	}

	[TestMethod]
	public async Task CommandRunCompleted_WithADispatcher_IsRaisedOnItsThreadForEveryOutcome()
	{
		using var dispatcher = new FakeThreadDispatcher();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher }, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		foreach ((_, CommandRunRequest request, bool canceled) in OutcomeRequests())
		{
			using var source = new CancellationTokenSource();

			if (canceled)
				await source.CancelAsync();

			// The caller is a pool thread, as a bridge is, so the event must move to the dispatcher thread by itself.
			CommandRunRequest sent = request;
			CancellationToken token = source.Token;

			await Task.Run(() => runner.RunAsync(sent, token));
		}

		Assert.HasCount(OutcomeRequests().Length, log.Entries);

		string[] elsewhere =
		[
			.. log.Entries.Where(entry => entry.ThreadId != dispatcher.ThreadId).Select(entry => $"{entry.Request} ended {entry.Result.Outcome}"),
		];

		Assert.IsEmpty(elsewhere, "These runs raised CommandRunCompleted off the dispatcher thread: " + string.Join("; ", elsewhere));
	}

	[TestMethod]
	public async Task CommandRunCompleted_WithADispatcher_ARunFromTheKeyPathRaisesItOnTheDispatcherThreadToo()
	{
		using var dispatcher = new FakeThreadDispatcher();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher }, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		await Task.Run(() => runner.Start(TestCommands.Request("rooms.fail", """{"quarterTurns":1}""")));
		await Task.Run(() => runner.Start(TestCommands.Request("rooms.missing")));
		await log.WaitForAsync(2);

		Assert.IsTrue(log.Entries.All(entry => entry.ThreadId == dispatcher.ThreadId));
		Assert.AreSequenceEqual([CommandRunOutcome.NotFound, CommandRunOutcome.Failed], log.Entries.Select(entry => entry.Result.Outcome).Order());
	}

	[TestMethod]
	public async Task CommandRunCompleted_WithNoDispatcher_IsRaisedOnTheThreadThatFinishedTheRun()
	{
		CommandRunner runner = CreateRunner(null, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);
		int callerThread = Environment.CurrentManagedThreadId;

		await runner.RunAsync(TestCommands.Request("rooms.missing"));
		await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));
		await runner.RunAsync(TestCommands.Request("rooms.fail", """{"quarterTurns":1}"""));

		Assert.HasCount(3, log.Entries);

		Assert.IsTrue(
			log.Entries.All(entry => entry.ThreadId == callerThread),
			"A run that ends without awaiting is finished on the thread that called."
		);
	}

	[TestMethod]
	public async Task CommandRunCompleted_ARunWhoseDispatcherRefusesIt_IsRaisedOnceOnTheCallingSide()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher }, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		CommandRunResult result = await Task.Run(() => runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}""")));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.HasCount(1, log.Entries);
		Assert.AreSame(result, log.Entries[0].Result);
		Assert.AreNotEqual(dispatcher.ThreadId, log.Entries[0].ThreadId);
	}

	[TestMethod]
	public async Task CommandRunCompleted_ARunWhoseDispatcherRefusesTheClosingVisit_IsRaisedOnceOnTheThreadThatFinishedIt()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var running = new TaskCompletionSource();
		var release = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher },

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

		var log = new RecordingCommandRunCompletedLog(runner);

		Task<CommandRunResult> pending = Task.Run(() => runner.RunAsync(TestCommands.Request("view.reset")));

		await running.Task;

		dispatcher.RefusesWork = true;
		release.SetResult();

		CommandRunResult result = await pending;

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.HasCount(1, log.Entries);
		Assert.AreNotEqual(dispatcher.ThreadId, log.Entries[0].ThreadId);
	}

	[TestMethod]
	public async Task CommandRunCompleted_ASubscriberThatThrows_ChangesNoResultAndSkipsNoOtherSubscriber()
	{
		var faults = new List<Exception>();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { ReportFault = faults.Add }, OutcomeCommands(() => s_noSelection));
		var before = new RecordingCommandRunCompletedLog(runner);

		// The throwing subscriber sits between two recorders, so each side proves the event went on.
		runner.CommandRunCompleted += static (_, _) => throw new InvalidOperationException("The log panel is gone.");

		var behind = new RecordingCommandRunCompletedLog(runner);
		CommandRunResult completed = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));

		runner.Start(TestCommands.Request("rooms.missing"));

		Assert.AreEqual(CommandRunOutcome.Completed, completed.Outcome);
		Assert.AreEqual("""{"rooms":[2]}""", completed.Value?.GetRawText());
		Assert.HasCount(2, before.Entries, "The subscriber before the throwing one still hears every run.");
		Assert.HasCount(2, behind.Entries, "The subscriber after the throwing one still hears every run.");
		Assert.AreSame(completed, behind.Entries[0].Result);

		Assert.HasCount(2, faults, "Each run reports the fault of the one subscriber that threw.");
		Assert.IsTrue(faults.TrueForAll(fault => fault is InvalidOperationException { Message: "The log panel is gone." }));
	}

	[TestMethod]
	public async Task CommandRunCompleted_AFaultReporterThatThrows_ChangesNoResultAndReachesNoCaller()
	{
		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { ReportFault = _ => throw new InvalidOperationException("The reporter is gone.") },
			OutcomeCommands(() => s_noSelection)
		);

		runner.CommandRunCompleted += static (_, _) => throw new InvalidOperationException("The log panel is gone.");

		var behind = new RecordingCommandRunCompletedLog(runner);

		CommandRunResult completed = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, completed.Outcome);
		Assert.HasCount(1, behind.Entries);
	}

	[TestMethod]
	public async Task CommandRunCompleted_ASubscriberThatThrowsWithNoFaultReporter_ChangesNoResult()
	{
		CommandRunner runner = CreateRunner(null, OutcomeCommands(() => s_noSelection));

		runner.CommandRunCompleted += static (_, _) => throw new InvalidOperationException("The log panel is gone.");

		CommandRunResult completed = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, completed.Outcome);
	}

	[TestMethod]
	public async Task CommandRunCompleted_AThrowingSubscriberOnTheKeyPath_NeverReachesTheCaller()
	{
		CommandRunner runner = CreateRunner(null, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		runner.CommandRunCompleted += static (_, _) => throw new InvalidOperationException("The log panel is gone.");

		runner.Start(TestCommands.Request("rooms.fail", """{"quarterTurns":1}"""));
		runner.Start(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));

		await log.WaitForAsync(2);

		Assert.AreEqual(CommandRunOutcome.Failed, log.Entries[0].Result.Outcome);
		Assert.AreEqual(CommandRunOutcome.Completed, log.Entries[1].Result.Outcome);
	}

	[TestMethod]
	public async Task CommandRunCompleted_ConcurrentRuns_RaiseOncePerRun()
	{
		using var dispatcher = new FakeThreadDispatcher();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher }, OutcomeCommands(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		await Task.WhenAll(
			Enumerable
				.Range(0, 24)
				.Select(turn => Task.Run(() => runner.RunAsync(TestCommands.Request("rooms.late", $$"""{"quarterTurns":{{turn}}}"""))))
		);

		Assert.HasCount(24, log.Entries);
		Assert.IsTrue(log.Entries.All(entry => entry.ThreadId == dispatcher.ThreadId));
	}

	[TestMethod]
	public async Task CommandRunCompleted_AnUnsubscribedHandler_HearsNothingMore()
	{
		CommandRunner runner = CreateRunner(null, OutcomeCommands(() => s_noSelection));
		int heard = 0;

		void Hear(object? sender, CommandRunCompletedEventArgs e) => heard++;

		runner.CommandRunCompleted += Hear;
		await runner.RunAsync(TestCommands.Request("rooms.missing"));
		runner.CommandRunCompleted -= Hear;
		await runner.RunAsync(TestCommands.Request("rooms.missing"));

		Assert.AreEqual(1, heard);
	}

	[TestMethod]
	public void CommandRunCompletedEventArgs_NullRequestOrResult_Throws()
	{
		var request = new CommandRunRequest("rooms.rotate");
		var result = new CommandRunResult(CommandRunOutcome.Completed);

		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandRunCompletedEventArgs(null!, result));
		Assert.ThrowsExactly<ArgumentNullException>(() => new CommandRunCompletedEventArgs(request, null!));
		Assert.AreSame(request, new CommandRunCompletedEventArgs(request, result).Request);
		Assert.AreSame(result, new CommandRunCompletedEventArgs(request, result).Result);
	}
}
