namespace Nickelony.Toolkit.FileWatching.Tests;

/// <summary>Covers the argument checks, the optional logger and the stock factories of the supervisor constructor.</summary>
[TestClass]
public sealed class FileWatchSupervisorSpecificationTests
{
	private static FileWatchSupervisorSpecification CreateSpecification()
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
	public void Constructor_WithACompleteSpecification_Succeeds()
	{
		using var supervisor = new FileWatchSupervisor(CreateSpecification(), CreateHooks());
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

		using var supervisor = new FileWatchSupervisor(CreateSpecification() with { FileWatcherFactory = watchers.Factory }, hooks);

		await supervisor.EnsureWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(FileWatchFailureCodes.StartFailed, Assert.ContainsSingle(failures).Code);
	}

	[TestMethod]
	public void Constructor_WithoutASpecification_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(null!, CreateHooks()));

	[TestMethod]
	[DataRow(0, "RootFolderPath")]
	[DataRow(1, "DisplayName")]
	[DataRow(2, "WatchSpecifications")]
	public void Constructor_WithANullMemberOfTheSpecification_Throws(int member, string name)
	{
		FileWatchSupervisorSpecification specification = CreateSpecification();

		FileWatchSupervisorSpecification invalid = member switch
		{
			0 => specification with { RootFolderPath = null! },
			1 => specification with { DisplayName = null! },
			_ => specification with { WatchSpecifications = null! },
		};

		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(invalid, CreateHooks()));

		Assert.AreEqual(name, exception.ParamName?.Split('.').Last(), "The guard names the member that is null.");
	}

	[TestMethod]
	public void Constructor_WithoutHooks_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(CreateSpecification(), null!));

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

		ArgumentNullException exception = Assert.ThrowsExactly<ArgumentNullException>(() => new FileWatchSupervisor(CreateSpecification(), invalid));

		Assert.AreEqual(name, exception.ParamName?.Split('.').Last(), "The guard names the callback that is null.");
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(-1)]
	public void Constructor_WithANonPositiveRootRetryInterval_Throws(int seconds)
	{
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() =>
			new FileWatchSupervisor(specification: CreateSpecification(), hooks: CreateHooks(), rootRetryInterval: TimeSpan.FromSeconds(seconds), timeProvider: TimeProvider.System, logger: null)
		);
	}

	[TestMethod]
	public void Constructor_WithARootRetryIntervalAndNoTimeProvider_Throws()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() =>
			new FileWatchSupervisor(specification: CreateSpecification(), hooks: CreateHooks(), rootRetryInterval: TimeSpan.FromSeconds(1), timeProvider: null!, logger: null)
		);
	}

	[TestMethod]
	public void Constructor_WithoutFactories_Succeeds()
	{
		FileWatchSupervisorSpecification specification = CreateSpecification() with { FileWatcherFactory = null, FileSnapshotTrackerFactory = null };

		using var supervisor = new FileWatchSupervisor(specification, CreateHooks());

		Assert.AreEqual(TestPaths.Root, supervisor.RootFolderPath);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task EnsureWatcherStartedAsync_WithoutFactories_WatchesARealFolderAndDispatchesItsChanges()
	{
		using var folder = new TemporaryDirectory("FileWatchSupervisorDefaults_");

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
					dispatched.AddRange(batch.Entries);

				return Task.CompletedTask;
			},
		};

		using var supervisor = new FileWatchSupervisor(
			new FileWatchSupervisorSpecification(root, "Test", [new FileWatchSpecification("*.test", IncludeSubdirectories: true)]),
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

	public required TestContext TestContext { get; set; }
}
