namespace Nickelony.Toolkit.AsyncCoordination.Tests;

/// <summary>Covers the progress that posts to a dispatcher: the handler runs there, after the report returned, in order.</summary>
[TestClass]
public sealed class DispatchedProgressTests
{
	public required TestContext TestContext { get; set; }

	private CancellationToken Token => TestContext.CancellationToken;

	[TestMethod]
	public void Report_RunsTheHandlerOnTheDispatcherThread_AfterReportReturned()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		using var release = new ManualResetEventSlim();
		using var handled = new ManualResetEventSlim();

		bool? onDispatcher = null;
		bool returnedFirst = false;

		// The dispatcher thread is busy, so the handler cannot run before Report returns on this thread.
		dispatcher.Post(() => release.Wait(Token));

		var progress = new DispatchedProgress<int>(
			dispatcher,
			_ =>
			{
				onDispatcher = dispatcher.CheckAccess();
				returnedFirst = release.IsSet;
				handled.Set();
			}
		);

		progress.Report(1);
		release.Set();

		Assert.IsTrue(handled.Wait(TimeSpan.FromSeconds(10.0), Token));
		Assert.AreEqual(true, onDispatcher);
		Assert.IsTrue(returnedFirst);
	}

	[TestMethod]
	public void Report_FromADispatcherThreadCallback_QueuesTheHandlerAfterTheCallback()
	{
		using var dispatcher = new DedicatedThreadDispatcher();
		using var handled = new ManualResetEventSlim();

		List<string> order = [];
		var progress = new DispatchedProgress<string>(
			dispatcher,
			value =>
			{
				order.Add("handler " + value);
				handled.Set();
			}
		);

		dispatcher.Invoke(() =>
		{
			progress.Report("a");
			order.Add("after report");
		});

		Assert.IsTrue(handled.Wait(TimeSpan.FromSeconds(10.0), Token));
		Assert.AreSequenceEqual(["after report", "handler a"], order);
	}

	[TestMethod]
	public async Task Report_FromAThreadPoolThread_KeepsTheOrderOfThatThread()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		List<int> seen = [];
		var progress = new DispatchedProgress<int>(dispatcher, seen.Add);

		await Task.Run(
			() =>
			{
				for (int i = 0; i < 500; i++)
					progress.Report(i);
			},
			Token
		);

		// A call that queues behind the reports runs after every one of them.
		await dispatcher.InvokeAsync(static () => { }, Token);

		Assert.AreSequenceEqual(Enumerable.Range(0, 500), seen);
	}

	[TestMethod]
	public void Constructor_WithANullArgument_Throws()
	{
		using var dispatcher = new DedicatedThreadDispatcher();

		Assert.ThrowsExactly<ArgumentNullException>(() => new DispatchedProgress<int>(null!, static _ => { }));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DispatchedProgress<int>(dispatcher, null!));
	}
}
