using Nickelony.Toolkit.Commands;
#if AVALONIA
using Nickelony.Toolkit.AsyncCoordination.Avalonia;

namespace Nickelony.Toolkit.AsyncCoordination.Avalonia.Tests;

#else
using Nickelony.Toolkit.AsyncCoordination.Wpf;

namespace Nickelony.Toolkit.AsyncCoordination.Wpf.Tests;

#endif

/// <summary>
/// Runs commands through a <see cref="CommandRunner"/> whose dispatcher is the adapter, on a thread
/// that pumps the dispatcher of the UI toolkit, as a host with no code editor does to put the handlers of an agent
/// on its UI thread.
/// </summary>
[STATestClass]
public sealed class UiDispatcherCommandRunnerTests
{
	[TestMethod]
	public void RunAsync_FromAnotherThread_RunsTheHandlerOnTheThreadThatPumpsTheDispatcher()
	{
		int pumpThreadId = Environment.CurrentManagedThreadId;
		int handlerThreadId = 0;
		int callerThreadId = 0;

		CommandRunner runner = CreateRunner(() => handlerThreadId = Environment.CurrentManagedThreadId);

		Task<CommandRunResult> run = StartOnAnotherThread(() =>
		{
			callerThreadId = Environment.CurrentManagedThreadId;
			return runner.RunAsync(new CommandRunRequest("view.reset")).GetAwaiter().GetResult();
		});

		DispatcherTestHelpers.PumpUntil(() => run.IsCompleted);

		Assert.AreEqual(CommandRunOutcome.Completed, run.GetAwaiter().GetResult().Outcome);
		Assert.AreEqual(pumpThreadId, handlerThreadId);
		Assert.AreNotEqual(pumpThreadId, callerThreadId);
	}

	[TestMethod]
	public void Start_FromAnotherThread_QueuesTheHandlerForTheThreadThatPumpsTheDispatcher()
	{
		int pumpThreadId = Environment.CurrentManagedThreadId;
		int handlerThreadId = 0;

		CommandRunOutcome? outcome = null;

		CommandRunner runner = CreateRunner(() => handlerThreadId = Environment.CurrentManagedThreadId);
		runner.CommandRunCompleted += (_, e) => outcome = e.Result.Outcome;

		StartOnAnotherThread(() =>
			{
				runner.Start(new CommandRunRequest("view.reset"));
				return true;
			})
			.GetAwaiter()
			.GetResult();

		DispatcherTestHelpers.PumpUntil(() => outcome is not null);

		Assert.AreEqual(CommandRunOutcome.Completed, outcome);
		Assert.AreEqual(pumpThreadId, handlerThreadId);
	}

	[TestMethod]
	public void RunAsync_OnThePumpThread_RunsTheHandlerInlineWithoutPumping()
	{
		int pumpThreadId = Environment.CurrentManagedThreadId;
		int handlerThreadId = 0;

		CommandRunner runner = CreateRunner(() => handlerThreadId = Environment.CurrentManagedThreadId);

		Task<CommandRunResult> run = runner.RunAsync(new CommandRunRequest("view.reset"));

		Assert.IsTrue(run.IsCompleted, "A caller on the dispatcher thread runs the handler inline, so the task is complete when the call returns.");
		Assert.AreEqual(CommandRunOutcome.Completed, run.GetAwaiter().GetResult().Outcome);
		Assert.AreEqual(pumpThreadId, handlerThreadId);
	}

	private static CommandRunner CreateRunner(Action onHandler)
	{
		var command = CommandDescriptor.Create(
			"view.reset",
			CommandKind.Action,

			(_, _) =>
			{
				onHandler();
				return Task.FromResult(1);
			}
		);

		return new CommandRunner(new CommandCatalog([command]), new CommandRunnerOptions { Dispatcher = UiDispatcher.FromCurrent() });
	}

	// A dedicated thread is genuinely off the dispatcher thread, so the call below has to cross to the pumping thread.
	private static Task<T> StartOnAnotherThread<T>(Func<T> function)
	{
		var completion = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);

		var thread = new Thread(() =>
		{
			try
			{
				completion.SetResult(function());
			}
			catch (Exception exception)
			{
				completion.SetException(exception);
			}
		});

		thread.Start();
		return completion.Task;
	}
}
