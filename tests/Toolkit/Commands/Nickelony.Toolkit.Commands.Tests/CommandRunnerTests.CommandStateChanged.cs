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
	[DataRow(null)]
	[DataRow(false)]
	[DataRow(true)]
	public void RaiseCommandStateChanged_InTheFlowOfAnotherCaller_LetsTheSubscriberReadTheOneOfTheRunner(bool? carriesTheContext)
	{
		using FakeThreadDispatcher? dispatcher = carriesTheContext is { } carries ? new FakeThreadDispatcher { RunsInCallerContext = carries } : null;
		using ManualResetEventSlim raised = new();

		AsyncLocal<string?> caller = new() { Value = "person" };
		CommandRunner runner = CreateRunner(new CommandRunnerOptions { Dispatcher = dispatcher });
		string? seen = null;

		runner.CommandStateChanged += (_, _) =>
		{
			seen = caller.Value;
			caller.Value = "surface";
			raised.Set();
		};

		caller.Value = "assistant";
		runner.RaiseCommandStateChanged();

		Assert.IsTrue(raised.Wait(TimeSpan.FromSeconds(5.0)));
		Assert.AreEqual("person", seen);
		Assert.AreEqual("assistant", caller.Value);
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
