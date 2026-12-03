using Nickelony.Toolkit.Commands.Testing;

namespace Nickelony.Toolkit.Commands.Tests;

public sealed partial class CommandRunnerTests
{
	[TestMethod]
	public void RaiseCommandStateChanged_WithoutADispatcher_RaisesOnTheThreadOfTheCaller()
	{
		CommandRunner runner = CreateRunner(options: null);
		List<(string? CommandId, int ThreadId)> raised = [];

		EventHandler<CommandStateChangedEventArgs> handler = (_, e) => raised.Add((e.CommandId, Environment.CurrentManagedThreadId));

		runner.CommandStateChanged += handler;

		runner.RaiseCommandStateChanged("file.save");
		runner.RaiseCommandStateChanged();

		Assert.AreSequenceEqual(["file.save", null], raised.Select(entry => entry.CommandId));
		Assert.IsTrue(raised.All(entry => entry.ThreadId == Environment.CurrentManagedThreadId));
	}

	[TestMethod]
	public void RaiseCommandStateChanged_FromAnotherThread_RaisesOnTheDispatcherThread()
	{
		using var dispatcher = new FakeThreadDispatcher();
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		using var raised = new ManualResetEventSlim();
		int raisedOn = 0;

		runner.CommandStateChanged += (_, _) =>
		{
			raisedOn = Environment.CurrentManagedThreadId;
			raised.Set();
		};

		runner.RaiseCommandStateChanged("file.save");

		Assert.IsTrue(raised.Wait(TimeSpan.FromSeconds(5.0)));
		Assert.AreEqual(dispatcher.ThreadId, raisedOn);
	}

	[TestMethod]
	public void RaiseCommandStateChanged_ASubscriberThatThrows_ReachesTheFaultReporterAndSkipsNoOtherSubscriber()
	{
		List<Exception> faults = [];
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { ReportFault = faults.Add });
		int seen = 0;

		runner.CommandStateChanged += (_, _) => throw new InvalidOperationException("boom");
		runner.CommandStateChanged += (_, _) => seen++;

		runner.RaiseCommandStateChanged();

		Assert.AreEqual(1, seen);
		Assert.HasCount(1, faults);
	}

	[TestMethod]
	public void RaiseCommandStateChanged_WithADispatcherThatRefuses_DoesNotThrow()
	{
		using var dispatcher = new FakeThreadDispatcher { RefusesWork = true };
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });

		runner.CommandStateChanged += (_, _) => { };

		runner.RaiseCommandStateChanged();
	}
}
