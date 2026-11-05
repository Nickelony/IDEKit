namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_AnActionCommand_OpensTheUndoStepBeforeTheHandlerAndClosesItAfterTheHandlerEnds()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },

			TestCommands.WithHandler(
				"rooms.rotate",

				async (_, _, _) =>
				{
					history.Note("handler starts");
					await Task.Yield();
					history.Note("handler ends");

					return new TestCommands.RoomList([]);
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreSequenceEqual(["open rooms.rotate", "handler starts", "handler ends", "close rooms.rotate"], history.Log);
		Assert.AreEqual(1, history.Scopes[0].Disposals);
	}

	[TestMethod]
	public void Start_ASynchronousHandler_ClosesTheUndoStepBeforeTheCallReturns()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			TestCommands.Parameterless("view.reset", (_, _) => Task.FromResult(1))
		);

		runner.Start(TestCommands.Request("view.reset"));

		Assert.AreSequenceEqual(["open view.reset", "close view.reset"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_AQuery_OpensNoUndoStep()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			TestCommands.Parameterless("view.read", (_, _) => Task.FromResult(1), CommandKind.Query)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.read"));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.IsEmpty(history.Log);
	}

	[TestMethod]
	public async Task RunAsync_AnInteractiveCommand_OpensAnUndoStep()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			TestCommands.Parameterless("window.show", (_, _) => Task.FromResult(1), CommandKind.Interactive)
		);

		await runner.RunAsync(TestCommands.Request("window.show"));

		Assert.AreSequenceEqual(["open window.show", "close window.show"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_AFailingHandler_ClosesTheUndoStepOnce()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			TestCommands.WithHandler("rooms.rotate", (_, _, _) => throw new InvalidOperationException("Half done."))
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSequenceEqual(["open rooms.rotate", "close rooms.rotate"], history.Log);
		Assert.AreEqual(1, history.Scopes[0].Disposals);
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatReportsUnavailable_ClosesTheUndoStepOnce()
	{
		var history = new RecordingUndoHistory();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			TestCommands.Rotate(() => s_noSelection)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Unavailable, result.Outcome);
		Assert.AreSequenceEqual(["open rooms.rotate", "close rooms.rotate"], history.Log);
	}

	[TestMethod]
	public async Task RunAsync_ARunThatEndsBeforeItsHandlerStarts_OpensNoUndoStep()
	{
		var history = new RecordingUndoHistory();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { UndoScopeFactory = history.Factory }, TestCommands.Rotate(() => [1]));

		await runner.RunAsync(TestCommands.Request("missing"));
		await runner.RunAsync(TestCommands.Request("rooms.rotate"));
		await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":"x"}"""));

		Assert.IsEmpty(history.Log);
	}

	[TestMethod]
	public async Task RunAsync_AFactoryThatReturnsNull_RunsTheCommandWithNoUndoStep()
	{
		var history = new RecordingUndoHistory { OptsOut = true };
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { UndoScopeFactory = history.Factory }, TestCommands.Rotate(() => [1]));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.IsEmpty(history.Scopes);
	}

	[TestMethod]
	public async Task RunAsync_AFactoryThatThrows_ReportsFailedAndNeverStartsTheHandler()
	{
		var history = new RecordingUndoHistory { FailureOnOpen = new InvalidOperationException("The history is read-only.") };
		int started = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },

			TestCommands.WithHandler(
				"rooms.rotate",

				(_, _, _) =>
				{
					started++;
					return Task.FromResult(new TestCommands.RoomList([]));
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(history.FailureOnOpen, result.Exception);
		Assert.IsNotNull(result.Message);
		Assert.Contains("The history is read-only.", result.Message);
		Assert.AreEqual(0, started);
	}

	[TestMethod]
	public async Task RunAsync_AScopeThatThrowsWhenClosed_TurnsACompletedRunIntoFailed()
	{
		var history = new RecordingUndoHistory { FailureOnClose = new InvalidOperationException("The step is corrupt.") };
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { UndoScopeFactory = history.Factory }, TestCommands.Rotate(() => [1]));

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(history.FailureOnClose, result.Exception);
		Assert.IsNotNull(result.Message);
		Assert.Contains("The step is corrupt.", result.Message);
		Assert.AreEqual(1, history.Scopes[0].Disposals);
	}

	[TestMethod]
	public async Task RunAsync_AScopeThatThrowsWhenClosedAfterAFailure_ReportsBothFaults()
	{
		var history = new RecordingUndoHistory { FailureOnClose = new InvalidOperationException("The step is corrupt.") };
		var failure = new InvalidOperationException("Half done.");

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			TestCommands.WithHandler("rooms.rotate", (_, _, _) => throw failure)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.IsNotNull(result.Message);
		Assert.Contains("Half done.", result.Message);
		Assert.Contains("The step is corrupt.", result.Message);

		AggregateException both = Assert.IsInstanceOfType<AggregateException>(result.Exception);

		Assert.AreSequenceEqual([failure, history.FailureOnClose], both.InnerExceptions);
	}

	[TestMethod]
	public async Task RunAsync_AScopeThatThrowsWhenClosedAfterACancellation_TurnsTheRunIntoFailed()
	{
		var history = new RecordingUndoHistory { FailureOnClose = new InvalidOperationException("The step is corrupt.") };
		var running = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },

			TestCommands.WithHandler(
				"rooms.long",

				async (_, _, cancellationToken) =>
				{
					running.SetResult();
					await Task.Delay(Timeout.Infinite, cancellationToken);

					return new TestCommands.RoomList([]);
				}
			)
		);

		using var source = new CancellationTokenSource();
		Task<CommandRunResult> pending = runner.RunAsync(TestCommands.Request("rooms.long", """{"quarterTurns":1}"""), source.Token);

		await running.Task;
		await source.CancelAsync();

		CommandRunResult result = await pending;

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.AreSame(history.FailureOnClose, result.Exception);
	}

	[TestMethod]
	public async Task RunAsync_TheScopeOfAPreset_IsOpenedForThePresetNotForItsTarget()
	{
		var history = new RecordingUndoHistory();
		CommandDescriptor rotate = TestCommands.Rotate(() => [1]);

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },
			rotate,
			CommandDescriptor.Preset("rooms.rotateClockwise", rotate, new TestCommands.RotateRoomsArguments(-1))
		);

		await runner.RunAsync(TestCommands.Request("rooms.rotateClockwise"));
		await runner.RunAsync(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreSequenceEqual(["rooms.rotateClockwise", "rooms.rotate"], history.Scopes.Select(scope => scope.CommandId));
	}
}
