using System.Text.Json;
using Microsoft.Extensions.Logging;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Covers how forwarded workspace changes are routed to the root that owns each path, forwarded, buffered and applied
/// to the tracked snapshots.
/// </summary>
[TestClass]
public sealed class WorkspaceChangeDispatcherTests
{
	private const string WatchedFiles = "workspace/didChangeWatchedFiles";

	private static readonly string s_rootA = TestPaths.Root;
	private static readonly string s_rootB = TestPaths.SecondaryRoot;
	private static readonly string s_nestedRoot = Path.Combine(TestPaths.Root, "Nested");

	private sealed class TestHost : IDisposable
	{
		private readonly object _syncRoot = new();
		private readonly List<long> _unhealthyGenerations = [];
		private readonly List<WorkspaceFileWatchFailure> _failures = [];
		private readonly Dictionary<string, RecordingFileSnapshotTracker> _trackers = new(LocalPathComparisonPolicy.ForCurrentPlatform.Comparer);

		internal TestHost(
			IReadOnlyList<string>? roots = null,
			bool hasWatchSpecifications = true,
			bool hasClient = true,
			LanguageServerFeatureProviderOptions? options = null
		)
		{
			var owner = new WorkspaceChangeOwnerContext(
				Client: hasClient ? Client : null,
				Disposal,
				EnsureConnectionStartedAsync: cancellationToken => EnsureConnectionStarted(cancellationToken),

				MarkConnectionUnhealthy: generation =>
				{
					lock (_syncRoot)
						_unhealthyGenerations.Add(generation);
				},

				RaiseWorkspaceFileWatchFailed: failure =>
				{
					lock (_syncRoot)
						_failures.Add(failure);
				}
			);

			IReadOnlyList<string> workspaceRootFolderPaths = roots ?? [s_rootA];

			Dispatcher = new WorkspaceChangeDispatcher(
				new WorkspaceChangeDispatcherContext(
					WorkspaceRootFolderPaths: workspaceRootFolderPaths,
					WorkspaceRootFolderPathsDisplayText: string.Join(", ", workspaceRootFolderPaths),
					ProviderDisplayName: "Test",
					ServerDisplayName: "Test server",
					WatchSpecifications: hasWatchSpecifications ? [new FileWatchSpecification("*.test", IncludeSubdirectories: true)] : [],
					FileWatcherFactory: Watchers.Factory,

					RegisteredFileWatcherFactory: (folder, _, dispatchAsync, onWatcherFailed) =>
						Watchers.Factory(folder, dispatchAsync, onWatcherFailed),

					FileSnapshotTrackerFactory: (root, _) => TrackerFor(root),
					Sender: new WorkspaceChangeSender(owner, isConfigurationPath: static _ => false, providerDisplayName: "Test", Logger),
					owner,
					ObserveBackgroundTask: TestProviderContext.Create(client: null, Logger).ObserveBackgroundTask,
					Options: options ?? LanguageServerFeatureProviderOptions.Default,
					TimeProvider: Time,
					Logger
				)
			);
		}

		internal FakeLanguageServerClient Client { get; } = new() { ConnectionGeneration = 1 };

		internal Func<CancellationToken, Task<bool>> EnsureConnectionStarted { get; set; } = static _ => Task.FromResult(true);

		internal IReadOnlyList<WorkspaceFileWatchFailure> Failures
		{
			get
			{
				lock (_syncRoot)
					return [.. _failures];
			}
		}

		internal ProviderLifetime Disposal { get; } = new();

		/// <summary>The clock of the missing-root retry, which a test advances.</summary>
		internal FakeTimeProvider Time { get; } = new();

		internal RecordingLogger Logger { get; } = new();

		internal RecordingFileWatcherFactory Watchers { get; } = new();

		internal WorkspaceChangeDispatcher Dispatcher { get; }

		internal int ForwardedBatchCount => Client.GetSentMethodCount(WatchedFiles);

		internal IReadOnlyList<long> UnhealthyGenerations
		{
			get
			{
				lock (_syncRoot)
					return [.. _unhealthyGenerations];
			}
		}

		internal RecordingFileSnapshotTracker TrackerFor(string root)
		{
			lock (_syncRoot)
			{
				if (!_trackers.TryGetValue(root, out RecordingFileSnapshotTracker? tracker))
				{
					tracker = new RecordingFileSnapshotTracker();
					_trackers.Add(root, tracker);
				}

				return tracker;
			}
		}

		/// <summary>
		/// Delivers a batch the way the watcher of one root does, through the dispatch delegate its supervisor handed
		/// to the factory.
		/// </summary>
		internal Task DeliverAsync(string root, params FileChange[] changes)
		{
			var batch = new FileChangeBatch(changes);
			return Watchers.CreationsFor(root)[0].DispatchAsync(batch, CancellationToken.None);
		}

		/// <summary>Returns the URIs of the most recent watched-files notification.</summary>
		internal IReadOnlyList<string?> ForwardedUris()
		{
			JsonElement changes = Client.GetLastNotificationParameters(WatchedFiles).GetProperty("changes");
			return [.. changes.EnumerateArray().Select(change => change.GetProperty("uri").GetString())];
		}

		public void Dispose()
		{
			Dispatcher.Dispose();
			Client.Dispose();
			Logger.Dispose();
		}
	}

	private static FileChange Change(string root, string fileName, FileChangeKind kind = FileChangeKind.Changed) =>
		new(Path.Combine(root, fileName), kind);

	private static string Uri(FileChange change) => FileUriConversion.FromPath(change.FilePath);

	private static StubFileWatcher MissingRootWatcher() =>
		new() { StartResult = new FileWatcherStartResult(FileWatcherStartOutcome.RootUnavailable, null) };

	[TestMethod]
	public async Task EnsureWorkspaceFileWatcherStartedAsync_StartsTheWatcherOfEveryRootInOrderAndCapturesEachBaseline()
	{
		using var fixture = new TestHost([s_rootA, s_rootB]);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreSequenceEqual([s_rootA, s_rootB], [.. fixture.Watchers.Creations.Select(creation => creation.RootFolderPath)]);
		Assert.AreEqual(1, fixture.TrackerFor(s_rootA).CaptureCount);
		Assert.AreEqual(1, fixture.TrackerFor(s_rootB).CaptureCount);
	}

	[TestMethod]
	public async Task EnsureWorkspaceFileWatcherStartedAsync_WithoutWatchSpecifications_CreatesNoWatcherOrTracker()
	{
		using var fixture = new TestHost([s_rootA, s_rootB], hasWatchSpecifications: false);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.Creations);
	}

	[TestMethod]
	public async Task EnsureWorkspaceFileWatcherStartedAsync_ForAMissingRoot_ReportsItOnceAndStartsTheWatcherWhenTheRetryFindsTheFolder()
	{
		using var fixture = new TestHost();

		fixture.Watchers.Enqueue(s_rootA, MissingRootWatcher());
		StubFileWatcher started = fixture.Watchers.Enqueue(s_rootA, new StubFileWatcher());

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		WorkspaceFileWatchFailure failure = Assert.ContainsSingle(fixture.Failures);

		Assert.AreEqual(ProviderFailureCodes.FileWatchRootUnavailable, failure.Code);
		Assert.AreEqual(s_rootA, failure.WorkspaceRootFolderPath);
		Assert.AreEqual("Test server", failure.ServerDisplayName);
		Assert.AreEqual("Test", failure.LanguageDisplayName);
		Assert.IsNull(fixture.Watchers.GetActiveWatcher(s_rootA));

		fixture.Time.Advance(LanguageServerFeatureProviderOptions.Default.MissingRootRetryInterval);

		await TestPolling
			.UntilAsync(
				() => fixture.Watchers.GetActiveWatcher(s_rootA) is not null,
				TestPolling.DefaultTimeout,
				"The retry should start the watcher."
			)
			.ConfigureAwait(false);

		Assert.AreSame(started, fixture.Watchers.GetActiveWatcher(s_rootA));
		Assert.ContainsSingle(fixture.Failures, "The missing root is reported once.");
	}

	[TestMethod]
	public async Task EnsureWorkspaceFileWatcherStartedAsync_WithAnotherRetryInterval_RetriesOnThatInterval()
	{
		var interval = TimeSpan.FromMinutes(2);

		using var fixture = new TestHost(options: LanguageServerFeatureProviderOptions.Default with { MissingRootRetryInterval = interval });

		fixture.Watchers.Enqueue(s_rootA, MissingRootWatcher());
		fixture.Watchers.Enqueue(s_rootA, new StubFileWatcher());

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Time.Advance(interval - TimeSpan.FromSeconds(1));

		Assert.IsNull(fixture.Watchers.GetActiveWatcher(s_rootA), "The retry waits for the whole interval.");

		fixture.Time.Advance(TimeSpan.FromSeconds(1));

		await TestPolling
			.UntilAsync(
				() => fixture.Watchers.GetActiveWatcher(s_rootA) is not null,
				TestPolling.DefaultTimeout,
				"The retry should start the watcher."
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task EnsureWorkspaceFileWatcherStartedAsync_WhenTheRootIsDeletedAndRecreated_ForwardsTheChangesMadeMeanwhile()
	{
		using var fixture = new TestHost();

		string keptPath = Path.Combine(s_rootA, "kept.test");
		string createdPath = Path.Combine(s_rootA, "created.test");

		var entry = new FileSnapshotEntry(IsDirectory: false, LastWriteTimeUtcTicks: 1, Length: 10, ContentFingerprint: 100);

		RecordingFileSnapshotTracker tracker = fixture.TrackerFor(s_rootA);

		tracker.PublishesCaptures = true;
		tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = entry };

		tracker.ExistingPaths.UnionWith([keptPath, createdPath]);

		StubFileWatcher failed = fixture.Watchers.Enqueue(s_rootA, new StubFileWatcher());

		fixture.Watchers.Enqueue(s_rootA, MissingRootWatcher());
		fixture.Watchers.Enqueue(s_rootA, new StubFileWatcher());

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [keptPath] = entry, [createdPath] = entry };

		fixture.Watchers.Fail(failed, new IOException("The root was deleted."));

		Assert.AreEqual(ProviderFailureCodes.FileWatchRootUnavailable, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.AreEqual(0, fixture.ForwardedBatchCount);

		fixture.Time.Advance(LanguageServerFeatureProviderOptions.Default.MissingRootRetryInterval);

		await TestPolling
			.UntilAsync(
				() => fixture.ForwardedBatchCount == 1,
				TestPolling.DefaultTimeout,
				"The changes made while the root was missing should reach the server."
			)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(new FileChange(createdPath, FileChangeKind.Created))], [.. fixture.ForwardedUris()]);
		Assert.ContainsSingle(fixture.Failures);
	}

	[TestMethod]
	public async Task WorkspaceFoldersChanged_AFolderThatJoinsAfterTheRootsStarted_StartsItsWatcherAndRoutesItsChanges()
	{
		using var fixture = new TestHost([s_rootA]);
		fixture.Watchers.UsePassiveWatcher(s_rootB);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		Assert.IsTrue(await fixture.Client.AddWorkspaceFolderAsync(s_rootB, CancellationToken.None).ConfigureAwait(false));

		await TestPolling
			.UntilAsync(() => fixture.TrackerFor(s_rootB).CaptureCount == 1, TestPolling.DefaultTimeout, "The new root should capture its baseline.")
			.ConfigureAwait(false);

		FileChange change = Change(s_rootB, "b.test");
		await fixture.DeliverAsync(s_rootB, change).ConfigureAwait(false);

		Assert.AreSequenceEqual([s_rootA, s_rootB], [.. fixture.Dispatcher.RootFolderPaths]);
		Assert.AreSequenceEqual([Uri(change)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([change], [.. fixture.TrackerFor(s_rootB).AppliedChanges]);
	}

	[TestMethod]
	public async Task WorkspaceFoldersChanged_AFolderThatJoinsBeforeTheRootsStarted_WaitsForTheStart()
	{
		using var fixture = new TestHost([s_rootA]);

		await fixture.Client.AddWorkspaceFolderAsync(s_rootB, CancellationToken.None).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.CreationsFor(s_rootB));
		Assert.AreSequenceEqual([s_rootA, s_rootB], [.. fixture.Dispatcher.RootFolderPaths]);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.TrackerFor(s_rootB).CaptureCount);
	}

	[TestMethod]
	public async Task WorkspaceFoldersChanged_AFolderThatLeaves_DisposesItsWatcherAndStopsRoutingToIt()
	{
		using var fixture = new TestHost([s_rootA, s_rootB]);
		fixture.Watchers.UsePassiveWatcher(s_rootB);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.Client.AddWorkspaceFolderAsync(s_rootA, CancellationToken.None).ConfigureAwait(false);
		await fixture.Client.AddWorkspaceFolderAsync(s_rootB, CancellationToken.None).ConfigureAwait(false);

		Assert.IsTrue(await fixture.Client.RemoveWorkspaceFolderAsync(s_rootB, CancellationToken.None).ConfigureAwait(false));

		Assert.AreSequenceEqual([s_rootA], [.. fixture.Dispatcher.RootFolderPaths]);
		Assert.IsNull(fixture.Watchers.GetActiveWatcher(s_rootB));

		// A path below the removed root is outside every root now, and it is forwarded as delivered.
		FileChange change = Change(s_rootB, "gone.test");
		await fixture.DeliverAsync(s_rootA, change).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.TrackerFor(s_rootB).ApplyCount);
	}

	[TestMethod]
	public async Task WorkspaceFoldersChanged_WithoutWatchSpecifications_WatchesNothing()
	{
		using var fixture = new TestHost([s_rootA], hasWatchSpecifications: false);

		await fixture.Client.AddWorkspaceFolderAsync(s_rootB, CancellationToken.None).ConfigureAwait(false);
		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.Creations);
		Assert.IsEmpty(fixture.Dispatcher.RootFolderPaths);
	}

	[TestMethod]
	public async Task WorkspaceFoldersChanged_AfterDisposal_ChangesNothing()
	{
		var fixture = new TestHost([s_rootA]);
		FakeLanguageServerClient client = fixture.Client;

		fixture.Dispatcher.Dispose();
		await client.AddWorkspaceFolderAsync(s_rootB, CancellationToken.None).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatcher.RootFolderPaths);
		Assert.IsEmpty(fixture.Watchers.CreationsFor(s_rootB));

		fixture.Dispose();
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_ForwardsAChangeOfTheDeliveringRootAndAppliesItToItsTracker()
	{
		using var fixture = new TestHost();

		FileChange change = Change(s_rootA, "a.test", FileChangeKind.Created);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, change).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.ForwardedBatchCount);
		Assert.AreSequenceEqual([Uri(change)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([change], [.. fixture.TrackerFor(s_rootA).AppliedChanges]);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_DropsAPathOwnedByAnotherActiveRoot()
	{
		using var fixture = new TestHost([s_rootA, s_rootB]);

		FileChange own = Change(s_rootA, "own.test");
		FileChange foreign = Change(s_rootB, "foreign.test");

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, own, foreign).ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(own)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([own], [.. fixture.TrackerFor(s_rootA).AppliedChanges]);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootB).ApplyCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_ForRootsThatDifferOnlyByCaseInACaseSensitiveVolume_RoutesAPathToTheRootThatSpellsItsName()
	{
		string volume = Path.Combine(TestPaths.Root, "cs");
		string upperRoot = Path.Combine(volume, "Data");
		string lowerRoot = Path.Combine(volume, "data");

		LanguageServerFeatureProviderOptions options = LanguageServerFeatureProviderOptions.Default with
		{
			IdentityPolicy = new DocumentIdentityPolicy
			{
				DefaultPathComparison = LocalPathComparisonPolicy.CaseInsensitive,
				VolumePathComparisons = new Dictionary<string, LocalPathComparisonPolicy> { [volume] = LocalPathComparisonPolicy.CaseSensitive },
			},
		};

		using var fixture = new TestHost([upperRoot, lowerRoot], options: options);

		FileChange lowerChange = Change(lowerRoot, "a.test");

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		// The watcher of the upper root reports a file of the lower root, which the lower root's own watcher owns.
		await fixture.Watchers.Creations[0].DispatchAsync(new FileChangeBatch([lowerChange]), CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);

		await fixture.Watchers.Creations[1].DispatchAsync(new FileChangeBatch([lowerChange]), CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.ForwardedBatchCount);
	}

	[TestMethod]
	[DataRow(false)]
	[DataRow(true)]
	public async Task DispatchWorkspaceChangesAsync_ForNestedRoots_ForwardsThePathOnlyThroughTheNestedRootsOwnWatcher(bool nestedRootFirst)
	{
		using var fixture = new TestHost(nestedRootFirst ? [s_nestedRoot, s_rootA] : [s_rootA, s_nestedRoot]);

		FileChange nestedChange = Change(s_nestedRoot, "nested.test");

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, nestedChange).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);

		await fixture.DeliverAsync(s_nestedRoot, nestedChange).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.ForwardedBatchCount);
		Assert.AreSequenceEqual([nestedChange], [.. fixture.TrackerFor(s_nestedRoot).AppliedChanges]);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_ForwardsAPathOfANestedRootWhoseWatcherIsInactive()
	{
		using var fixture = new TestHost([s_rootA, s_nestedRoot]);

		FileChange nestedChange = Change(s_nestedRoot, "nested.test");

		fixture.Watchers.Enqueue(s_rootA, new StubFileWatcher());

		fixture.Watchers.Enqueue(
			s_nestedRoot,
			new StubFileWatcher { StartResult = new FileWatcherStartResult(FileWatcherStartOutcome.Failed, null) }
		);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, nestedChange).ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(nestedChange)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([nestedChange], [.. fixture.TrackerFor(s_nestedRoot).AppliedChanges]);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_ForwardsAPathOutsideEveryRootAsDeliveredWithoutTrackingIt()
	{
		using var fixture = new TestHost();

		FileChange outside = Change(s_rootB, "outside.test");

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, outside).ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(outside)], [.. fixture.ForwardedUris()]);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task EnsureWorkspaceFileWatcherStartedAsync_WithoutAClient_StartsNoWatcherAndCapturesNoBaseline()
	{
		using var fixture = new TestHost(hasClient: false);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.Creations);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).CaptureCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_WithoutAClient_ForwardsNothing()
	{
		using var fixture = new TestHost(hasClient: false);

		// No watcher exists without a client, so the batch is handed to the dispatcher directly; the delivering supervisor is read only after the client check.
		await fixture
			.Dispatcher.DispatchWorkspaceChangesAsync(
				deliveringSupervisor: null!,
				new FileChangeBatch([Change(s_rootA, "a.test")]),
				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_AfterTheOwnerWasDisposed_ForwardsNothing()
	{
		using var fixture = new TestHost();

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Disposal.Signal();

		await fixture.DeliverAsync(s_rootA, Change(s_rootA, "a.test")).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_WithAnEmptyBatch_ForwardsNothing()
	{
		using var fixture = new TestHost();

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_AfterARecoverableConnectionFailure_BuffersTheBatchAndReplaysItOnRequest()
	{
		using var fixture = new TestHost();

		FileChange change = Change(s_rootA, "a.test");

		fixture.Client.SendNotificationHandler = static (_, _, _) => Task.FromException(new IOException("The connection is down."));

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, change).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
		Assert.AreSequenceEqual([1L], [.. fixture.UnhealthyGenerations]);

		Assert.Contains(
			entry => entry.Level == LogLevel.Debug && entry.Message.Contains("the batch was buffered for replay"),
			fixture.Logger.Entries
		);

		fixture.Client.SendNotificationHandler = null;

		await fixture.Dispatcher.ReplayBufferedWorkspaceChangesAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(change)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([change], [.. fixture.TrackerFor(s_rootA).AppliedChanges]);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_AfterAnUnexpectedFailure_DropsTheBatchAndLogsAWarning()
	{
		using var fixture = new TestHost();

		FileChange change = Change(s_rootA, "a.test");

		fixture.Client.SendNotificationHandler = static (_, _, _) => Task.FromException(new InvalidOperationException("The protocol was violated."));

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, change).ConfigureAwait(false);

		fixture.Client.SendNotificationHandler = null;

		await fixture.Dispatcher.ReplayBufferedWorkspaceChangesAsync(CancellationToken.None).ConfigureAwait(false);

		RecordingLogger.LogEntry warning = Assert.ContainsSingle(entry => entry.Level == LogLevel.Warning, fixture.Logger.Entries);

		Assert.Contains("Dropped 1 Test workspace change(s)", warning.Message);
		Assert.Contains(change.FilePath, warning.Message);
		Assert.AreEqual("The protocol was violated.", warning.ExceptionMessage);
		Assert.AreEqual(0, fixture.ForwardedBatchCount);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_WhenTheConnectionCannotStart_BuffersTheBatchForReplay()
	{
		using var fixture = new TestHost();

		FileChange change = Change(s_rootA, "a.test");

		fixture.EnsureConnectionStarted = static _ => Task.FromResult(false);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, change).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);

		fixture.EnsureConnectionStarted = static _ => Task.FromResult(true);

		await fixture.Dispatcher.ReplayBufferedWorkspaceChangesAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(change)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([change], [.. fixture.TrackerFor(s_rootA).AppliedChanges]);
	}

	[TestMethod]
	public async Task ReplayBufferedWorkspaceChangesAsync_AppliesTheReplayedChangesToTheirOwningRoots()
	{
		using var fixture = new TestHost([s_rootA, s_rootB]);

		FileChange inA = Change(s_rootA, "a.test");
		FileChange inB = Change(s_rootB, "b.test", FileChangeKind.Deleted);

		fixture.EnsureConnectionStarted = static _ => Task.FromResult(false);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, inA).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootB, inB).ConfigureAwait(false);

		fixture.EnsureConnectionStarted = static _ => Task.FromResult(true);

		await fixture.Dispatcher.ReplayBufferedWorkspaceChangesAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.ForwardedBatchCount);
		Assert.AreSequenceEqual([Uri(inA), Uri(inB)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([inA], [.. fixture.TrackerFor(s_rootA).AppliedChanges]);
		Assert.AreSequenceEqual([inB], [.. fixture.TrackerFor(s_rootB).AppliedChanges]);
	}

	[TestMethod]
	public async Task ReplayBufferedWorkspaceChangesAsync_AfterTheBufferPassedItsLimit_RescansTheRootsOfTheCollapsedChanges()
	{
		using var fixture = new TestHost([s_rootA, s_rootB]);

		FileChange inB = Change(s_rootB, "b.test");
		FileChange[] inA = [.. Enumerable.Range(0, WorkspaceChangeForwarder.DefaultMaxBufferedPaths).Select(i => Change(s_rootA, $"a{i}.test"))];
		FileSnapshotEntry entry = new(IsDirectory: false, LastWriteTimeUtcTicks: 1, Length: 10, ContentFingerprint: 100);

		fixture.EnsureConnectionStarted = static _ => Task.FromResult(false);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootB, inB).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, inA).ConfigureAwait(false);

		// The rescan finds what each root's tracked snapshot lacks; here one file per root stands for the collapsed changes.
		FileChange rescannedA = Change(s_rootA, "a0.test", FileChangeKind.Created);
		FileChange rescannedB = Change(s_rootB, "b.test", FileChangeKind.Created);

		fixture.TrackerFor(s_rootA).CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [rescannedA.FilePath] = entry };
		fixture.TrackerFor(s_rootB).CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [rescannedB.FilePath] = entry };
		fixture.EnsureConnectionStarted = static _ => Task.FromResult(true);

		await fixture.Dispatcher.ReplayBufferedWorkspaceChangesAsync(CancellationToken.None).ConfigureAwait(false);
		Assert.IsTrue(await fixture.Client.WaitForMethodCountAsync(WatchedFiles, 2, TestPolling.DefaultTimeout).ConfigureAwait(false));

		Assert.AreEqual(1, fixture.TrackerFor(s_rootA).ReplaceCount);
		Assert.AreEqual(1, fixture.TrackerFor(s_rootB).ReplaceCount);
		Assert.AreEqual(2, fixture.ForwardedBatchCount, "Only the two rescans reach the server; the collapsed buffer replays nothing.");
		Assert.Contains(message => message.Contains("into a rescan of their roots", StringComparison.Ordinal), fixture.Logger.Messages);
	}

	[TestMethod]
	public async Task ReplayBufferedWorkspaceChangesAsync_WithoutBufferedChanges_ForwardsNothing()
	{
		using var fixture = new TestHost();

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.Dispatcher.ReplayBufferedWorkspaceChangesAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
	}

	[TestMethod]
	public async Task Dispose_DisposesTheWatcherOfEveryRootAndStopsForwarding()
	{
		using var fixture = new TestHost([s_rootA, s_rootB]);

		StubFileWatcher watcherA = fixture.Watchers.Enqueue(s_rootA, new StubFileWatcher());
		StubFileWatcher watcherB = fixture.Watchers.Enqueue(s_rootB, new StubFileWatcher());

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Dispatcher.Dispose();

		Assert.AreEqual(1, watcherA.DisposeCount);
		Assert.AreEqual(1, watcherB.DisposeCount);

		await fixture.DeliverAsync(s_rootA, Change(s_rootA, "a.test")).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
	}

	private static readonly string s_settings = Path.Combine(TestPaths.SecondaryRoot, "settings");
	private static readonly string s_config = Path.Combine(TestPaths.Root, "config");

	private static FileSystemWatcherPayload Registered(string pattern, string baseFolder) =>
		new(pattern, FileUriConversion.FromPath(baseFolder), WatchKinds.All);

	[TestMethod]
	public async Task NegotiatedCapabilitiesChanged_AGlobForFilesTheProfileDoesNotWatch_WatchesTheFolderAndForwardsItsChanges()
	{
		using var fixture = new TestHost();
		fixture.Watchers.UsePassiveWatcher(s_settings);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		await TestPolling
			.UntilAsync(
				() => fixture.TrackerFor(s_settings).CaptureCount == 1,
				TestPolling.DefaultTimeout,
				"The registered folder should capture its own baseline."
			)
			.ConfigureAwait(false);

		FileChange change = Change(s_settings, "app.cfg", FileChangeKind.Created);
		await fixture.DeliverAsync(s_settings, change).ConfigureAwait(false);

		Assert.AreSequenceEqual([Uri(change)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([change], [.. fixture.TrackerFor(s_settings).AppliedChanges]);
		Assert.AreEqual(0, fixture.TrackerFor(s_rootA).ApplyCount);
	}

	[TestMethod]
	public async Task NegotiatedCapabilitiesChanged_WhenTheGlobIsUnregistered_DisposesTheWatchAndDropsWhatItStillDelivers()
	{
		using var fixture = new TestHost();
		fixture.Watchers.UsePassiveWatcher(s_settings);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		await TestPolling
			.UntilAsync(
				() => fixture.Watchers.GetActiveWatcher(s_settings) is not null,
				TestPolling.DefaultTimeout,
				"The registered folder should get a watcher."
			)
			.ConfigureAwait(false);

		FileChange stale = Change(s_settings, "late.cfg");

		fixture.Client.FileWatchers = [];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		Assert.IsNull(fixture.Watchers.GetActiveWatcher(s_settings));

		await fixture.DeliverAsync(s_settings, stale).ConfigureAwait(false);

		Assert.AreEqual(0, fixture.ForwardedBatchCount);
		Assert.AreEqual(0, fixture.TrackerFor(s_settings).ApplyCount);
	}

	[TestMethod]
	public async Task NegotiatedCapabilitiesChanged_WhenARegistrationKeepsTheSameFolderAndPatterns_KeepsTheRunningWatch()
	{
		using var fixture = new TestHost();
		fixture.Watchers.UsePassiveWatcher(s_settings);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		await TestPolling
			.UntilAsync(
				() => fixture.TrackerFor(s_settings).CaptureCount == 1,
				TestPolling.DefaultTimeout,
				"The registered folder should capture its own baseline."
			)
			.ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings), Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		Assert.AreEqual(1, fixture.Watchers.CreationsFor(s_settings).Count);
		Assert.AreEqual(1, fixture.TrackerFor(s_settings).CaptureCount);
	}

	[TestMethod]
	public async Task NegotiatedCapabilitiesChanged_ForAPatternTheProfileWatches_StartsNoWatch()
	{
		using var fixture = new TestHost();

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [new("**/*.test", BaseUri: null, WatchKinds.Create)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		Assert.HasCount(1, fixture.Watchers.Creations);
	}

	[TestMethod]
	public async Task NegotiatedCapabilitiesChanged_WithoutWatchSpecifications_WatchesNothing()
	{
		using var fixture = new TestHost(hasWatchSpecifications: false);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		Assert.IsEmpty(fixture.Watchers.Creations);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_ForAFileTheProfileWatchesBelowARegisteredFolder_StaysWithTheProfile()
	{
		using var fixture = new TestHost();
		fixture.Watchers.UsePassiveWatcher(s_config);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*", s_config)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		await TestPolling
			.UntilAsync(
				() => fixture.TrackerFor(s_config).CaptureCount == 1,
				TestPolling.DefaultTimeout,
				"The registered folder should capture its own baseline."
			)
			.ConfigureAwait(false);

		FileChange profileFile = Change(s_config, "a.test");
		FileChange registeredFile = Change(s_config, "b.cfg");

		await fixture.DeliverAsync(s_rootA, profileFile, registeredFile).ConfigureAwait(false);

		// The registered watch owns the file only it watches, and it is active, so the profile's delivery of that file is dropped.
		Assert.AreSequenceEqual([Uri(profileFile)], [.. fixture.ForwardedUris()]);
		Assert.AreSequenceEqual([profileFile], [.. fixture.TrackerFor(s_rootA).AppliedChanges]);
		Assert.AreEqual(0, fixture.TrackerFor(s_config).ApplyCount);

		await fixture.DeliverAsync(s_config, registeredFile).ConfigureAwait(false);

		Assert.AreSequenceEqual([registeredFile], [.. fixture.TrackerFor(s_config).AppliedChanges]);
	}

	[TestMethod]
	public async Task RestoreWorkspaceWatchingAsync_AfterARestart_FollowsTheRegistrationsOfTheNewConnection()
	{
		using var fixture = new TestHost();
		fixture.Watchers.UsePassiveWatcher(s_settings);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		await TestPolling
			.UntilAsync(
				() => fixture.Watchers.GetActiveWatcher(s_settings) is not null,
				TestPolling.DefaultTimeout,
				"The registered folder should get a watcher."
			)
			.ConfigureAwait(false);

		// The restarted connection has registered nothing yet, and raises no change for it.
		fixture.Client.FileWatchers = [];
		await fixture.Dispatcher.RestoreWorkspaceWatchingAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.IsNull(fixture.Watchers.GetActiveWatcher(s_settings));

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		await fixture.Dispatcher.RestoreWorkspaceWatchingAsync(CancellationToken.None).ConfigureAwait(false);

		Assert.IsNotNull(fixture.Watchers.GetActiveWatcher(s_settings));
		Assert.AreEqual(2, fixture.Watchers.CreationsFor(s_settings).Count);
	}

	[TestMethod]
	public async Task Dispose_DisposesTheWatchOfARegisteredFolder()
	{
		using var fixture = new TestHost();
		fixture.Watchers.UsePassiveWatcher(s_settings);

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);

		fixture.Client.FileWatchers = [Registered("*.cfg", s_settings)];
		fixture.Client.RaiseNegotiatedCapabilitiesChanged();

		await TestPolling
			.UntilAsync(
				() => fixture.Watchers.GetActiveWatcher(s_settings) is not null,
				TestPolling.DefaultTimeout,
				"The registered folder should get a watcher."
			)
			.ConfigureAwait(false);

		fixture.Dispatcher.Dispose();

		Assert.IsNull(fixture.Watchers.GetActiveWatcher(s_settings));
		Assert.AreEqual(0, fixture.Client.NegotiatedCapabilitiesChangedSubscriberCount);
	}

	[TestMethod]
	public async Task DispatchWorkspaceChangesAsync_ForARenamedChange_ForwardsTheDeleteOfTheOldPathAndTheCreateOfTheNewPathAndTracksBoth()
	{
		// The protocol has no rename, so the server learns of a renamed file as it learns of a replaced one.
		using var fixture = new TestHost();

		string oldPath = Path.Combine(s_rootA, "old.test");
		string newPath = Path.Combine(s_rootA, "new.test");

		await fixture.Dispatcher.EnsureWorkspaceFileWatcherStartedAsync(CancellationToken.None).ConfigureAwait(false);
		await fixture.DeliverAsync(s_rootA, new FileChange(newPath, FileChangeKind.Renamed, oldPath)).ConfigureAwait(false);

		Assert.AreEqual(1, fixture.ForwardedBatchCount);
		Assert.AreSequenceEqual([FileUriConversion.FromPath(oldPath), FileUriConversion.FromPath(newPath)], [.. fixture.ForwardedUris()]);

		Assert.AreSequenceEqual(
			[new FileChange(oldPath, FileChangeKind.Deleted), new FileChange(newPath, FileChangeKind.Created)],
			[.. fixture.TrackerFor(s_rootA).AppliedChanges]
		);
	}
}
