namespace Nickelony.Toolkit.FileWatching.Tests;

// Covers the gate that lets the dispatch hook of one supervisor run one call at a time, whichever source a batch comes from.
public sealed partial class FileWatchSupervisorTests
{
	private static FileChangeBatch BatchOf(string fileName) => new([new FileChange(TestPaths.Script(fileName), FileChangeKind.Changed)]);

	[TestMethod]
	public async Task DispatchHook_WhenTwoBatchesArriveTogether_RunsOneCallAtATimeInTheOrderTheyArrived()
	{
		using var fixture = new TestHost();
		var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		fixture.OnDispatch = callIndex => callIndex == 0 ? firstGate.Task : Task.CompletedTask;
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Func<FileChangeBatch, CancellationToken, Task> watcherDispatch = Assert.ContainsSingle(fixture.Watchers.Creations).DispatchAsync;

		Task first = watcherDispatch(BatchOf("first.test"), TestContext.CancellationToken);
		Task second = watcherDispatch(BatchOf("second.test"), TestContext.CancellationToken);

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count == 1, TestPolling.DefaultTimeout).ConfigureAwait(false);

		Assert.IsFalse(second.IsCompleted, "The second batch waits for the hook that is still running.");
		Assert.AreEqual(1, fixture.Dispatches.Count);

		firstGate.SetResult();

		await Task.WhenAll(first, second).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, fixture.Dispatches.Count);
		Assert.AreEqual(TestPaths.Script("first.test"), fixture.Dispatches[0].Batch.Changes[0].FilePath);
		Assert.AreEqual(TestPaths.Script("second.test"), fixture.Dispatches[1].Batch.Changes[0].FilePath);
	}

	[TestMethod]
	public async Task DispatchHook_WhileAWatcherBatchRuns_HoldsBackARescanOfTheSameSupervisor()
	{
		using var fixture = new TestHost();
		var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		fixture.OnDispatch = callIndex => callIndex == 0 ? firstGate.Task : Task.CompletedTask;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [TestPaths.Script("created.test")] = s_entry };
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Task watcherBatch = Assert.ContainsSingle(fixture.Watchers.Creations).DispatchAsync(BatchOf("watcher.test"), TestContext.CancellationToken);

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count == 1, TestPolling.DefaultTimeout).ConfigureAwait(false);

		Task rescan = fixture.Supervisor.RescanAsync(TestContext.CancellationToken);

		// The capture of the rescan runs on its own and then reaches the gate, where it waits. The call count of the capture is the
		// signal that it ran; what follows it is in-memory work, which the short wait covers.
		await TestPolling.UntilAsync(() => Volatile.Read(ref fixture.Tracker.ReplaceCount) == 1, TestPolling.DefaultTimeout).ConfigureAwait(false);
		await Task.Delay(TimeSpan.FromMilliseconds(50), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(rescan.IsCompleted);
		Assert.AreEqual(1, fixture.Dispatches.Count, "The rescan does not reach the hook while the watcher batch runs.");

		firstGate.SetResult();

		await Task.WhenAll(watcherBatch, rescan).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, fixture.Dispatches.Count);
	}

	[TestMethod]
	public async Task DispatchHook_WhenTheTokenIsCanceledWhileAWatcherBatchRuns_EndsCanceledWithoutCallingTheHook()
	{
		using var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();
		var firstGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		fixture.OnDispatch = callIndex => callIndex == 0 ? firstGate.Task : Task.CompletedTask;
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Func<FileChangeBatch, CancellationToken, Task> watcherDispatch = Assert.ContainsSingle(fixture.Watchers.Creations).DispatchAsync;

		Task first = watcherDispatch(BatchOf("first.test"), TestContext.CancellationToken);
		Task waiting = watcherDispatch(BatchOf("second.test"), cancellation.Token);

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count == 1, TestPolling.DefaultTimeout).ConfigureAwait(false);

		await cancellation.CancelAsync().ConfigureAwait(false);
		await Assert.ThrowsAsync<OperationCanceledException>(() => waiting);

		firstGate.SetResult();

		await first.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Dispatches.Count, "The canceled batch never reached the hook.");
	}
}
