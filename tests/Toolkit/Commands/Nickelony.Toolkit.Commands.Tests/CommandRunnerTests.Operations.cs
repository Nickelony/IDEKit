namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_WithATracker_TracksTheRunAsAnOperationThatEndsWithItsOutcome()
	{
		var tracker = new OperationTracker();
		List<OperationSnapshot> changes = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => changes.Add(e.Operation);

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { OperationTracker = tracker },
			TestCommands.Rotate(() => s_noSelection),
			TestCommands.WithHandler("rooms.fail", (_, _, _) => throw new InvalidOperationException("The level is locked."))
		);

		await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));
		await runner.RunAsync(TestCommands.Request("rooms.fail", """{"quarterTurns":1}"""));

		Assert.AreSequenceEqual(
			[OperationState.Running, OperationState.Completed, OperationState.Running, OperationState.Failed],
			[.. changes.Select(change => change.State)]
		);

		Assert.AreEqual("The level is locked.", changes[3].Message);
		Assert.IsEmpty(tracker.CaptureRunning());
	}

	[TestMethod]
	public async Task RunAsync_ACancelRequestOfTheTracker_CancelsTheTokenOfTheHandlerAndEndsTheOperationAsCanceled()
	{
		var tracker = new OperationTracker();
		var handlerStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		List<OperationState> states = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => states.Add(e.Operation.State);

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { OperationTracker = tracker },

			TestCommands.WithHandler(
				"rooms.long",

				async (_, _, cancellationToken) =>
				{
					handlerStarted.SetResult();
					await Task.Delay(Timeout.Infinite, cancellationToken).ConfigureAwait(false);

					return new TestCommands.RoomList([1]);
				}
			)
		);

		Task<CommandRunResult> run = runner.RunAsync(TestCommands.Request("rooms.long", """{"quarterTurns":1}"""));
		await handlerStarted.Task;

		OperationSnapshot running = tracker.CaptureRunning().Single();

		Assert.IsTrue(running.IsCancelable);
		Assert.IsTrue(tracker.RequestCancel(running.Id));

		CommandRunResult result = await run;

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
		Assert.AreSequenceEqual([OperationState.Running, OperationState.Canceled], states);
	}

	[TestMethod]
	public async Task RunAsync_TheOperationTakesTheTitleOfTheCommandOrItsId()
	{
		var tracker = new OperationTracker();
		List<string> titles = [];
		tracker.OperationChanged += (object? _, OperationChangedEventArgs e) => titles.Add(e.Operation.Title);

		CommandRunner runner = CreateRunner(new CommandRunnerOptions { OperationTracker = tracker }, TestCommands.Rotate(() => s_noSelection));

		await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));

		string expected = runner.Catalog.TryGetDescriptor("rooms.rotate", out CommandDescriptor? descriptor) ? descriptor.Title ?? descriptor.Id : "";

		Assert.AreEqual(expected, titles[0]);
	}

	[TestMethod]
	public async Task CommandRunStarted_IsRaisedOnceBeforeTheHandlerWithTheOperationId_AndNotForARunThatNeverReachedItsHandler()
	{
		var tracker = new OperationTracker();

		List<CommandRunStartedEventArgs> started = [];
		bool handlerRanBeforeEvent = false;
		int handlerRuns = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { OperationTracker = tracker },

			TestCommands.WithHandler(
				"rooms.count",

				(_, _, _) =>
				{
					handlerRuns++;
					return Task.FromResult(new TestCommands.RoomList([1]));
				}
			)
		);

		runner.CommandRunStarted += (_, e) =>
		{
			handlerRanBeforeEvent |= handlerRuns > 0;
			started.Add(e);
		};

		await runner.RunAsync(TestCommands.Request("rooms.count", """{"quarterTurns":1}"""));
		await runner.RunAsync(TestCommands.Request("rooms.missing"));

		Assert.HasCount(1, started);
		Assert.IsFalse(handlerRanBeforeEvent);
		Assert.AreEqual("rooms.count", started[0].Request.CommandId);
		Assert.IsNotNull(started[0].OperationId);
	}

	[TestMethod]
	public async Task CommandRunStarted_WithoutATracker_CarriesNoOperationId_AndASubscriberThatThrowsChangesNoRun()
	{
		List<Exception> faults = [];
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { ReportFault = faults.Add }, TestCommands.Rotate(() => s_noSelection));
		List<long?> ids = [];

		runner.CommandRunStarted += (_, _) => throw new InvalidOperationException("A bad subscriber.");
		runner.CommandRunStarted += (_, e) => ids.Add(e.OperationId);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1,"rooms":[2]}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreSequenceEqual([(long?)null], ids);
		Assert.HasCount(1, faults);
	}
}
