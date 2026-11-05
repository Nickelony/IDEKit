namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public async Task RunAsync_ATokenCanceledBeforeTheCall_ReportsCanceledAndStartsNothing()
	{
		var history = new RecordingUndoHistory();
		int started = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { UndoScopeFactory = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					started++;
					return Task.FromResult(1);
				}
			)
		);

		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.reset"), source.Token);

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, started);
		Assert.IsEmpty(history.Log);
	}

	[TestMethod]
	public async Task RunAsync_ATokenCanceledBeforeTheCall_WinsOverAnUnknownId()
	{
		CommandRunner runner = CreateRunner(options: null);

		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("missing"), source.Token);

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
	}

	[TestMethod]
	public async Task RunAsync_ATokenCanceledWhileTheRunWaitsForTheDispatcher_StartsNothing()
	{
		using var dispatcher = new FakeThreadDispatcher();

		var history = new RecordingUndoHistory();
		var blocker = new TaskCompletionSource();
		var blocked = new TaskCompletionSource();

		int started = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher, UndoScopeFactory = history.Factory },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					started++;
					return Task.FromResult(1);
				}
			)
		);

		// The dispatcher thread is busy, so the run queues behind this work and the token is canceled while it waits.
		dispatcher.Post(() =>
		{
			blocked.SetResult();
			blocker.Task.GetAwaiter().GetResult();
		});

		await blocked.Task;

		using var source = new CancellationTokenSource();
		Task<CommandRunResult> pending = runner.RunAsync(TestCommands.Request("view.reset"), source.Token);

		await source.CancelAsync();
		blocker.SetResult();

		CommandRunResult result = await pending;

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
		Assert.AreEqual(0, started);
		Assert.IsEmpty(history.Log);
	}

	[TestMethod]
	public async Task RunAsync_ATokenCanceledInsideTheHandler_ReportsCanceledAndClosesTheUndoStepOnce()
	{
		var history = new RecordingUndoHistory();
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

		Assert.AreEqual(CommandRunOutcome.Canceled, result.Outcome);
		Assert.IsNull(result.Exception);
		Assert.AreSequenceEqual(["open rooms.long", "close rooms.long"], history.Log);
		Assert.AreEqual(1, history.Scopes[0].Disposals);
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatIgnoresACanceledToken_StillCompletes()
	{
		var running = new TaskCompletionSource();
		var release = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				async (_, _) =>
				{
					running.SetResult();
					await release.Task;

					return 4;
				}
			)
		);

		using var source = new CancellationTokenSource();
		Task<CommandRunResult> pending = runner.RunAsync(TestCommands.Request("view.reset"), source.Token);

		await running.Task;
		await source.CancelAsync();

		release.SetResult();

		CommandRunResult result = await pending;

		Assert.AreEqual(CommandRunOutcome.Completed, result.Outcome);
		Assert.AreEqual(4, result.Value?.GetInt32());
	}

	[TestMethod]
	public async Task RunAsync_AHandlerThatThrowsCancellationWithoutTheTokenCanceled_ReportsFailed()
	{
		using var own = new CancellationTokenSource();
		await own.CancelAsync();

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					// A timeout of the handler's own is no cancellation by the caller.
					own.Token.ThrowIfCancellationRequested();
					return Task.FromResult(1);
				}
			)
		);

		CommandRunResult result = await runner.RunAsync(TestCommands.Request("view.reset"));

		Assert.AreEqual(CommandRunOutcome.Failed, result.Outcome);
		Assert.IsInstanceOfType<OperationCanceledException>(result.Exception);
	}
}
