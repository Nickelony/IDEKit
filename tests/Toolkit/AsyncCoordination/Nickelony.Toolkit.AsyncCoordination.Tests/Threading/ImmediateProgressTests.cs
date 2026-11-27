namespace Nickelony.Toolkit.AsyncCoordination.Tests.Threading;

/// <summary>Covers the progress that reports on the calling thread: no hop, no reordering, no swallowed fault.</summary>
[TestClass]
public sealed class ImmediateProgressTests
{
	[TestMethod]
	public void Report_CallsTheHandlerBeforeItReturns_OnTheCallingThread()
	{
		int? handlerThread = null;
		var progress = new ImmediateProgress<int>(_ => handlerThread = Environment.CurrentManagedThreadId);

		progress.Report(1);

		Assert.AreEqual(Environment.CurrentManagedThreadId, handlerThread);
	}

	[TestMethod]
	public async Task Report_FromAThreadPoolThread_RunsTheHandlerThereAndKeepsTheOrder()
	{
		var seen = new List<int>();
		var progress = new ImmediateProgress<int>(seen.Add);

		await Task.Run(() =>
		{
			for (int i = 0; i < 1000; i++)
				progress.Report(i);
		});

		Assert.AreSequenceEqual(Enumerable.Range(0, 1000), seen);
	}

	[TestMethod]
	public void Report_WhenTheHandlerThrows_ThrowsToTheReporter()
	{
		var progress = new ImmediateProgress<int>(_ => throw new InvalidOperationException("handler"));

		Assert.ThrowsExactly<InvalidOperationException>(() => progress.Report(1));
	}

	[TestMethod]
	public void Constructor_OfNoHandler_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new ImmediateProgress<int>(null!));
}
