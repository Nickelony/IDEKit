namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public void Run_AHandlerThatThrowsAtOnce_NeverReachesTheCaller()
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

		runner.Run(TestCommands.Request("view.reset"));
		runner.Run(TestCommands.Request("view.reset"));

		Assert.AreEqual(2, attempts, "The first failure must not stop the runner from starting the next command.");
	}

	[TestMethod]
	public async Task Run_AHandlerThatThrowsAfterAnAwait_NeverReachesTheCallerOrTheSynchronizationContext()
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

		SynchronizationContext? previous = SynchronizationContext.Current;
		SynchronizationContext.SetSynchronizationContext(new CapturingSynchronizationContext(posted));

		try
		{
			runner.Run(TestCommands.Request("view.reset"));
		}
		finally
		{
			SynchronizationContext.SetSynchronizationContext(previous);
		}

		release.SetResult();

		await thrown.Task;

		// A fault that leaked as an unhandled exception would be posted to the context that started the run, right after the handler threw.
		await Task.Delay(TestPolling.AbsenceWindow);

		Assert.IsEmpty(posted, "A failure of the handler must not be rethrown on the context that started the run.");
	}

	[TestMethod]
	public async Task Run_StartsTheCommandAndReturnsBeforeAnAsyncHandlerEnds()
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

		runner.Run(TestCommands.Request("view.reset"));

		Assert.IsTrue(running.Task.IsCompleted, "The handler must have started.");
		Assert.IsFalse(ended.Task.IsCompleted, "Run must not wait for the handler.");

		release.SetResult();

		await ended.Task.WaitAsync(TestPolling.DefaultTimeout);
	}

	[TestMethod]
	public void Run_ASynchronousHandler_HasRunWhenTheCallReturns()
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

		runner.Run(TestCommands.Request("view.reset"));

		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public void Run_OnTheCallingThreadOfADispatcher_RunsAHandlerInline()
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

		runner.Run(TestCommands.Request("view.reset"));

		Assert.AreEqual(1, runs);
	}

	[TestMethod]
	public void Run_AnUnknownCommandOrBadArguments_NeverReachesTheCaller()
	{
		CommandRunner runner = CreateRunner(null, TestCommands.Rotate(() => s_noSelection));

		runner.Run(TestCommands.Request("missing"));
		runner.Run(TestCommands.Request("rooms.rotate", """{"quarterTurns":"x"}"""));
		runner.Run(TestCommands.Request("rooms.rotate", """{"quarterTurns":1}"""));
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
