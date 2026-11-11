using Nickelony.Toolkit.Commands.Testing;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public void NotifyStateChanged_WithoutADispatcher_RaisesOnTheThreadOfTheCaller()
	{
		CommandRunner runner = CreateRunner(options: null);
		List<(string? CommandId, int ThreadId)> raised = [];

		EventHandler<StateChangedEventArgs> handler = (_, e) => raised.Add((e.CommandId, Environment.CurrentManagedThreadId));

		runner.StateChanged += handler;

		runner.NotifyStateChanged("file.save");
		runner.NotifyStateChanged();

		Assert.AreSequenceEqual(["file.save", null], raised.Select(entry => entry.CommandId));
		Assert.IsTrue(raised.All(entry => entry.ThreadId == Environment.CurrentManagedThreadId));
	}

	[TestMethod]
	public void NotifyStateChanged_FromAnotherThread_RaisesOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		using var raised = new ManualResetEventSlim();
		int raisedOn = 0;

		runner.StateChanged += (_, _) =>
		{
			raisedOn = Environment.CurrentManagedThreadId;
			raised.Set();
		};

		runner.NotifyStateChanged("file.save");

		Assert.IsTrue(raised.Wait(TimeSpan.FromSeconds(5.0)));
		Assert.AreEqual(dispatcher.ThreadId, raisedOn);
	}

	[TestMethod]
	public void NotifyStateChanged_ASubscriberThatThrows_ReachesTheFaultReporterAndSkipsNoOtherSubscriber()
	{
		List<Exception> faults = [];
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { ReportFault = faults.Add });
		int seen = 0;

		runner.StateChanged += (_, _) => throw new InvalidOperationException("boom");
		runner.StateChanged += (_, _) => seen++;

		runner.NotifyStateChanged();

		Assert.AreEqual(1, seen);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void NotifyStateChanged_WithADispatcherThatRefuses_DoesNotThrow()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });

		runner.StateChanged += (_, _) => { };

		runner.NotifyStateChanged();
	}
}
