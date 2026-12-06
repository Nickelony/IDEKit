namespace Nickelony.Toolkit.FileWatching.Tests;

// Covers the report and the retry of a missing root, which only an owner that passes a root retry interval gets.
public sealed partial class FileWatchSupervisorTests
{
	private static readonly TimeSpan s_retryInterval = TimeSpan.FromSeconds(30);

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheRootIsMissingAndTheOwnerOptedIn_ReportsItOnceAndStartsTheWatcherWhenTheRootReappears()
	{
		using var fixture = new TestHost(rootRetryInterval: s_retryInterval);

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));
		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		StubFileWatcher started = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		FileWatchFailure failure = Assert.ContainsSingle(fixture.Failures);

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, failure.Code);
		Assert.AreEqual(fixture.Root, failure.RootFolderPath);
		Assert.IsNull(failure.Exception);
		Assert.AreEqual(1, fixture.Time.ArmedTimerCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);

		fixture.Time.Advance(s_retryInterval);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Failures, "The root is still missing, and the report is made once.");
		Assert.AreEqual(1, fixture.Time.ArmedTimerCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);

		fixture.Time.Advance(s_retryInterval);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreEqual(1, started.StartCount);
		Assert.AreEqual(1, fixture.Tracker.CaptureCount);
		Assert.ContainsSingle(fixture.Failures);
		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheRootIsMissingAndTheOwnerDidNotOptIn_ReportsItOnceAndArmsNoTimer()
	{
		using var fixture = new TestHost();

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Time.Advance(TimeSpan.FromDays(1));

		FileWatchFailure failure = Assert.ContainsSingle(fixture.Failures);

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, failure.Code);
		Assert.AreEqual(fixture.Root, failure.RootFolderPath);
		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);
		Assert.IsEmpty(fixture.BackgroundTasks);
		Assert.ContainsSingle(fixture.Watchers.Creations);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheRootStaysMissingAndTheOwnerDidNotOptIn_ReportsItOnce()
	{
		using var fixture = new TestHost();

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));
		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(2, fixture.Watchers.Creations.Count, "Each call starts a watcher of its own.");
		Assert.ContainsSingle(fixture.Failures, "The second start finds the root missing again and reports nothing new.");
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheRetryFindsAStartupFailure_ReportsItAsAStartFailure()
	{
		using var fixture = new TestHost(rootRetryInterval: s_retryInterval);

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));
		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Time.Advance(s_retryInterval);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.AreSequenceEqual(
			[FileWatchFailureCodes.RootUnavailable, FileWatchFailureCodes.StartFailed],
			[.. fixture.Failures.Select(failure => failure.Code)]
		);

		Assert.AreEqual(0, fixture.Time.ArmedTimerCount, "A startup failure is not retried on the root interval.");
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheOwnerStopsWantingWatching_EndsTheRetries()
	{
		using var fixture = new TestHost(rootRetryInterval: s_retryInterval);

		StubFileWatcher unused = fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.IsEnabled = false;
		fixture.Time.Advance(s_retryInterval);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.Watchers.Creations.Count);
		Assert.AreEqual(1, unused.StartCount);
		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);
	}

	[TestMethod]
	public async Task Dispose_WhileTheRootIsMissing_StopsTheRetries()
	{
		using var fixture = new TestHost(rootRetryInterval: s_retryInterval);

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.Dispose();

		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);

		fixture.Time.Advance(s_retryInterval);

		Assert.IsEmpty(fixture.BackgroundTasks);
		Assert.ContainsSingle(fixture.Watchers.Creations);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheRootIsMissingAndTheOwnerOptedIn_ReportsItAndReconcilesWhatChangedOnceTheRootReappears()
	{
		using var fixture = new TestHost(rootRetryInterval: s_retryInterval);

		string keptPath = TestPaths.Script("kept.test");
		string createdPath = TestPaths.Script("created.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry };

		fixture.Tracker.ExistingPaths.UnionWith([keptPath, createdPath]);

		StubFileWatcher failed = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry, [createdPath] = s_entry };

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The root was deleted."));

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.AreEqual(1, fixture.Time.ArmedTimerCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Dispatches);

		fixture.Time.Advance(s_retryInterval);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreSequenceEqual([new FileChange(createdPath, FileChangeKind.Created)], [.. Assert.ContainsSingle(fixture.Dispatches).Batch.Changes]);
		Assert.ContainsSingle(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheRootIsMissingAndTheOwnerDidNotOptIn_ReconcilesWhatChangedWhenTheOwnerStartsTheWatcherAgain()
	{
		using var fixture = new TestHost();

		string keptPath = TestPaths.Script("kept.test");
		string createdPath = TestPaths.Script("created.test");

		fixture.Tracker.PublishesCaptures = true;
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry };

		fixture.Tracker.ExistingPaths.UnionWith([keptPath, createdPath]);

		StubFileWatcher failed = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = s_entry, [createdPath] = s_entry };

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The root was deleted."));

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.AreEqual(0, fixture.Time.ArmedTimerCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Dispatches);

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreSequenceEqual([new FileChange(createdPath, FileChangeKind.Created)], [.. Assert.ContainsSingle(fixture.Dispatches).Batch.Changes]);
		Assert.ContainsSingle(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheRootIsMissingAgainAfterTheWatcherStarted_ReportsTheNextOutageToo()
	{
		using var fixture = new TestHost(rootRetryInterval: s_retryInterval);

		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));
		StubFileWatcher started = fixture.EnqueueWatcher();
		fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Time.Advance(s_retryInterval);

		await AwaitBackgroundTasksAsync(fixture).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(started, new IOException("The root was deleted."));

		Assert.AreSequenceEqual(
			[FileWatchFailureCodes.RootUnavailable, FileWatchFailureCodes.RootUnavailable],
			[.. fixture.Failures.Select(failure => failure.Code)]
		);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task HandleWatcherFailure_WhenARealRootIsDeleted_ReportsItAsUnavailableAndStartsAgainWhenItIsRecreated()
	{
		using var folder = new TemporaryFolder("FileWatchSupervisorRootRetry_");

		string root = LocalPath.Normalize(Path.Combine(folder.Path, "watched"));

		var failures = new List<FileWatchFailure>();
		var reported = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		var hooks = new FileWatchSupervisorHooks
		{
			IsEnabled = static () => true,
			IsDisposed = static () => false,

			ReportFailure = failure =>
			{
				lock (failures)
					failures.Add(failure);

				reported.TrySetResult();
			},

			DispatchAsync = static (_, _, _) => Task.CompletedTask,
		};

		// Whether deleting a watched root raises a watcher error depends on the platform, so a missed event ends the test as inconclusive.
		Directory.CreateDirectory(root);

		using var supervisor = new FileWatchSupervisor(
			request: new FileWatchSupervisorRequest(
				RootFolderPath: root,
				DisplayName: "Test",
				WatchSpecifications: [new FileWatchSpecification("*.test", IncludeSubdirectories: true)],
				RootRetryInterval: TimeSpan.FromMilliseconds(100)
			),

			hooks
		);

		await supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(supervisor.IsWatcherActive);

		Directory.Delete(root, recursive: true);

		Task completed = await Task.WhenAny(reported.Task, Task.Delay(TimeSpan.FromSeconds(10), TestContext.CancellationToken)).ConfigureAwait(false);

		if (!ReferenceEquals(completed, reported.Task))
		{
			Assert.Inconclusive(
				"Deleting the watched root raised no watcher error on this platform, so the supervisor still reports an active watcher."
			);
		}

		FileWatchFailure failure;

		lock (failures)
			failure = failures[0];

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, failure.Code);

		Directory.CreateDirectory(root);

		await TestPolling.UntilAsync(() => supervisor.IsWatcherActive, TestPolling.DefaultTimeout).ConfigureAwait(false);
	}
}
