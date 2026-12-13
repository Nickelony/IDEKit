using Microsoft.Extensions.Logging;

namespace Nickelony.Toolkit.FileWatching.Tests;

/// <summary>
/// Covers the watcher lifecycle of one root folder: start, failure recovery, reconciliation and disposal.
/// </summary>
[TestClass]
public sealed partial class FileWatchSupervisorTests
{
	private static readonly FileSnapshotEntry s_entry = new(IsDirectory: false, LastWriteTimeUtcTicks: 1, Length: 10, ContentFingerprint: 100);

	private sealed class TestHost : IDisposable
	{
		private readonly object _syncRoot = new();
		private readonly List<FileWatchFailure> _failures = [];
		private readonly List<DispatchCall> _dispatches = [];
		private readonly List<Task> _backgroundTasks = [];
		private readonly List<(string Root, IReadOnlyList<FileWatchSpecification> Specifications)> _trackerCreations = [];

		internal TestHost(string? root = null, bool isEnabled = true, TimeSpan? rootRetryInterval = null, FileWatcherOptions? watcherOptions = null)
		{
			Root = root ?? TestPaths.Root;
			IsEnabled = isEnabled;

			var hooks = new FileWatchSupervisorHooks
			{
				IsEnabled = () => IsEnabled,
				IsDisposed = () => IsDisposed,

				ReportFailure = failure =>
				{
					lock (_syncRoot)
						_failures.Add(failure);
				},

				DispatchAsync = (supervisor, batch, cancellationToken) =>
				{
					int callIndex;

					lock (_syncRoot)
					{
						callIndex = _dispatches.Count;
						_dispatches.Add(new DispatchCall(supervisor, batch, cancellationToken));
					}

					return OnDispatch?.Invoke(callIndex) ?? Task.CompletedTask;
				},

				ObserveBackgroundTask = (task, _) =>
				{
					ObserveFault(task);

					lock (_syncRoot)
						_backgroundTasks.Add(task);
				},
			};

			var request = new FileWatchSupervisorRequest(
				RootFolderPath: Root,
				DisplayName: "Test",
				WatchSpecifications: [new FileWatchSpecification("*.test", IncludeSubdirectories: true)],
				FileWatcherFactory: Watchers.Factory,

				FileSnapshotTrackerFactory: (root, specifications) =>
				{
					lock (_syncRoot)
						_trackerCreations.Add((root, specifications));

					return Tracker;
				},

				rootRetryInterval,
				TimeProvider: Time,
				watcherOptions
			);

			Supervisor = new FileWatchSupervisor(request, hooks, Logger);
		}

		internal string Root { get; }

		private static void ObserveFault(Task task) => _ = task.ContinueWith(static completed => completed.Exception, TaskScheduler.Default);

		internal bool IsEnabled { get; set; }

		/// <summary>
		/// Answers the dispatch with the given call index (from zero), or <see langword="null"/> to complete
		/// every dispatch at once.
		/// </summary>
		internal Func<int, Task>? OnDispatch { get; set; }

		/// <summary>The background tasks the supervisor handed to its observer, in call order.</summary>
		internal IReadOnlyList<Task> BackgroundTasks
		{
			get
			{
				lock (_syncRoot)
					return [.. _backgroundTasks];
			}
		}

		internal bool IsDisposed { get; set; }

		internal RecordingLogger Logger { get; } = new();

		/// <summary>The clock of the supervisor, which a test advances to release a retry delay.</summary>
		internal FakeTimeProvider Time { get; } = new();

		internal RecordingFileWatcherFactory Watchers { get; } = new();

		internal RecordingFileSnapshotTracker Tracker { get; } = new();

		internal FileWatchSupervisor Supervisor { get; }

		internal IReadOnlyList<FileWatchFailure> Failures
		{
			get
			{
				lock (_syncRoot)
					return [.. _failures];
			}
		}

		internal IReadOnlyList<DispatchCall> Dispatches
		{
			get
			{
				lock (_syncRoot)
					return [.. _dispatches];
			}
		}

		internal IReadOnlyList<(string Root, IReadOnlyList<FileWatchSpecification> Specifications)> TrackerCreations
		{
			get
			{
				lock (_syncRoot)
					return [.. _trackerCreations];
			}
		}

		internal StubFileWatcher EnqueueWatcher(StubFileWatcher? watcher = null) => Watchers.Enqueue(Root, watcher ?? new StubFileWatcher());

		internal static StubFileWatcher FailingWatcher(FileWatcherStartOutcome outcome = FileWatcherStartOutcome.Failed) =>
			new() { StartResult = new FileWatcherStartResult(outcome, new IOException("The watcher could not start.")) };

		public void Dispose()
		{
			Supervisor.Dispose();
			Logger.Dispose();
		}
	}

	private readonly record struct DispatchCall(FileWatchSupervisor Supervisor, FileChangeBatch Batch, CancellationToken CancellationToken);

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_StartsOneWatcherForTheRootAndCapturesTheBaselineOnce()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(fixture.Root, Assert.ContainsSingle(fixture.Watchers.Creations).RootFolderPath);
		Assert.AreEqual(1, watcher.StartCount);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreEqual(1, fixture.Tracker.CaptureCount);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_BuildsTheTrackerForTheRootAndTheWatchSpecifications()
	{
		using var fixture = new TestHost();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		(string root, IReadOnlyList<FileWatchSpecification> specifications) = Assert.ContainsSingle(fixture.TrackerCreations);

		Assert.AreEqual(fixture.Root, root);
		Assert.AreEqual(new FileWatchSpecification("*.test", IncludeSubdirectories: true), Assert.ContainsSingle(specifications));
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheOwnerDisablesWatching_StartsNothing()
	{
		using var fixture = new TestHost(isEnabled: false);

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.Creations);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.TrackerCreations);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_ForAnEmptyRoot_StartsNothing()
	{
		using var fixture = new TestHost(root: string.Empty);

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.Creations);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_AfterTheOwnerWasDisposed_StartsNothing()
	{
		using var fixture = new TestHost();

		fixture.IsDisposed = true;

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Watchers.Creations);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheWatcherFailsToStart_ReportsTheFailureAndDisposesTheWatcher()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = fixture.EnqueueWatcher(TestHost.FailingWatcher());

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		FileWatchFailure failure = Assert.ContainsSingle(fixture.Failures);

		Assert.AreEqual(fixture.Root, failure.RootFolderPath);
		Assert.AreEqual(FileWatchFailureCodes.StartFailed, failure.Code);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(fixture.Logger.Entries);

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.AreEqual("The watcher could not start.", entry.ExceptionMessage);
		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.TrackerCreations);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheWatcherFactoryThrows_ReportsTheFailureInsteadOfThrowing()
	{
		using var fixture = new TestHost();

		fixture.Watchers.EnqueueFailure(fixture.Root, new InvalidOperationException("The factory failed."));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(FileWatchFailureCodes.StartFailed, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.AreEqual("The factory failed.", Assert.ContainsSingle(fixture.Logger.Entries).ExceptionMessage);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheRootIsMissing_ReportsItAndDisposesTheWatcher()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.AreEqual(LogLevel.Warning, Assert.ContainsSingle(fixture.Logger.Entries).Level);
		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_ADisposeFailureOfTheUnstartedWatcher_IsContainedAndLoggedAtDebugLevel()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable);

		watcher.DisposeException = new IOException("The dispose failed.");
		fixture.EnqueueWatcher(watcher);

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(fixture.Logger.Entries.Where(logged => logged.Level == LogLevel.Debug));

		Assert.Contains("Failed to dispose an unstarted Test file watcher.", entry.Message);
		Assert.AreEqual("The dispose failed.", entry.ExceptionMessage);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_RepeatedStartupFailures_AreReportedOnce()
	{
		using var fixture = new TestHost();

		fixture.EnqueueWatcher(TestHost.FailingWatcher());
		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.ContainsSingle(fixture.Failures);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_ASuccessfulStartRearmsTheFailureReport()
	{
		using var fixture = new TestHost();

		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		StubFileWatcher started = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Failures);

		fixture.Supervisor.HandleWatcherFailure(started, new IOException("The watcher died."));

		Assert.HasCount(2, fixture.Failures);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_AFailureRaisedWhileStarting_IsAbsorbedAndReportedOnceByTheStartAttempt()
	{
		using var fixture = new TestHost();

		var watcher = StubFileWatcher.FailingAtStart(fixture.Supervisor.HandleWatcherFailure);

		fixture.EnqueueWatcher(watcher);
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Watchers.Creations);
		Assert.ContainsSingle(fixture.Failures);
		Assert.Contains(entry => entry.Level == LogLevel.Debug && entry.Message.Contains("Absorbed"), fixture.Logger.Entries);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_CapturesTheBaselineOutsideTheSupervisorLock()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var releaseCapture = new ManualResetEventSlim();

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();
			releaseCapture.Wait(TestContext.CancellationToken);
		};

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		bool isActive = await Task.Run(() => fixture.Supervisor.IsWatcherActive, TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		releaseCapture.Set();

		await ensure.ConfigureAwait(false);

		Assert.IsTrue(isActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheTokenIsCanceledDuringTheCapture_DisposesTheWatcherAndTheNextCallStartsOver()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var source = new CancellationTokenSource();

		StubFileWatcher canceledWatcher = fixture.EnqueueWatcher();
		StubFileWatcher replacementWatcher = fixture.EnqueueWatcher();

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();

			// A capture that observes its token ends as soon as the token is canceled.
			fixture.Tracker.CaptureToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
			fixture.Tracker.CaptureToken.ThrowIfCancellationRequested();
		};

		Task canceledStart = fixture.Supervisor.EnsureWatcherStartedAsync(source.Token);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		await source.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			canceledStart.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
		);

		Assert.AreEqual(1, canceledWatcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);

		fixture.Tracker.OnCapture = null;

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreEqual(1, replacementWatcher.StartCount);
		Assert.AreEqual(2, fixture.Tracker.CaptureCount);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheSupervisorIsDisposedDuringTheCapture_CancelsTheCaptureAndEndsWithoutABaseline()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();

			// A capture that observes its token ends as soon as the token is canceled.
			fixture.Tracker.CaptureToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
			fixture.Tracker.CaptureToken.ThrowIfCancellationRequested();
		};

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.Dispose();

		await ensure.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(fixture.Tracker.CaptureToken.IsCancellationRequested);
		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task Dispose_WhenACallbackOfTheLifetimeTokenThrows_StillDisposesTheWatcherAndDoesNotThrow()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		fixture.Tracker.OnCapture = () =>
		{
			// The capture token is linked to the lifetime token, so this callback runs when the disposal cancels it.
			using CancellationTokenRegistration registration = fixture.Tracker.CaptureToken.Register(static () =>
				throw new InvalidOperationException("The callback failed.")
			);

			captureEntered.Set();
			fixture.Tracker.CaptureToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
			fixture.Tracker.CaptureToken.ThrowIfCancellationRequested();
		};

		Task ensure = fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.Dispose();

		await ensure.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WithACanceledToken_StartsNothing()
	{
		using var fixture = new TestHost();
		using var source = new CancellationTokenSource();

		await source.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => fixture.Supervisor.EnsureWatcherStartedAsync(source.Token));

		Assert.IsEmpty(fixture.Watchers.Creations);
		Assert.AreEqual(0, fixture.Tracker.CaptureCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_AFailureReportedFromAnotherThreadDuringAFailingStart_DoesNotDeadlockAndIsReportedOnce()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = TestHost.FailingWatcher();

		bool absorbedDuringStart = false;

		watcher.OnStart = () => absorbedDuringStart = ReportFromAnotherThread(fixture.Supervisor, watcher);

		fixture.EnqueueWatcher(watcher);
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(absorbedDuringStart, "The failure callback of another thread must return while the start is still running.");
		Assert.ContainsSingle(fixture.Watchers.Creations);
		Assert.AreEqual(FileWatchFailureCodes.StartFailed, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_AFailureReportedFromAnotherThreadDuringASuccessfulStart_IsRecoveredAfterTheBaseline()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();

		bool absorbedDuringStart = false;

		failed.OnStart = () => absorbedDuringStart = ReportFromAnotherThread(fixture.Supervisor, failed);

		StubFileWatcher replacement = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(absorbedDuringStart, "The failure callback of another thread must return while the start is still running.");
		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.AreEqual(1, failed.DisposeCount);
		Assert.AreEqual(0, replacement.DisposeCount);
		Assert.AreEqual(1, replacement.StartCount);
		Assert.AreEqual(1, fixture.Tracker.CaptureCount);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_AFailureRacingTheStartInAnyOrder_AlwaysEndsWithTheReplacementActive()
	{
		const int iterations = 200;

		for (int iteration = 0; iteration < iterations; iteration++)
		{
			using var fixture = new TestHost();

			StubFileWatcher failed = fixture.EnqueueWatcher();
			StubFileWatcher replacement = fixture.EnqueueWatcher();

			Task? failureReport = null;
			int iterationOffset = iteration;

			// The report starts on another thread and the start goes on for a varying time, so the report lands before the
			// start returns, between its return and the install, during the capture, or after the call.
			failed.OnStart = () =>
			{
				failureReport = Task.Run(
					() =>
					{
						Thread.SpinWait(iterationOffset % 5 * 2000);
						fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));
					},

					TestContext.CancellationToken
				);

				Thread.SpinWait(iterationOffset % 7 * 2000);
			};

			await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsNotNull(failureReport);

			await failureReport.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.HasCount(2, fixture.Watchers.Creations, $"Iteration {iteration} lost the failure or recovered twice.");
			Assert.AreEqual(1, failed.DisposeCount, $"Iteration {iteration}.");
			Assert.AreEqual(0, replacement.DisposeCount, $"Iteration {iteration}.");
			Assert.IsTrue(fixture.Supervisor.IsWatcherActive, $"Iteration {iteration}.");
			Assert.IsEmpty(fixture.Failures, $"Iteration {iteration}.");
		}
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheSupervisorIsDisposedDuringTheStart_DisposesTheStartedWatcherAndCapturesNothing()
	{
		using var fixture = new TestHost();
		using var startEntered = new ManualResetEventSlim();
		using var releaseStart = new ManualResetEventSlim();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		watcher.OnStart = () =>
		{
			startEntered.Set();
			releaseStart.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		var ensure = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		Assert.IsTrue(startEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		// Disposal returns while the start is still running, because the start holds no supervisor lock.
		await Task.Run(fixture.Supervisor.Dispose, TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		releaseStart.Set();

		await ensure.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.AreEqual(0, fixture.Tracker.CaptureCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Watchers.Creations);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheSupervisorIsDisposedDuringAFailingStart_ReportsNothing()
	{
		using var fixture = new TestHost();
		using var startEntered = new ManualResetEventSlim();
		using var releaseStart = new ManualResetEventSlim();

		StubFileWatcher watcher = TestHost.FailingWatcher();

		watcher.OnStart = () =>
		{
			startEntered.Set();
			releaseStart.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.EnqueueWatcher(watcher);

		var ensure = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		Assert.IsTrue(startEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.Dispose();
		releaseStart.Set();

		await ensure.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsEmpty(fixture.Failures);
		Assert.IsEmpty(fixture.Logger.Entries);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_ASecondCallDuringTheStart_WaitsForItAndStartsNoSecondWatcher()
	{
		using var fixture = new TestHost();
		using var startEntered = new ManualResetEventSlim();
		using var releaseStart = new ManualResetEventSlim();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		watcher.OnStart = () =>
		{
			startEntered.Set();
			releaseStart.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.EnqueueWatcher();

		var first = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		Assert.IsTrue(startEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		var second = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsFalse(second.IsCompleted, "The second call returns only once the running start has settled.");

		releaseStart.Set();

		await Task.WhenAll(first, second).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Watchers.Creations);
		Assert.AreEqual(1, watcher.StartCount);
		Assert.AreEqual(1, fixture.Tracker.CaptureCount);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_ASecondCallThatFollowsAFailedStart_StartsAgain()
	{
		using var fixture = new TestHost();
		using var startEntered = new ManualResetEventSlim();
		using var releaseStart = new ManualResetEventSlim();

		StubFileWatcher failing = TestHost.FailingWatcher();

		failing.OnStart = () =>
		{
			startEntered.Set();
			releaseStart.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		fixture.EnqueueWatcher(failing);

		StubFileWatcher retried = fixture.EnqueueWatcher();

		var first = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		Assert.IsTrue(startEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		var second = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		releaseStart.Set();

		await Task.WhenAll(first, second).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.AreEqual(1, retried.StartCount);
		Assert.ContainsSingle(fixture.Failures);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_ASecondCallCanceledWhileItWaits_ThrowsAndLeavesTheStartAlone()
	{
		using var fixture = new TestHost();
		using var startEntered = new ManualResetEventSlim();
		using var releaseStart = new ManualResetEventSlim();
		using var secondSource = new CancellationTokenSource();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		watcher.OnStart = () =>
		{
			startEntered.Set();
			releaseStart.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		var first = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		Assert.IsTrue(startEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		var second = Task.Run(() => fixture.Supervisor.EnsureWatcherStartedAsync(secondSource.Token), TestContext.CancellationToken);

		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);
		await secondSource.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => second.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		releaseStart.Set();

		await first.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreEqual(1, watcher.StartCount);
		Assert.AreEqual(0, watcher.DisposeCount);
	}

	[TestMethod]
	public async Task EnsureWatcherStartedAsync_WhenTheCaptureIsCanceledAfterAFailureRacedTheStart_DisposesTheWatcherWithoutRecovering()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var source = new CancellationTokenSource();

		StubFileWatcher canceledWatcher = fixture.EnqueueWatcher();
		StubFileWatcher retriedWatcher = fixture.EnqueueWatcher();

		canceledWatcher.OnStart = () => ReportFromAnotherThread(fixture.Supervisor, canceledWatcher);

		fixture.Tracker.OnCapture = () =>
		{
			captureEntered.Set();

			fixture.Tracker.CaptureToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
			fixture.Tracker.CaptureToken.ThrowIfCancellationRequested();
		};

		Task canceledStart = fixture.Supervisor.EnsureWatcherStartedAsync(source.Token);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		await source.CancelAsync().ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() =>
			canceledStart.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
		);

		Assert.AreEqual(1, canceledWatcher.DisposeCount);
		Assert.ContainsSingle(fixture.Watchers.Creations);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);

		fixture.Tracker.OnCapture = null;

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, retriedWatcher.StartCount);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task Watcher_ForwardsItsBatchesToTheDispatchCallbackNamingTheSupervisor()
	{
		using var fixture = new TestHost();
		using var cancellation = new CancellationTokenSource();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		var batch = new FileChangeBatch([new FileChange(TestPaths.Script("a.test"), FileChangeKind.Changed)]);

		await Assert.ContainsSingle(fixture.Watchers.Creations).DispatchAsync(batch, cancellation.Token).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSame(fixture.Supervisor, call.Supervisor);
		Assert.AreSame(batch, call.Batch);
		Assert.AreEqual(cancellation.Token, call.CancellationToken);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_StartsAReplacementAndDisposesTheFailedWatcher()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher replacement = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.AreEqual(1, replacement.StartCount);
		Assert.IsTrue(failed.IsDisposed);
		Assert.IsFalse(replacement.IsDisposed);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);

		Assert.Contains(entry => entry.Level == LogLevel.Warning && entry.ExceptionMessage == "The watcher died.", fixture.Logger.Entries);
		Assert.Contains(entry => entry.Level == LogLevel.Information && entry.Message.Contains("recovered successfully"), fixture.Logger.Entries);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_ThroughTheCallbackTheFactoryReceived_RunsTheRecovery()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.ContainsSingle(fixture.Watchers.Creations).OnWatcherFailed(failed, null);

		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.IsTrue(failed.IsDisposed);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_ReplaysTheDeltaMissedWhileTheWatcherWasUnavailable()
	{
		using var fixture = new TestHost();

		string changedPath = TestPaths.Script("changed.test");
		string createdPath = TestPaths.Script("created.test");
		string deletedPath = TestPaths.Script("deleted.test");

		FileSnapshotEntry modified = s_entry with { LastWriteTimeUtcTicks = 2 };

		fixture.Tracker.TrackedSnapshot = new Dictionary<string, FileSnapshotEntry> { [changedPath] = s_entry, [deletedPath] = s_entry };
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [changedPath] = modified, [createdPath] = modified };

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count > 0, TestPolling.DefaultTimeout).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSame(fixture.Supervisor, call.Supervisor);
		Assert.AreEqual(CancellationToken.None, call.CancellationToken);

		Assert.AreSequenceEqual(
			[
				new FileChange(changedPath, FileChangeKind.Changed),
				new FileChange(createdPath, FileChangeKind.Created),
				new FileChange(deletedPath, FileChangeKind.Deleted),
			],

			[.. call.Batch.Changes]
		);

		Assert.AreEqual(1, fixture.Tracker.CloneCount);
		Assert.AreEqual(1, fixture.Tracker.ReplaceCount);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WithoutAnObserveBackgroundTaskHook_LogsAFaultOfTheReconciliationAsAWarning()
	{
		using var logger = new RecordingLogger();

		string changedPath = TestPaths.Script("changed.test");

		var watchers = new RecordingFileWatcherFactory();

		var tracker = new RecordingFileSnapshotTracker
		{
			TrackedSnapshot = new Dictionary<string, FileSnapshotEntry> { [changedPath] = s_entry },
			CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [changedPath] = s_entry with { LastWriteTimeUtcTicks = 2 } },
		};

		var hooks = new FileWatchSupervisorHooks
		{
			IsEnabled = static () => true,
			IsDisposed = static () => false,
			ReportFailure = static _ => { },
			DispatchAsync = static (_, _, _) => Task.FromException(new InvalidOperationException("The dispatch failed.")),
		};

		var time = new FakeTimeProvider();

		using var supervisor = new FileWatchSupervisor(
			request: new FileWatchSupervisorRequest(
				RootFolderPath: TestPaths.Root,
				DisplayName: "Test",
				WatchSpecifications: [new FileWatchSpecification("*.test", IncludeSubdirectories: true)],
				FileWatcherFactory: watchers.Factory,
				FileSnapshotTrackerFactory: (_, _) => tracker,
				TimeProvider: time
			),

			hooks,
			logger
		);

		StubFileWatcher failed = watchers.Enqueue(TestPaths.Root, new StubFileWatcher());

		await supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		// Each pass releases the retry delay the previous failed attempt armed, until the attempts are used up and the fault is observed.
		await TestPolling
			.UntilAsync(
				() =>
				{
					time.Advance(TimeSpan.FromSeconds(5));
					return logger.Entries.Any(entry => entry.Message.Contains("reconciliation failed", StringComparison.Ordinal));
				},

				TestPolling.DefaultTimeout
			)
			.ConfigureAwait(false);

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(
			logger.Entries.Where(logged => logged.Message.Contains("reconciliation failed", StringComparison.Ordinal))
		);

		Assert.AreEqual(LogLevel.Warning, entry.Level);
		Assert.Contains("Test file watcher recovery reconciliation failed.", entry.Message);
		Assert.AreEqual("The dispatch failed.", entry.ExceptionMessage);
	}

	[TestMethod]
	public async Task RescanAsync_DispatchesWhatTheTrackedSnapshotLacksAndKeepsTheWatcher()
	{
		using var fixture = new TestHost();

		string changedPath = TestPaths.Script("changed.test");
		string createdPath = TestPaths.Script("created.test");

		fixture.Tracker.TrackedSnapshot = new Dictionary<string, FileSnapshotEntry> { [changedPath] = s_entry };

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry>
		{
			[changedPath] = s_entry with { LastWriteTimeUtcTicks = 2 },
			[createdPath] = s_entry,
		};

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSame(fixture.Supervisor, call.Supervisor);

		Assert.AreSequenceEqual(
			[new FileChange(changedPath, FileChangeKind.Changed), new FileChange(createdPath, FileChangeKind.Created)],
			[.. call.Batch.Changes]
		);

		Assert.AreEqual(1, fixture.Tracker.ReplaceCount);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.AreEqual(0, watcher.DisposeCount);
	}

	[TestMethod]
	public async Task RescanAsync_PassesItsTokenToTheDispatch()
	{
		using var fixture = new TestHost();
		using var source = new CancellationTokenSource();

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [TestPaths.Script("created.test")] = s_entry };

		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);
		await fixture.Supervisor.RescanAsync(source.Token).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreEqual(source.Token, call.CancellationToken);
	}

	[TestMethod]
	public async Task RescanAsync_WhenTheTokenIsCanceledDuringTheCapture_EndsCanceledAndDispatchesNothing()
	{
		using var fixture = new TestHost();
		using var source = new CancellationTokenSource();

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [TestPaths.Script("created.test")] = s_entry };

		// A capture that observes its token ends as soon as the token is canceled.
		fixture.Tracker.OnReplace = source.Cancel;

		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		await Assert.ThrowsAsync<OperationCanceledException>(() => fixture.Supervisor.RescanAsync(source.Token));

		Assert.IsEmpty(fixture.Dispatches);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task RescanAsync_WhenTheSupervisorIsDisposedDuringTheCapture_CancelsTheCaptureAndDispatchesNothing()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [TestPaths.Script("created.test")] = s_entry };

		fixture.Tracker.OnReplace = () =>
		{
			captureEntered.Set();
			fixture.Tracker.ReplaceToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
		};

		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		var rescan = Task.Run(() => fixture.Supervisor.RescanAsync(TestContext.CancellationToken), TestContext.CancellationToken);

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.Dispose();

		await rescan.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(fixture.Tracker.ReplaceToken.IsCancellationRequested);
		Assert.IsEmpty(fixture.Dispatches);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheSupervisorIsDisposedDuringTheRecoveryCapture_CancelsTheCaptureAndDispatchesNothing()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [TestPaths.Script("created.test")] = s_entry };

		fixture.Tracker.OnReplace = () =>
		{
			captureEntered.Set();
			fixture.Tracker.ReplaceToken.WaitHandle.WaitOne(TestPolling.DefaultTimeout);
		};

		StubFileWatcher failed = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		fixture.Supervisor.Dispose();

		await TestPolling.UntilAsync(() => fixture.Tracker.ReplaceToken.IsCancellationRequested, TestPolling.DefaultTimeout).ConfigureAwait(false);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatches);
	}

	[TestMethod]
	public async Task RescanAsync_WithoutARunningWatcher_DoesNothing()
	{
		using var fixture = new TestHost();

		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [TestPaths.Script("created.test")] = s_entry };

		await fixture.Supervisor.RescanAsync(TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatches);
		Assert.AreEqual(0, fixture.Tracker.CloneCount);
		Assert.AreEqual(0, fixture.Tracker.ReplaceCount);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_DecidesADeletionThroughTheTracker_NotTheFileSystem()
	{
		using var fixture = new TestHost();
		using var folder = new TemporaryFolder("WatchSupervisorDelta_");

		// The file exists on the real disk, but the scripted file system of the tracker lists no path, so only the tracker can call it deleted.
		string stillOnDisk = LocalPath.Normalize(Path.Combine(folder.Path, "still-there.test"));
		File.WriteAllText(stillOnDisk, "return 1");

		fixture.Tracker.TrackedSnapshot = new Dictionary<string, FileSnapshotEntry> { [stillOnDisk] = s_entry };
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry>();

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Dispatches.Count > 0, TestPolling.DefaultTimeout).ConfigureAwait(false);

		DispatchCall call = Assert.ContainsSingle(fixture.Dispatches);

		Assert.AreSequenceEqual([new FileChange(stillOnDisk, FileChangeKind.Deleted)], [.. call.Batch.Changes]);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheTrackerSaysAMissingPathStillExists_ReplaysNoDeletion()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("skipped.test");

		fixture.Tracker.TrackedSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry };
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry>();

		fixture.Tracker.ExistingPaths.Add(path);

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Tracker.ReplaceCount == 1, TestPolling.DefaultTimeout).ConfigureAwait(false);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatches);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenNothingChangedWhileTheWatcherWasUnavailable_ReplaysNothing()
	{
		using var fixture = new TestHost();

		string path = TestPaths.Script("same.test");

		fixture.Tracker.TrackedSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry };
		fixture.Tracker.CurrentSnapshot = new Dictionary<string, FileSnapshotEntry> { [path] = s_entry };

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		await TestPolling.UntilAsync(() => fixture.Tracker.ReplaceCount == 1, TestPolling.DefaultTimeout).ConfigureAwait(false);
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsEmpty(fixture.Dispatches);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_ReturnsBeforeTheRecoveryCaptureFinishes()
	{
		using var fixture = new TestHost();
		using var captureEntered = new ManualResetEventSlim();
		using var releaseCapture = new ManualResetEventSlim();

		bool captureFinished = false;

		fixture.Tracker.OnReplace = () =>
		{
			captureEntered.Set();
			releaseCapture.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
			Volatile.Write(ref captureFinished, true);
		};

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.IsFalse(Volatile.Read(ref captureFinished));
		Assert.IsTrue(captureEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);

		releaseCapture.Set();

		await TestPolling.UntilAsync(() => Volatile.Read(ref captureFinished), TestPolling.DefaultTimeout).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_FromAWatcherThatWasAlreadyReplaced_IsIgnored()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher replacement = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));
		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died again."));

		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.IsFalse(replacement.IsDisposed);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.Contains(entry => entry.Level == LogLevel.Debug && entry.Message.Contains("stale"), fixture.Logger.Entries);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_AfterTheOwnerWasDisposed_DoesNothing()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.IsDisposed = true;
		fixture.Supervisor.HandleWatcherFailure(watcher, new IOException("The watcher died."));

		Assert.ContainsSingle(fixture.Watchers.Creations);
		Assert.IsFalse(watcher.IsDisposed);
		Assert.IsEmpty(fixture.Logger.Entries);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheReplacementCannotStart_ReportsTheFailureOnce()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher firstReplacement = fixture.EnqueueWatcher(TestHost.FailingWatcher());

		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		FileWatchFailure failure = Assert.ContainsSingle(fixture.Failures);

		Assert.AreEqual(fixture.Root, failure.RootFolderPath);
		Assert.AreEqual(FileWatchFailureCodes.RecoveryFailed, failure.Code);
		Assert.IsTrue(firstReplacement.IsDisposed);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.Contains(entry => entry.Level == LogLevel.Warning && entry.Message.Contains("could not be restarted"), fixture.Logger.Entries);

		// A later failure callback finds no active watcher, so it retries the replacement without reporting the root a second time.
		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died again."));

		Assert.HasCount(3, fixture.Watchers.Creations);
		Assert.ContainsSingle(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheWatcherFactoryThrowsDuringRecovery_ReportsTheFailure()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Watchers.EnqueueFailure(fixture.Root, new InvalidOperationException("The factory failed."));
		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.AreEqual(FileWatchFailureCodes.RecoveryFailed, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.IsTrue(failed.IsDisposed);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.Contains(entry => entry.ExceptionMessage == "The factory failed.", fixture.Logger.Entries);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenTheRootIsMissing_ReportsItOnceAndStaysUnwatched()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher replacement = fixture.EnqueueWatcher(TestHost.FailingWatcher(FileWatcherStartOutcome.RootUnavailable));

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.AreEqual(FileWatchFailureCodes.RootUnavailable, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.IsTrue(replacement.IsDisposed);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.Contains(entry => entry.Level == LogLevel.Information && entry.Message.Contains("remains unavailable"), fixture.Logger.Entries);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_AFailureRaisedWhileTheReplacementStarts_IsAbsorbedWithoutANestedRecovery()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();

		var replacement = StubFileWatcher.FailingAtStart(fixture.Supervisor.HandleWatcherFailure);

		fixture.EnqueueWatcher(replacement);
		fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.HasCount(2, fixture.Watchers.Creations);
		Assert.ContainsSingle(fixture.Failures);
		Assert.IsTrue(replacement.IsDisposed);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhenEveryReplacementFailsAsItStarts_RecoversABoundedNumberOfTimesAndThenReportsTheFailure()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		List<StubFileWatcher> replacements = [];

		for (int index = 0; index < WatcherRecoveryCoordinator.MaxChainedRecoveries * 3; index++)
		{
			var replacement = new StubFileWatcher();

			replacement.OnStart = () => fixture.Supervisor.HandleWatcherFailure(replacement, new IOException("The replacement died as it started."));

			replacements.Add(replacement);
			fixture.EnqueueWatcher(replacement);
		}

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.HasCount(1 + WatcherRecoveryCoordinator.MaxChainedRecoveries, fixture.Watchers.Creations);
		Assert.AreEqual(FileWatchFailureCodes.RecoveryFailed, Assert.ContainsSingle(fixture.Failures).Code);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsTrue(replacements[WatcherRecoveryCoordinator.MaxChainedRecoveries - 1].IsDisposed, "The last replacement is released.");
	}

	[TestMethod]
	public async Task HandleWatcherFailure_WhileTheReplacementStarts_DoesNotHoldTheSupervisorLock()
	{
		using var fixture = new TestHost();
		using var startEntered = new ManualResetEventSlim();
		using var releaseStart = new ManualResetEventSlim();

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher replacement = fixture.EnqueueWatcher();

		replacement.OnStart = () =>
		{
			startEntered.Set();
			releaseStart.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
		};

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		var recovery = Task.Run(
			() => fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died.")),
			TestContext.CancellationToken
		);

		Assert.IsTrue(startEntered.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken));

		bool isActive = await Task.Run(() => fixture.Supervisor.IsWatcherActive, TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsFalse(isActive);

		await Task.Run(fixture.Supervisor.Dispose, TestContext.CancellationToken)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		releaseStart.Set();

		await recovery.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, replacement.DisposeCount);
		Assert.IsTrue(failed.IsDisposed);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_AFailureOfTheReplacementReportedFromAnotherThreadDuringItsStart_IsRecoveredAgain()
	{
		using var fixture = new TestHost();

		StubFileWatcher failed = fixture.EnqueueWatcher();
		StubFileWatcher replacement = fixture.EnqueueWatcher();

		bool absorbedDuringStart = false;

		replacement.OnStart = () => absorbedDuringStart = ReportFromAnotherThread(fixture.Supervisor, replacement);

		StubFileWatcher third = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(failed, new IOException("The watcher died."));

		Assert.IsTrue(absorbedDuringStart, "The failure callback of another thread must return while the start is still running.");
		Assert.HasCount(3, fixture.Watchers.Creations);
		Assert.IsTrue(failed.IsDisposed);
		Assert.IsTrue(replacement.IsDisposed);
		Assert.IsFalse(third.IsDisposed);
		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.IsEmpty(fixture.Failures);
	}

	[TestMethod]
	public async Task HandleWatcherFailure_ASuccessfulRecoveryRearmsTheFailureReport()
	{
		using var fixture = new TestHost();

		StubFileWatcher first = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		StubFileWatcher recovered = fixture.EnqueueWatcher();

		fixture.EnqueueWatcher(TestHost.FailingWatcher());

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.HandleWatcherFailure(first, new IOException("The watcher died."));

		Assert.ContainsSingle(fixture.Failures);

		fixture.Supervisor.HandleWatcherFailure(first, new IOException("The watcher died again."));

		Assert.IsTrue(fixture.Supervisor.IsWatcherActive);
		Assert.ContainsSingle(fixture.Failures);

		fixture.Supervisor.HandleWatcherFailure(recovered, new IOException("The recovered watcher died."));

		Assert.HasCount(2, fixture.Failures);
	}

	[TestMethod]
	public void ApplyTrackedChanges_HandsTheChangesToTheSnapshotTracker()
	{
		using var fixture = new TestHost();

		FileChange[] changes = [new(TestPaths.Script("a.test"), FileChangeKind.Changed), new(TestPaths.Script("b.test"), FileChangeKind.Deleted)];

		fixture.Supervisor.ApplyTrackedChanges(changes);

		Assert.AreEqual(1, fixture.Tracker.ApplyCount);
		Assert.AreSequenceEqual(changes, [.. fixture.Tracker.AppliedChanges]);
	}

	[TestMethod]
	public void Constructor_DoesNotCreateTheSnapshotTracker()
	{
		using var fixture = new TestHost();

		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);

		fixture.Supervisor.Dispose();

		Assert.IsEmpty(fixture.TrackerCreations);
	}

	[TestMethod]
	public async Task Dispose_DisposesTheActiveWatcherOnceAndDeactivatesTheSupervisor()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = fixture.EnqueueWatcher();

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.Dispose();
		fixture.Supervisor.Dispose();

		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.IsFalse(fixture.Supervisor.IsWatcherActive);
	}

	[TestMethod]
	public async Task Dispose_AWatcherDisposeFailure_IsContainedAndLoggedAtDebugLevel()
	{
		using var fixture = new TestHost();

		StubFileWatcher watcher = fixture.EnqueueWatcher(new StubFileWatcher { DisposeException = new IOException("The dispose failed.") });

		await fixture.Supervisor.EnsureWatcherStartedAsync(TestContext.CancellationToken).ConfigureAwait(false);

		fixture.Supervisor.Dispose();

		RecordingLogger.LogEntry entry = Assert.ContainsSingle(fixture.Logger.Entries);

		Assert.AreEqual(1, watcher.DisposeCount);
		Assert.AreEqual(LogLevel.Debug, entry.Level);
		Assert.Contains("Failed to dispose the Test file watcher.", entry.Message);
		Assert.AreEqual("The dispose failed.", entry.ExceptionMessage);
	}

	/// <summary>
	/// Reports a failure of the watcher from a pool thread and waits for the callback to return, as the error thread
	/// of a native watcher does.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the callback returned
	/// within the default timeout; otherwise, <see langword="false"/>.
	/// </returns>
	private bool ReportFromAnotherThread(FileWatchSupervisor supervisor, IFileWatcher watcher)
	{
		return Task.Run(() => supervisor.HandleWatcherFailure(watcher, new IOException("The watcher died.")), TestContext.CancellationToken)
			.Wait(TestPolling.DefaultTimeout, TestContext.CancellationToken);
	}

	public required TestContext TestContext { get; set; }
}
