using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Toolkit.FileWatching.Tests;

/// <summary>
/// Covers the argument checks, the optional logger and the stock factories of the supervisor constructor.
/// </summary>
[TestClass]
public sealed class FileWatchSupervisorRequestTests
{
	private static FileWatchSupervisorRequest CreateRequest()
	{
		return new(
			RootFolderPath: TestPaths.Root,
			DisplayName: "Test",
			WatchSpecifications: [new FileWatchSpecification("*.test", IncludeSubdirectories: true)],
			FileWatcherFactory: new RecordingFileWatcherFactory().Factory,
			FileSnapshotTrackerFactory: static (_, _) => new RecordingFileSnapshotTracker()
		);
	}

	private static FileWatchSupervisorHooks CreateHooks()
	{
		return new()
		{
			IsEnabled = static () => true,
			IsDisposed = static () => false,
			ReportFailure = static _ => { },
			DispatchAsync = static (_, _, _) => Task.CompletedTask,
			ObserveBackgroundTask = static (_, _) => { },
		};
	}

	[TestMethod]
	public void Constructor_WithACompleteRequest_Succeeds()
	{
		using var supervisor = new FileWatchSupervisor(CreateRequest(), CreateHooks());
		Assert.AreEqual(TestPaths.Root, supervisor.RootFolderPath);
	}

	[TestMethod]
	public async Task Constructor_WithoutALogger_StillReportsAFailureItWouldHaveLogged()
	{
		var watchers = new RecordingFileWatcherFactory();
		watchers.EnqueueFailure(TestPaths.Root, new InvalidOperationException("The factory failed."));

		var failures = new List<FileWatchFailure>();

		FileWatchSupervisorHooks hooks = new()
		{
			IsEnabled = static () => true,
			IsDisposed = static () => false,
			ReportFailure = failures.Add,
			DispatchAsync = static (_, _, _) => Task.CompletedTask,
			ObserveBackgroundTask = static (_, _) => { },
		};

		using var supervisor = new FileWatchSupervisor(CreateRequest() with { FileWatcherFactory = watchers.Factory }, hooks);

		await supervisor.EnsureWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(FileWatchFailureCodes.StartFailed, Assert.ContainsSingle(failures).Code);
	}

	[TestMethod]
	public void Constructor_WithoutARequest_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(null!, CreateHooks()));

	[TestMethod]
	[DataRow(0, "RootFolderPath")]
	[DataRow(1, "DisplayName")]
	[DataRow(2, "WatchSpecifications")]
	public void Constructor_WithANullMemberOfTheRequest_Throws(int member, string name)
	{
		FileWatchSupervisorRequest request = CreateRequest();

		FileWatchSupervisorRequest invalid = member switch
		{
			0 => request with { RootFolderPath = null! },
			1 => request with { DisplayName = null! },
			_ => request with { WatchSpecifications = null! },
		};

		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(invalid, CreateHooks()));

		Assert.AreEqual(name, exception.ParamName?.Split('.').Last(), "The guard names the member that is null.");
	}

	[TestMethod]
	public void Constructor_WithoutHooks_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(CreateRequest(), null!));

	[TestMethod]
	[DataRow(0, "IsEnabled")]
	[DataRow(1, "IsDisposed")]
	[DataRow(2, "ReportFailure")]
	[DataRow(3, "DispatchAsync")]
	public void Constructor_WithANullCallbackOfTheHooks_Throws(int member, string name)
	{
		FileWatchSupervisorHooks complete = CreateHooks();

		FileWatchSupervisorHooks invalid = new()
		{
			IsEnabled = member == 0 ? null! : complete.IsEnabled,
			IsDisposed = member == 1 ? null! : complete.IsDisposed,
			ReportFailure = member == 2 ? null! : complete.ReportFailure,
			DispatchAsync = member == 3 ? null! : complete.DispatchAsync,
		};

		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(CreateRequest(), invalid));

		Assert.AreEqual(name, exception.ParamName?.Split('.').Last(), "The guard names the callback that is null.");
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void Constructor_WithANonPositiveRootRetryInterval_Throws(int seconds)
	{
		ArgumentOutOfRangeException exception = Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new FileWatchSupervisor(CreateRequest() with { RootRetryInterval = TimeSpan.FromSeconds(seconds) }, CreateHooks())
		);

		Assert.AreEqual("RootRetryInterval", exception.ParamName?.Split('.').Last(), "The guard names the member that is out of range.");
	}

	[TestMethod]
	public void Constructor_WithARootRetryIntervalAndNoTimeProvider_UsesTheSystemClock()
	{
		using var supervisor = new FileWatchSupervisor(
			CreateRequest() with
			{
				RootRetryInterval = TimeSpan.FromSeconds(1),
				TimeProvider = null,
			},

			CreateHooks()
		);

		Assert.AreEqual(TestPaths.Root, supervisor.RootFolderPath);
	}

	[TestMethod]
	public void Constructor_WithoutFactories_Succeeds()
	{
		FileWatchSupervisorRequest request = CreateRequest() with { FileWatcherFactory = null, FileSnapshotTrackerFactory = null };

		using var supervisor = new FileWatchSupervisor(request, CreateHooks());

		Assert.AreEqual(TestPaths.Root, supervisor.RootFolderPath);
	}

	[TestMethod]
	public void PathComparison_ByDefault_IsNull() => Assert.IsNull(CreateRequest().PathComparison);

	[TestMethod]
	[DataRow(true)]
	[DataRow(false)]
	public async Task StockCollaborators_WithAPathComparison_ShareItWhateverThePlatformSays(bool ignoreCase)
	{
		// A watcher drops a batch whose root folder is missing, so the root is a real folder.
		using var folder = new TemporaryFolder("FileWatchSupervisorPathComparison_");

		string root = LocalPath.Normalize(folder.Path);

		FileWatchSupervisorRequest request = CreateRequest() with
		{
			RootFolderPath = root,
			FileWatcherFactory = null,
			FileSnapshotTrackerFactory = null,
			PathComparison = new LocalPathComparisonPolicy(ignoreCase),
		};

		using var lifetime = new CancellationTokenSource();

		var context = new SupervisorContext(
			request,
			hooks: CreateHooks(),
			dispatchAsync: static (_, _) => Task.CompletedTask,
			onWatcherFailed: static (_, _) => { },
			lifetime,
			logger: NullLogger.Instance
		);

		var batches = new List<FileChangeBatch>();

		Task Collect(FileChangeBatch batch, CancellationToken cancellationToken)
		{
			batches.Add(batch);
			return Task.CompletedTask;
		}

		await using var watcher = (FileWatcher)context.FileWatcherFactory(root, Collect, static (_, _) => { });

		watcher.QueueChange(System.IO.Path.Combine(root, "Case.test"), FileChangeKind.Changed);
		watcher.QueueChange(System.IO.Path.Combine(root, "case.test"), FileChangeKind.Changed);

		await watcher.DispatchPendingChangesAsync().ConfigureAwait(false);

		var trackedSnapshot = (Dictionary<string, FileSnapshotEntry>)context.SnapshotTracker.CloneTrackedSnapshot();

		Assert.AreEqual(ignoreCase ? 1 : 2, Assert.ContainsSingle(batches).Count, "The stock watcher coalesces by the comparison.");
		Assert.AreEqual(ignoreCase, trackedSnapshot.Comparer.Equals("Case.test", "case.test"), "The stock tracker keys by it.");
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task EnsureWatcherStartedAsync_WithoutFactories_WatchesARealFolderAndDispatchesItsChanges()
	{
		using var folder = new TemporaryFolder("FileWatchSupervisorDefaults_");

		string root = LocalPath.Normalize(folder.Path);
		string existingPath = System.IO.Path.Combine(root, "existing.test");
		string createdPath = System.IO.Path.Combine(root, "created.test");

		await File.WriteAllTextAsync(existingPath, "a", TestContext.CancellationToken).ConfigureAwait(false);

		var dispatched = new List<FileChange>();

		FileWatchSupervisorHooks hooks = new()
		{
			IsEnabled = static () => true,
			IsDisposed = static () => false,
			ReportFailure = static _ => { },

			DispatchAsync = (_, batch, _) =>
			{
				lock (dispatched)
					dispatched.AddRange(batch.Changes);

				return Task.CompletedTask;
			},
		};

		using var supervisor = new FileWatchSupervisor(
			new FileWatchSupervisorRequest(root, "Test", [new FileWatchSpecification("*.test", IncludeSubdirectories: true)]),
			hooks
		);

		await supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(supervisor.IsWatcherActive);

		await File.WriteAllTextAsync(createdPath, "b", TestContext.CancellationToken).ConfigureAwait(false);

		await TestPolling
			.UntilAsync(
				() =>
				{
					lock (dispatched)
						return dispatched.Any(change => string.Equals(change.FilePath, createdPath, StringComparison.OrdinalIgnoreCase));
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task EnsureWatcherStartedAsync_WithWatcherOptions_HoldsBackTheChangeOfAFileThatAProgramStillHolds()
	{
		using var folder = new TemporaryFolder("FileWatchSupervisorLocked_");

		string root = LocalPath.Normalize(folder.Path);
		string createdPath = System.IO.Path.Combine(root, "saving.test");

		var dispatched = new List<FileChange>();

		FileWatchSupervisorHooks hooks = new()
		{
			IsEnabled = static () => true,
			IsDisposed = static () => false,
			ReportFailure = static _ => { },

			DispatchAsync = (_, batch, _) =>
			{
				lock (dispatched)
					dispatched.AddRange(batch.Changes);

				return Task.CompletedTask;
			},
		};

		using var supervisor = new FileWatchSupervisor(
			new FileWatchSupervisorRequest(
				RootFolderPath: root,
				DisplayName: "Test",
				WatchSpecifications: [new FileWatchSpecification("*.test", IncludeSubdirectories: true)],

				WatcherOptions: new FileWatcherOptions
				{
					DispatchDebounceDelay = TimeSpan.FromMilliseconds(20),
					MaxLockedFileWait = TimeSpan.FromSeconds(30),
				}
			),

			hooks
		);

		await supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		var writer = new FileStream(path: createdPath, mode: FileMode.CreateNew, access: FileAccess.Write, share: FileShare.None);

		try
		{
			await writer.WriteAsync("content"u8.ToArray(), TestContext.CancellationToken).ConfigureAwait(false);
			await Task.Delay(TestPolling.AbsenceWindow * 2, TestContext.CancellationToken).ConfigureAwait(false);

			lock (dispatched)
				Assert.IsEmpty(dispatched, "The file is held without sharing, so its change waits.");
		}
		finally
		{
			await writer.DisposeAsync().ConfigureAwait(false);
		}

		await TestPolling
			.UntilAsync(
				() =>
				{
					lock (dispatched)
						return dispatched.Any(change => string.Equals(change.FilePath, createdPath, StringComparison.OrdinalIgnoreCase));
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);
	}

	public required TestContext TestContext { get; set; }
}
