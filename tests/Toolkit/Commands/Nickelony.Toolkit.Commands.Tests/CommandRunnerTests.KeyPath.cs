namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public void Start_AHandlerThatThrowsAtOnce_NeverReachesTheCaller()
	{
		int attempts = 0;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					attempts++;
					throw new InvalidOperationException("The view is gone.");
				}
			)
		);

		var log = new RecordingCommandRunCompletedLog(runner);

		runner.Start(TestCommands.Request("view.reset"));
		runner.Start(TestCommands.Request("view.reset"));

		Assert.AreEqual(2, attempts, "The first failure must not stop the runner from starting the next command.");

		// The key path has no result of its own, so the event is where it learns that both runs failed.
		Assert.HasCount(2, log.Entries);
		Assert.IsTrue(log.Entries.All(entry => entry.Result.Outcome == CommandRunOutcome.Failed));
		Assert.IsTrue(log.Entries.All(entry => entry.Result.Message == "The view is gone."));
		Assert.IsTrue(log.Entries.All(entry => entry.Result.Exception is InvalidOperationException));
	}

	[TestMethod]
	public async Task Start_AHandlerThatThrowsAfterAnAwait_NeverReachesTheCallerOrTheSynchronizationContext()
	{
		var posted = new List<Exception>();
		var thrown = new TaskCompletionSource();
		var release = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				async (_, _) =>
				{
					await release.Task.ConfigureAwait(false);
					thrown.SetResult();

					throw new InvalidOperationException("Late failure.");
				}
			)
		);

		var log = new RecordingCommandRunCompletedLog(runner);
		SynchronizationContext? previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(new CapturingSynchronizationContext(posted));

		try
		{
			runner.Start(TestCommands.Request("view.reset"));
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}

		release.SetResult();

		await thrown.Task;
		await log.WaitForAsync(1);

		Assert.AreEqual(CommandRunOutcome.Failed, log.Entries[0].Result.Outcome);
		Assert.AreEqual("Late failure.", log.Entries[0].Result.Message);

		// A fault that leaked as an unhandled exception would be posted to the context that started the run, right after the handler threw.
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsEmpty(posted, "A failure of the handler must not be rethrown on the context that started the run.");
	}

	[TestMethod]
	public async Task Start_StartsTheCommandAndReturnsBeforeAnAsyncHandlerEnds()
	{
		var running = new TaskCompletionSource();
		var release = new TaskCompletionSource();
		var ended = new TaskCompletionSource();

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				async (_, _) =>
				{
					running.SetResult();
					await release.Task.ConfigureAwait(false);
					ended.SetResult();

					return 1;
				}
			)
		);

		runner.Start(TestCommands.Request("view.reset"));

		Assert.IsTrue(running.Task.IsCompleted, "The handler must have started.");
		Assert.IsFalse(ended.Task.IsCompleted, "Run must not wait for the handler.");

		release.SetResult();

		await ended.Task.WaitAsync(TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public void Start_ASynchronousHandler_HasRunWhenTheCallReturns()
	{
		int runs = 0;

		CommandRunner runner = CreateRunner(
			null,

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					runs++;
					return Task.FromResult(1);
				}
			)
		);

		runner.Start(TestCommands.Request("view.reset"));

		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public void Start_OnTheCallingThreadOfADispatcher_RunsAHandlerInline()
	{
		var dispatcher = new FakeUiDispatcher();
		int runs = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					runs++;
					return Task.FromResult(1);
				}
			)
		);

		runner.Start(TestCommands.Request("view.reset"));

		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public async Task Start_FromAnotherThreadThanTheDispatcher_ReturnsBeforeAHandlerThatNeverAwaitsHasRun()
	{
		using var dispatcher = new FakeThreadDispatcher();
		using var busy = new ManualResetEventSlim(false);

		int runs = 0;

		CommandRunner runner = CreateRunner(
			new CommandRunnerOptions { Dispatcher = dispatcher },

			TestCommands.Parameterless(
				"view.reset",

				(_, _) =>
				{
					Interlocked.Increment(ref runs);
					return Task.FromResult(1);
				}
			)
		);

		var log = new RecordingCommandRunCompletedLog(runner);

		// The dispatcher thread is busy, as a UI thread is while it works.
		dispatcher.Post(busy.Wait);

		runner.Start(TestCommands.Request("view.reset"));

		Assert.AreEqual(
			0,
			Volatile.Read(ref runs),
			"The handler starts later on the dispatcher thread, so its effect is not there when Start returns."
		);

		Assert.IsEmpty(log.Entries);

		busy.Set();
		await log.WaitForAsync(1);

		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public void Start_AnUnknownCommandOrBadArguments_NeverReachesTheCaller()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));
		var log = new RecordingCommandRunCompletedLog(runner);

		runner.Start(TestCommands.Request("missing"));
		runner.Start(TestCommands.Request("rooms.rotate", """{"quarterTurns":"x"}"""));
		runner.Start(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));

		Assert.AreSequenceEqual(
			[CommandRunOutcome.NotFound, CommandRunOutcome.InvalidArguments, CommandRunOutcome.Unavailable],
			log.Entries.Select(entry => entry.Result.Outcome)
		);
	}

	private sealed class CapturingSynchronizationContext(List<Exception> posted) : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state)
		{
			try
			{
				d(state);
			}
			catch (Exception exception)
			{
				posted.Add(exception);
			}
		}
	}
}
