namespace Nickelony.Toolkit.FileWatching.Tests;

// Covers the fence between the baseline capture, the recovery captures and the dispatch of their delta.
public sealed partial class FileWatchSupervisorTests
{
	[TestMethod]
	public async Task HandleWatcherFailure_WhileTheBaselineGateRuns_ReconcilesAgainstTheBaselineNotAnEmptySnapshot()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var releaseCapture = new ManualResetEventSlim();

		string keptPath = TestPaths.Script("kept.test");
		string createdPath = TestPaths.Script("created.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry };

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();
			releaseCapture.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.Tracker.OnReplace = () =>
			fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry, [createdPath] = s_entry };

		fixture.Tracker.ExistingPaths.UnionWith([keptPath, createdPath]);

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher replacement = fixture.EnqueueWatcher();

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.AreEqual(0, replacement.DisposeCount);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);

		releaseCapture.Set();

		await ensure.ConfigureAwait(false);
		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSequenceEqual([new FileChange(createdPath, FileChangeKind.Created)], [.. call.Batch.Changes]);
		Assert.AreEqual(1, fixture.Tracker.CaptureCount);
		Assert.AreEqual(1, fixture.Tracker.ReplaceCount);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheBaselineGateIsCanceledMeanwhile_CapturesTheRootAgainAndDispatchesNothing()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var source = new CancellationTokenSource();

		string existingPath = TestPaths.Script("existing.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [existingPath] = s_entry };

		fixture.Tracker.ExistingPaths.Add(existingPath);

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();

			fixture.Tracker.CaptureToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
			fixture.Tracker.CaptureToken.ThrowIfCancellationRequested();
		};

		StubFileWatcher failed = fixture.EnqueueWatcher();
		fixture.EnqueueWatcher();

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(source.Token);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await source.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => ensure.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken));
		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatches);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreEqual(1, fixture.Tracker.ReplaceCount);
		Assert.AreEqual(existingPath, Assert.ContainsSingle(fixture.Tracker.TrackedSnapshot).Key);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheDispatchOfTheDeltaFaults_DispatchesTheSameDeltaAgainAfterABackoff()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher failed = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		fixture.OnDispatch = callIndex => callIndex == 0 ? Task.FromException(new IOException("The dispatch failed.")) : Task.CompletedTask;

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count > 0, TestPolling.DefaultTimeout).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Dispatches, "The retry waits for its backoff.");

		await TestPolling
			.UntilAsync(
				() =>
				{
					fixture.Time.Advance(TimeSpan.FromSeconds(1));
					return fixture.Dispatches.Count > 1;
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Dispatches);
		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. fixture.Dispatches[0].Batch.Changes]);
		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. fixture.Dispatches[1].Batch.Changes]);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenEveryDispatchAttemptFaults_KeepsTheDeltaForTheNextRescan()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher failed = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		fixture.OnDispatch = callIndex => callIndex < 3 ? Task.FromException(new IOException("The dispatch failed.")) : Task.CompletedTask;

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Task recovery = Assert.ContainsSingle(fixture.BackgroundTasks);

		await TestPolling
			.UntilAsync(
				() =>
				{
					fixture.Time.Advance(TimeSpan.FromSeconds(5));
					return recovery.IsCompleted;
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);

		Assert.IsTrue(recovery.IsFaulted);
		Assert.HasCount(3, fixture.Dispatches);

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(4, fixture.Dispatches);
		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. fixture.Dispatches[3].Batch.Changes]);

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(4, fixture.Dispatches);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenEveryDispatchAttemptFaults_ReportsTheStaleViewOnce()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher failed = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		var dispatchFault = new IOException("The dispatch failed.");

		fixture.OnDispatch = _ => Task.FromException(dispatchFault);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Task recovery = Assert.ContainsSingle(fixture.BackgroundTasks);

		await TestPolling
			.UntilAsync(
				() =>
				{
					fixture.Time.Advance(TimeSpan.FromSeconds(5));
					return recovery.IsCompleted;
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);

		FileWatchFailure failure = Assert.ContainsSingle(fixture.Failures);

		Assert.AreEqual(FileWatchFailureCodes.ReconciliationFailed, failure.Code);
		Assert.AreEqual(fixture.Root, failure.RootFolderPath);
		Assert.AreSame(dispatchFault, failure.Exception);
	}

	[TestMethod]
	public async Task RescanAsync_WhenItsDispatchFaults_ReportsNoFailureBecauseTheCallerGetsTheFault()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		fixture.OnDispatch = _ => Task.FromException(new IOException("The dispatch failed."));

		await Assert.ThrowsAsync<IOException>(() => fixture.Supervisor.RescanAsync(TestContext.CancellationToken));

		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenARescanTookTheDeltaDuringTheBackoff_DoesNotSendTheOlderBatchAgain()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher failed = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		// The first dispatch, the recovery's, faults; every later one succeeds.
		fixture.OnDispatch = callIndex => callIndex == 0 ? Task.FromException(new IOException("The dispatch failed.")) : Task.CompletedTask;

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count > 0, TestPolling.DefaultTimeout).ConfigureAwait(false);

		// While the recovery waits out its backoff, the file is deleted and a rescan takes over the delta and reports the deletion.
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry>();
		fixture.Tracker.ExistingPaths.Remove(path);

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Dispatches);
		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Deleted)], [.. fixture.Dispatches[1].Batch.Changes]);

		fixture.Time.Advance(TimeSpan.FromSeconds(5));

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Dispatches, "The superseded recovery sent its older delta after the newer one.");
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenASecondRecoveryTookTheDeltaDuringTheBackoff_DoesNotSendTheOlderBatchAgain()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher failed = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		fixture.OnDispatch = callIndex => callIndex == 0 ? Task.FromException(new IOException("The dispatch failed.")) : Task.CompletedTask;

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count > 0, TestPolling.DefaultTimeout).ConfigureAwait(false);

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry>();
		fixture.Tracker.ExistingPaths.Remove(path);

		fixture.Supervisor.HandleWatcherFailure(fixture.Watchers.LatestFor(fixture.Root).Watcher!, new IOException("The replacement died."));

		await fixture.BackgroundTasks[1].WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Dispatches);
		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Deleted)], [.. fixture.Dispatches[1].Batch.Changes]);

		fixture.Time.Advance(TimeSpan.FromSeconds(5));

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Dispatches, "The superseded recovery sent its older delta after the newer one.");
	}

	[TestMethod]
	public async Task RescanAsync_WhenItsDispatchFaults_FaultsTheCallWithoutRetryingAndTheNextRescanDispatchesTheDeltaAgain()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		fixture.OnDispatch = callIndex => callIndex == 0 ? Task.FromException(new IOException("The dispatch failed.")) : Task.CompletedTask;

		await Assert.ThrowsAsync<IOException>(() => fixture.Supervisor.RescanAsync(TestContext.CancellationToken));

		Assert.ContainsSingle(fixture.Dispatches);

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Dispatches);
		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. fixture.Dispatches[1].Batch.Changes]);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenANewerRecoveryBeganMeanwhile_TheOlderRecoveryDispatchesNothing()
	{
		using var fixture = new TestHost();
		using var olderCaptureEntered = new ManualResetEventSlim();
		using var releaseOlderCapture = new ManualResetEventSlim();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher first = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		int replaceCalls = 0;

		fixture.Tracker.OnReplace = () =>
		{
			if (Interlocked.Increment(ref replaceCalls) != 1)
				return;

			olderCaptureEntered.Set();
			releaseOlderCapture.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.Supervisor.HandleWatcherFailure(first, new IOException("The watcher died."));

		Assert.IsTrue(olderCaptureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.HandleWatcherFailure(fixture.Watchers.LatestFor(fixture.Root).Watcher!, new IOException("The replacement died."));

		Task older = fixture.BackgroundTasks[0];
		Task newer = fixture.BackgroundTasks[1];

		await newer.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. call.Batch.Changes]);

		releaseOlderCapture.Set();

		await older.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Dispatches);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheNewerRecoveryAbandonsItsCapture_TheOlderRecoveryStillDispatchesTheDelta()
	{
		using var fixture = new TestHost();
		using var olderCaptureEntered = new ManualResetEventSlim();
		using var releaseOlderCapture = new ManualResetEventSlim();

		string path = TestPaths.Script("changed.test");

		StubFileWatcher first = await StartWithChangedFileAsync(fixture, path).ConfigureAwait(false);

		int replaceCalls = 0;

		fixture.Tracker.OnReplace = () =>
		{
			if (Interlocked.Increment(ref replaceCalls) != 1)
				throw new IOException("The capture of the newer recovery failed.");

			olderCaptureEntered.Set();
			releaseOlderCapture.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.Supervisor.HandleWatcherFailure(first, new IOException("The watcher died."));

		Assert.IsTrue(olderCaptureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.HandleWatcherFailure(fixture.Watchers.LatestFor(fixture.Root).Watcher!, new IOException("The replacement died."));

		Task older = fixture.BackgroundTasks[0];
		Task newer = fixture.BackgroundTasks[1];

		await Assert.ThrowsAsync<IOException>(() => newer.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		Assert.IsEmpty(fixture.Dispatches);

		releaseOlderCapture.Set();

		await older.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. call.Batch.Changes]);
	}

	[TestMethod]
	public async Task RescanAsync_AfterTheBaselineCaptureFaulted_TakesItsFirstCaptureAsTheBaselineAndReportsTheChangesAfterIt()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("changed.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry };

		fixture.Tracker.ExistingPaths.Add(path);

		int captures = 0;

		fixture.Tracker.OnCapture = () =>
		{
			if (Interlocked.Increment(ref captures) == 1)
				throw new IOException("The baseline capture failed.");
		};

		fixture.EnqueueWatcher();

		await Assert.ThrowsAsync<IOException>(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken));

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatches, "The first rescan has nothing to compare with, so its capture becomes the baseline.");

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry with { LastWriteTimeUtcTicks = 2 } };

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSequenceEqual([new FileChange(path, FileChangeKind.Changed)], [.. call.Batch.Changes]);
	}

	[TestMethod]
	public async Task RescanAsync_WhileTheBaselineGateRuns_WaitsForTheBaselineBeforeItCapturesAgain()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var releaseCapture = new ManualResetEventSlim();

		string keptPath = TestPaths.Script("kept.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry };

		fixture.Tracker.ExistingPaths.Add(keptPath);

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();
			releaseCapture.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.EnqueueWatcher();

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		Task rescan = fixture.Supervisor.RescanAsync(TestContext.CancellationToken);

		Assert.IsFalse(rescan.IsCompleted);
		Assert.AreEqual(0, fixture.Tracker.ReplaceCount);

		releaseCapture.Set();

		await ensure.ConfigureAwait(false);
		await rescan.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Tracker.ReplaceCount);
		Assert.IsEmpty(fixture.Dispatches);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheSupervisorIsDisposedWhileTheBaselineGateRuns_CapturesAndDispatchesNothing()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();

			fixture.Tracker.CaptureToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
			fixture.Tracker.CaptureToken.ThrowIfCancellationRequested();
		};

		StubFileWatcher failed = fixture.EnqueueWatcher();
		fixture.EnqueueWatcher();

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));
		fixture.Supervisor.Dispose();

		await ensure.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.Tracker.ReplaceCount);
		Assert.IsEmpty(fixture.Dispatches);
	}

	/// <summary>
	/// Starts the supervisor over a tracker that publishes its captures and holds one file, then scripts the next
	/// capture to find that file rewritten, so a recovery reports one changed file.
	/// </summary>
	private async Task<StubFileWatcher> StartWithChangedFileAsync(TestHost fixture, string path)
	{
		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry };

		fixture.Tracker.ExistingPaths.Add(path);

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry with { LastWriteTimeUtcTicks = 2 } };

		return watcher;
	}

	/// <summary>
	/// Waits for every background task the supervisor handed to its observer, including the ones a waited task
	/// hands over meanwhile, and ignores the fault of a task that a test made fail.
	/// </summary>
	private async Task AwaitBackgroundTasksAsync(TestHost fixture)
	{
		for (int index = 0; index < fixture.BackgroundTasks.Count; index++)
		{
			try
			{
				await fixture.BackgroundTasks[index].WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
			}
			catch (IOException)
			{
				// A test that scripted a failing dispatch asserts on the dispatches, not on the fault.
			}
		}
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenAFileMovedMeanwhile_DispatchesADeleteAndACreateEvenWhenRenamesAreReported()
	{
		// A rename that the failed watcher missed is only a path gone and a path new in the snapshot difference, so
		// a renamed change is a promise and its absence is not.
		using var fixture = new TestHost(watcherOptions: new FileWatcherOptions { ReportRenames = true });

		string oldPath = TestPaths.Script("old.test");
		string newPath = TestPaths.Script("new.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [oldPath] = s_entry };

		fixture.Tracker.OnReplace = () => fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [newPath] = s_entry };

		fixture.Tracker.ExistingPaths.Add(newPath);

		StubFileWatcher failed = fixture.EnqueueWatcher();
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new InternalBufferOverflowException("The watcher overflowed."));

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSequenceEqual([new FileChange(newPath, FileChangeKind.Created), new FileChange(oldPath, FileChangeKind.Deleted)], [.. call.Batch.Changes]);
	}
}
