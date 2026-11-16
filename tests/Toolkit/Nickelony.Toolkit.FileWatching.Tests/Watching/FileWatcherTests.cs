using System.Collections.Concurrent;
using Microsoft.Extensions.Logging;

namespace Nickelony.Toolkit.FileWatching.Tests;

[TestClass]
public sealed class FileWatcherTests
{
	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_FoldsDeleteThenCreateForSamePathIntoOneChange()
	{
		using var folder = new TemporaryDirectory("FileWatcherCoalesce_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileChangeBatch? dispatchedBatch = null;

		await using var watcher = new FileWatcher(
			rootFolder,

			(batch, _) =>
			{
				dispatchedBatch = batch;
				return Task.CompletedTask;
			},

			watchSpecifications
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Deleted);
		QueueChangeForTest(watcher, filePath, FileChangeKind.Created);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.IsNotNull(dispatchedBatch);
		Assert.AreEqual(1, dispatchedBatch.Count);
		Assert.AreEqual(filePath, dispatchedBatch.Entries[0].FilePath);
		Assert.AreEqual(FileChangeKind.Changed, dispatchedBatch.Entries[0].Kind);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_NormalizesEquivalentPathFormsBeforeCoalescing()
	{
		using var folder = new TemporaryDirectory("FileWatcherNormalize_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileChangeBatch? dispatchedBatch = null;

		Directory.CreateDirectory(Path.Combine(rootFolder, "Scripts"));

		await using var watcher = new FileWatcher(
			rootFolder,

			(batch, _) =>
			{
				dispatchedBatch = batch;
				return Task.CompletedTask;
			},

			watchSpecifications
		);

		string normalizedPath = Path.Combine(rootFolder, "Scripts", "test.ext");
		string alternatePath = normalizedPath.Replace(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);

		QueueChangeForTest(watcher, normalizedPath, FileChangeKind.Changed);
		QueueChangeForTest(watcher, alternatePath, FileChangeKind.Changed);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.IsNotNull(dispatchedBatch);
		Assert.AreEqual(1, dispatchedBatch.Count);
		Assert.AreEqual(LocalPath.Normalize(normalizedPath), dispatchedBatch.Entries[0].FilePath);
		Assert.AreEqual(FileChangeKind.Changed, dispatchedBatch.Entries[0].Kind);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDeleteCreateRetryIsNeeded_FoldsTheRetriedPairIntoOneChange()
	{
		using var folder = new TemporaryDirectory("FileWatcherRetryPair_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileChangeBatch? dispatchedBatch = null;
		int dispatchAttemptCount = 0;

		await using var watcher = new FileWatcher(
			rootFolder,

			(batch, _) =>
			{
				dispatchAttemptCount++;

				if (dispatchAttemptCount == 1)
					throw new IOException("Simulated dispatch failure.");

				dispatchedBatch = batch;
				return Task.CompletedTask;
			},

			watchSpecifications
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Deleted);
		QueueChangeForTest(watcher, filePath, FileChangeKind.Created);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.AreEqual(2, dispatchAttemptCount);
		Assert.IsNotNull(dispatchedBatch);
		Assert.AreEqual(1, dispatchedBatch.Count);
		Assert.AreEqual(FileChangeKind.Changed, dispatchedBatch.Entries[0].Kind);
	}

	[TestMethod]
	public void Start_MissingRootFolder_ReportsMissingRootWithoutStartingWatchers()
	{
		string rootFolder = Path.Combine(Path.GetTempPath(), "FileWatcherMissing_" + Guid.NewGuid().ToString("N"));

		using var watcher = new FileWatcher(
			rootFolder,
			(_, _) => Task.CompletedTask,
			[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
		);

		FileWatcherStartResult startResult = watcher.Start();

		Assert.AreEqual(FileWatcherStartOutcome.RootFolderMissing, startResult.Outcome);
		Assert.IsNull(startResult.Exception);
		Assert.AreEqual(0, watcher.ActiveWatcherCount);
	}

	[TestMethod]
	public void Start_FileSystemWatcherFactoryThrows_ReturnsStartupFailedAndException()
	{
		using var folder = new TemporaryDirectory("FileWatcherFactoryThrow_");
		string rootFolder = folder.Path;

		using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: false)],
			createFileSystemWatcher: static (_, _) => throw new InvalidOperationException("Simulated watcher creation failure.")
		);

		FileWatcherStartResult startResult = watcher.Start();

		Assert.AreEqual(FileWatcherStartOutcome.StartupFailed, startResult.Outcome);
		Assert.IsNotNull(startResult.Exception);
		Assert.IsTrue(watcher.IsDisposed);
	}

	[TestMethod]
	public void Start_FileSystemWatcherFactoryReturnsNull_ReturnsStartupFailedAndDisposesWatcher()
	{
		using var folder = new TemporaryDirectory("FileWatcherFactoryNull_");
		string rootFolder = folder.Path;

		using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: false)],
			createFileSystemWatcher: static (_, _) => null!
		);

		FileWatcherStartResult startResult = watcher.Start();

		Assert.AreEqual(FileWatcherStartOutcome.StartupFailed, startResult.Outcome);
		Assert.IsNotNull(startResult.Exception);
		Assert.IsTrue(watcher.IsDisposed);
	}

	[TestMethod]
	public void Start_WhenAWatcherReportsAnErrorWhileItIsStarting_StopsAndNotifiesInsteadOfDroppingTheError()
	{
		using var folder = new TemporaryDirectory("FileWatcherActivationError_");

		string rootFolder = folder.Path;
		int watcherFailedCallCount = 0;

		FileWatcher watcher = null!;

		// Raise the error inside the exact window between registering the watcher and activating it: a watcher that
		// is not registered yet is treated as an unknown (superseded) watcher and its failure would be dropped.
		watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: false)],
			onWatcherFailed: (_, _) => Interlocked.Increment(ref watcherFailedCallCount)
		)
		{
			TestHooks = new FileWatcherTestHooks
			{
				WatcherActivation = activated => watcher.HandleWatcherFailure(new IOException("Simulated activation failure."), activated),
			},
		};

		using (watcher)
		{
			FileWatcherStartOutcome startOutcome = watcher.Start().Outcome;

			Assert.AreEqual(FileWatcherStartOutcome.StartupFailed, startOutcome);
			Assert.AreEqual(1, Volatile.Read(ref watcherFailedCallCount));
			Assert.AreEqual(0, watcher.ActiveWatcherCount);
			Assert.IsTrue(watcher.IsDisposed);
		}
	}

	[TestMethod]
	public void HandleWatcherFailure_ForAWatcherOutsideTheCurrentSet_IsIgnored()
	{
		using var folder = new TemporaryDirectory("FileWatcherSuperseded_");
		int watcherFailedCallCount = 0;

		using var watcher = new FileWatcher(
			rootFolderPath: folder.Path,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: false)],
			onWatcherFailed: (_, _) => Interlocked.Increment(ref watcherFailedCallCount)
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		using var supersededWatcher = new FileSystemWatcher();

		// An error that a superseded watcher raised late belongs to a set that was replaced, so it neither stops the current set nor notifies.
		watcher.HandleWatcherFailure(new IOException("Simulated late failure."), supersededWatcher);

		Assert.AreEqual(1, watcher.ActiveWatcherCount);
		Assert.AreEqual(0, Volatile.Read(ref watcherFailedCallCount));
		Assert.IsFalse(watcher.IsDisposed);
	}

	[TestMethod]
	public void Start_AfterStartupFailureOnSameInstance_ReturnsDisposed()
	{
		using var folder = new TemporaryDirectory("FileWatcherRetryAfterFailure_");
		string rootFolder = folder.Path;

		using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: false)],
			createFileSystemWatcher: static (_, _) => throw new InvalidOperationException("Simulated watcher creation failure.")
		);

		FileWatcherStartResult firstStartResult = watcher.Start();
		FileWatcherStartResult retryResult = watcher.Start();

		Assert.AreEqual(FileWatcherStartOutcome.StartupFailed, firstStartResult.Outcome);
		Assert.IsNotNull(firstStartResult.Exception);
		Assert.AreEqual(FileWatcherStartOutcome.Disposed, retryResult.Outcome);
		Assert.IsNull(retryResult.Exception);
		Assert.IsTrue(watcher.IsDisposed);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDispatchFails_RetainsBatchForRetry()
	{
		using var folder = new TemporaryDirectory("FileWatcherRetry_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileChangeBatch? dispatchedBatch = null;
		int dispatchAttemptCount = 0;

		using var logger = new RecordingLogger(LogLevel.Debug);

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,

			dispatchAsync: (batch, _) =>
			{
				dispatchAttemptCount++;

				if (dispatchAttemptCount == 1)
					throw new IOException("Simulated dispatch failure.");

				dispatchedBatch = batch;
				return Task.CompletedTask;
			},

			watchSpecifications,
			logger: logger.CreateLogger<FileWatcher>()
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.AreEqual(2, dispatchAttemptCount);
		Assert.IsNotNull(dispatchedBatch);
		Assert.AreEqual(1, dispatchedBatch.Count);
		Assert.AreEqual(filePath, dispatchedBatch.Entries[0].FilePath);
		Assert.AreEqual(FileChangeKind.Changed, dispatchedBatch.Entries[0].Kind);

		Assert.Contains(
			log =>
				log.Contains("File watcher dispatch failed", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("Simulated dispatch failure.", StringComparison.Ordinal)
				&& log.Contains(rootFolder, StringComparison.OrdinalIgnoreCase)
				&& log.Contains("1 queued change", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDispatchIsCanceled_RetainsBatchForRetry()
	{
		using var folder = new TemporaryDirectory("FileWatcherCanceled_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileChangeBatch? dispatchedBatch = null;
		int dispatchAttemptCount = 0;

		using var logger = new RecordingLogger(LogLevel.Debug);

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,

			dispatchAsync: (batch, _) =>
			{
				dispatchAttemptCount++;

				if (dispatchAttemptCount == 1)
					throw new OperationCanceledException("Simulated dispatch cancellation.");

				dispatchedBatch = batch;
				return Task.CompletedTask;
			},

			watchSpecifications,
			logger: logger.CreateLogger<FileWatcher>()
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.AreEqual(2, dispatchAttemptCount);
		Assert.IsNotNull(dispatchedBatch);
		Assert.AreEqual(1, dispatchedBatch.Count);
		Assert.AreEqual(filePath, dispatchedBatch.Entries[0].FilePath);
		Assert.AreEqual(FileChangeKind.Changed, dispatchedBatch.Entries[0].Kind);

		Assert.Contains(
			log =>
				log.Contains("File watcher dispatch failed", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("Simulated dispatch cancellation.", StringComparison.Ordinal)
				&& log.Contains("retrying in 250 ms", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDispatchKeepsFailing_LogsBoundedRetryAndGivesUp()
	{
		using var folder = new TemporaryDirectory("FileWatcherBackoff_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		int watcherFailedCallCount = 0;

		using var logger = new RecordingLogger(LogLevel.Debug);

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => throw new IOException("Persistent dispatch failure."),
			watchSpecifications,
			onWatcherFailed: (_, _) => Interlocked.Increment(ref watcherFailedCallCount),
			logger: logger.CreateLogger<FileWatcher>()
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.Contains(
			log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("retrying in 250 ms", StringComparison.OrdinalIgnoreCase),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.Contains(
			log => log.StartsWith("Debug|", StringComparison.Ordinal) && log.Contains("retrying in 500 ms", StringComparison.OrdinalIgnoreCase),
			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		Assert.Contains(
			log =>
				log.StartsWith("Warn|", StringComparison.Ordinal)
				&& log.Contains("3 times in a row", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("were dropped", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("notified", StringComparison.OrdinalIgnoreCase),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);

		// The bounded retry gives up after the final attempt and notifies the owner exactly once.
		Assert.AreEqual(1, Volatile.Read(ref watcherFailedCallCount));
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDispatchKeepsFailing_ReportsWatcherFailureAfterBoundedRetries()
	{
		using var folder = new TemporaryDirectory("FileWatcherEscalate_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		int watcherFailedCallCount = 0;
		Exception? reportedException = null;

		var watcherFailed = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => throw new IOException("Persistent dispatch failure."),
			watchSpecifications,

			onWatcherFailed: (_, exception) =>
			{
				watcherFailedCallCount++;
				reportedException = exception;

				watcherFailed.TrySetResult(true);
			}
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		for (int i = 0; i < 5; i++)
			await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		// The escalation notification runs outside the dispatch operation so the owner can dispose from it.
		await watcherFailed.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, watcherFailedCallCount);
		Assert.IsInstanceOfType<IOException>(reportedException);
		Assert.AreEqual(0, watcher.ActiveWatcherCount);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenTheRootWasRenamed_ReportsAWatcherFailureAndDispatchesNothing()
	{
		using var folder = new TemporaryDirectory("FileWatcherRenamedRoot_");

		string rootFolder = Path.Combine(folder.Path, "root");
		string movedFolder = Path.Combine(folder.Path, "moved");

		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		_ = Directory.CreateDirectory(rootFolder);

		int dispatchCount = 0;
		var watcherFailed = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,

			dispatchAsync: (_, _) =>
			{
				dispatchCount++;
				return Task.CompletedTask;
			},

			watchSpecifications,
			onWatcherFailed: (_, exception) => watcherFailed.TrySetResult(exception)
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		Directory.Move(rootFolder, movedFolder);
		QueueChangeForTest(watcher, Path.Combine(rootFolder, "a.ext"), FileChangeKind.Changed);

		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Exception? reported = await watcherFailed.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsInstanceOfType<DirectoryNotFoundException>(reported);
		Assert.AreEqual(0, dispatchCount);
		Assert.AreEqual(0, watcher.ActiveWatcherCount);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDispatchEscalates_StopsWatchingAndDropsTheBatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherEscalationDrop_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		int watcherFailedCallCount = 0;
		int dispatchAttemptCount = 0;

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,

			dispatchAsync: (_, _) =>
			{
				Interlocked.Increment(ref dispatchAttemptCount);
				throw new IOException("Persistent dispatch failure.");
			},

			watchSpecifications,
			onWatcherFailed: (_, _) => Interlocked.Increment(ref watcherFailedCallCount)
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		for (int i = 0; i < 3; i++)
			await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.AreEqual(1, Volatile.Read(ref watcherFailedCallCount));
		Assert.AreEqual(3, Volatile.Read(ref dispatchAttemptCount));
		Assert.AreEqual(0, watcher.ActiveWatcherCount);

		// Bounded retry: the dropped batch is not delivered by a later attempt, and the owner is not notified again.
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(3, Volatile.Read(ref dispatchAttemptCount));
		Assert.AreEqual(1, Volatile.Read(ref watcherFailedCallCount));
	}

	[TestMethod]
	public async Task Dispose_DuringActiveDispatch_DoesNotFaultDispatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherDispose_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var dispatchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowDispatchToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolder,

			async (_, _) =>
			{
				dispatchStarted.TrySetResult(true);
				await allowDispatchToFinish.Task.ConfigureAwait(false);
			},

			watchSpecifications
		);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);
		Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

		Task completedTask = await Task.WhenAny(dispatchStarted.Task, Task.Delay(TimeSpan.FromSeconds(5), TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreSame(dispatchStarted.Task, completedTask);

		// Disposal is non-blocking: it completes without waiting for the in-flight dispatch.
		var disposeTask = Task.Run(watcher.Dispose, TestContext.CancellationToken);

		await disposeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
		Assert.IsFalse(dispatchTask.IsCompleted);

		allowDispatchToFinish.TrySetResult(true);

		await dispatchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenDispatchFailsAfterDisposal_DropsTheDrainedBatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherDisposeNoFlush_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var dispatchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstDispatchToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		FileChangeBatch? dispatchedBatch = null;
		int dispatchAttemptCount = 0;

		await using var watcher = new FileWatcher(
			rootFolder,

			async (batch, _) =>
			{
				dispatchAttemptCount++;

				if (dispatchAttemptCount == 1)
				{
					dispatchStarted.TrySetResult(true);
					await allowFirstDispatchToFinish.Task.ConfigureAwait(false);

					throw new IOException("Simulated dispatch failure after disposal.");
				}

				dispatchedBatch = batch;
			},

			watchSpecifications
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);
		Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

		await dispatchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		var disposeTask = Task.Run(watcher.Dispose, TestContext.CancellationToken);

		await disposeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		allowFirstDispatchToFinish.TrySetResult(true);

		await dispatchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		// Disposal drops the drained batch: it is neither requeued nor delivered by another attempt.
		Assert.AreEqual(1, dispatchAttemptCount);
		Assert.IsNull(dispatchedBatch);
	}

	[TestMethod]
	public async Task DisposeAsync_DuringActiveDispatch_DropsRequeuedBatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherDisposeRetry_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var dispatchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstDispatchToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		FileChangeBatch? dispatchedBatch = null;
		int dispatchAttemptCount = 0;

		await using var watcher = new FileWatcher(
			rootFolder,

			async (batch, _) =>
			{
				dispatchAttemptCount++;

				if (dispatchAttemptCount == 1)
				{
					dispatchStarted.TrySetResult(true);
					await allowFirstDispatchToFinish.Task.ConfigureAwait(false);

					throw new IOException("Simulated dispatch failure during disposal.");
				}

				dispatchedBatch = batch;
			},

			watchSpecifications
		);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);
		Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

		await dispatchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Task disposeTask = watcher.DisposeAsync().AsTask();

		await disposeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		allowFirstDispatchToFinish.TrySetResult(true);

		await dispatchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		// Disposal drops the drained batch: it is neither requeued nor delivered by another attempt.
		Assert.AreEqual(1, dispatchAttemptCount);
		Assert.IsNull(dispatchedBatch);
	}

	[TestMethod]
	public async Task DisposeAsync_ConcurrentCallers_BothCompleteWithoutFaults()
	{
		using var folder = new TemporaryDirectory("FileWatcherConcurrentDispose_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var dispatchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowDispatchToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolder,

			async (_, _) =>
			{
				dispatchStarted.TrySetResult(true);
				await allowDispatchToFinish.Task.ConfigureAwait(false);
			},

			watchSpecifications
		);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);
		Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

		await dispatchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Task firstDisposeTask = watcher.DisposeAsync().AsTask();
		Task secondDisposeTask = watcher.DisposeAsync().AsTask();

		await Task.WhenAll(firstDisposeTask, secondDisposeTask)
			.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(watcher.IsDisposed);

		allowDispatchToFinish.TrySetResult(true);

		await dispatchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task Dispose_WithinDispatchCallback_CompletesWithoutBlockingDispatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherReentrant_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileWatcher? watcher = null;

		watcher = new FileWatcher(
			rootFolder,

			(_, _) =>
			{
				// Disposal is non-blocking, so the dispatch callback may dispose its own watcher.
				watcher!.Dispose();
				throw new IOException("Dispatch stops after the reentrant disposal.");
			},

			watchSpecifications
		);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);

		Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

		await dispatchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(watcher.IsDisposed);
	}

	[TestMethod]
	public async Task Dispose_DuringActiveDispatch_CancelsTheDispatchCancellationToken()
	{
		using var folder = new TemporaryDirectory("FileWatcherDisposeToken_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var dispatchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var tokenCancellationObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowDispatchToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolder,

			async (_, cancellationToken) =>
			{
				using CancellationTokenRegistration cancellationRegistration = cancellationToken.Register(() =>
					tokenCancellationObserved.TrySetResult(true)
				);

				dispatchStarted.TrySetResult(true);

				await allowDispatchToFinish.Task.ConfigureAwait(false);
			},

			watchSpecifications
		);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);
		Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

		await dispatchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		await watcher.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		// Disposal cancels the lifetime token so an in-flight dispatch can observe it and unwind promptly.
		await tokenCancellationObserved.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		allowDispatchToFinish.TrySetResult(true);

		await dispatchTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task ReportErrorForTest_WithPendingChanges_WaitsForFailureHandlerBeforeRecoveryDispatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherRecoveryOrdering_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var failureHandlerEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFailureHandlerToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var recoveryDispatchStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int dispatchObservedBeforeFailureHandlerFinished = 0;

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,

			dispatchAsync: (_, _) =>
			{
				if (!allowFailureHandlerToFinish.Task.IsCompleted)
					Interlocked.Exchange(ref dispatchObservedBeforeFailureHandlerFinished, 1);

				recoveryDispatchStarted.TrySetResult(true);
				return Task.CompletedTask;
			},

			watchSpecifications,

			onWatcherFailed: (_, _) =>
			{
				failureHandlerEntered.TrySetResult(true);
				allowFailureHandlerToFinish.Task.GetAwaiter().GetResult();
			}
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);
		var errorTask = Task.Run(() => ReportErrorForTest(watcher, new IOException("Simulated watcher failure.")), TestContext.CancellationToken);

		await failureHandlerEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		// The dispatch callback latches whether it started before the failure handler returned, so releasing the
		// handler and completing the recovery proves the ordering without a bounded timing window.
		allowFailureHandlerToFinish.TrySetResult(true);

		await errorTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
		await recoveryDispatchStarted.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref dispatchObservedBeforeFailureHandlerFinished));
	}

	[TestMethod]
	public void Dispose_WhenPendingChangesExistAndNoDispatchIsActive_DropsBufferedBatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherDisposeFlush_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		FileChangeBatch? dispatchedBatch = null;

		using var watcher = new FileWatcher(
			rootFolder,

			(batch, _) =>
			{
				dispatchedBatch = batch;
				return Task.CompletedTask;
			},

			watchSpecifications
		);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);

		watcher.Dispose();

		Assert.IsNull(dispatchedBatch);
	}

	[TestMethod]
	public void Dispose_WhenBufferedChangesExist_DoesNotDeadlockCallerContext()
	{
		using var folder = new TemporaryDirectory("FileWatcherDisposeContext_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var disposeCompleted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		Exception? failure = null;

		var thread = new Thread(() =>
		{
			SynchronizationContext.SetSynchronizationContext(new NonPumpingSynchronizationContext());

			try
			{
				using var watcher = new FileWatcher(rootFolder, async (_, _) => await Task.Yield(), watchSpecifications);

				QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);

				watcher.Dispose();
				disposeCompleted.TrySetResult(true);
			}
			catch (Exception exception)
			{
				failure = exception;
				disposeCompleted.TrySetException(exception);
			}
			finally
			{
				SynchronizationContext.SetSynchronizationContext(null);
			}
		})
		{
			IsBackground = true,
		};

		thread.Start();

		Assert.IsTrue(disposeCompleted.Task.Wait(TimeSpan.FromSeconds(5), TestContext.CancellationToken));
		Assert.IsTrue(thread.Join(TimeSpan.FromSeconds(1)));
		Assert.IsNull(failure);
	}

	[TestMethod]
	public void Start_UsesConfiguredWatchSpecifications()
	{
		using var folder = new TemporaryDirectory("FileWatcherSpecs_");
		string rootFolder = folder.Path;

		using var watcher = new FileWatcher(
			rootFolder,
			(_, _) => Task.CompletedTask,

			watchSpecifications:
			[
				new FileWatchSpecification("*.ext", IncludeSubdirectories: true),
				new FileWatchSpecification(".example.*", IncludeSubdirectories: false),
			]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);
		Assert.AreEqual(2, watcher.ActiveWatcherCount);
	}

	[TestMethod]
	public async Task ReportErrorForTest_ConcurrentWithDispose_LeavesNoActiveWatchers()
	{
		using var folder = new TemporaryDirectory("FileWatcherErrorDispose_");
		string rootFolder = folder.Path;

		for (int i = 0; i < 50; i++)
		{
			await using var watcher = new FileWatcher(
				rootFolder,
				(_, _) => Task.CompletedTask,
				[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
			);

			Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

			var errorTask = Task.Run(() => ReportErrorForTest(watcher, new IOException("Simulated watcher failure.")), TestContext.CancellationToken);
			var disposeTask = Task.Run(watcher.Dispose, TestContext.CancellationToken);

			await Task.WhenAll(errorTask, disposeTask).ConfigureAwait(false);

			Assert.IsTrue(watcher.IsDisposed);
			Assert.AreEqual(0, watcher.ActiveWatcherCount);
		}
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[Timeout(120000, CooperativeCancellation = true)]
	[OSCondition(OperatingSystems.Windows)]
	public async Task Start_WhenWatchedDirectoryIsDeleted_StopsWatchersFromTheWatcherCallback()
	{
		int observedFailureCount = 0;

		// Whether deleting a watched directory raises a real FileSystemWatcher error is a race with handle
		// invalidation and is not contractual, so a missed event is tolerated; the probe requires at least one
		// observed callback instead of forcing every iteration to win the race.
		for (int iteration = 0; iteration < 10 && observedFailureCount == 0; iteration++)
		{
			using var folder = new TemporaryDirectory("FileWatcherRealError_");
			string watchedDirectory = Path.Combine(folder.Path, "watched");
			Directory.CreateDirectory(watchedDirectory);

			var failureObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			await using var watcher = new FileWatcher(
				rootFolderPath: watchedDirectory,
				dispatchAsync: (_, _) => Task.CompletedTask,
				watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: true)],
				onWatcherFailed: (_, _) => failureObserved.TrySetResult(true)
			);

			Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

			// Deleting the watched directory raises a real FileSystemWatcher error on the watcher callback thread;
			// the handler disposes the watchers synchronously from that callback and must not deadlock.
			Directory.Delete(watchedDirectory, recursive: true);

			Task completedTask = await Task.WhenAny(failureObserved.Task, Task.Delay(TimeSpan.FromSeconds(2), TestContext.CancellationToken))
				.ConfigureAwait(false);

			if (ReferenceEquals(completedTask, failureObserved.Task))
			{
				observedFailureCount++;
				Assert.AreEqual(0, watcher.ActiveWatcherCount);
			}
		}

		Assert.IsGreaterThanOrEqualTo(
			1,
			observedFailureCount,
			"At least one iteration must observe a real watcher error callback on the callback thread."
		);
	}

	[TestMethod]
	public void ReportErrorForTest_WhenFailureHandlerThrows_LogsWarningAndStopsWatching()
	{
		using var folder = new TemporaryDirectory("FileWatchFailureCallback_");
		string rootFolder = folder.Path;
		using var logger = new RecordingLogger(LogLevel.Warning);

		using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: true)],
			onWatcherFailed: (_, _) => throw new InvalidOperationException("Simulated watcher failure callback exception."),
			logger: logger.CreateLogger<FileWatcher>()
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		ReportErrorForTest(watcher, new IOException("Simulated watcher failure."));

		Assert.AreEqual(0, watcher.ActiveWatcherCount);

		Assert.Contains(
			log =>
				log.Contains("File watcher failure handler threw.", StringComparison.OrdinalIgnoreCase)
				&& log.Contains("Simulated watcher failure callback exception.", StringComparison.Ordinal),

			logger.Logs,
			string.Join(Environment.NewLine, logger.Logs)
		);
	}

	[TestMethod]
	public void Start_AfterFailure_ResetsFailureReportingForNextFailureSequence()
	{
		using var folder = new TemporaryDirectory("FileWatcherRestart_");

		string rootFolder = folder.Path;
		int failureCount = 0;

		using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => Task.CompletedTask,
			watchSpecifications: [new FileWatchSpecification("*.ext", IncludeSubdirectories: true)],
			onWatcherFailed: (_, _) => failureCount++
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		ReportErrorForTest(watcher, new IOException("Simulated watcher failure 1."));

		Assert.AreEqual(1, failureCount);
		Assert.AreEqual(0, watcher.ActiveWatcherCount);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		ReportErrorForTest(watcher, new IOException("Simulated watcher failure 2."));

		Assert.AreEqual(2, failureCount);
		Assert.AreEqual(0, watcher.ActiveWatcherCount);
	}

	[TestMethod]
	public async Task Start_ConcurrentWithDispose_LeavesNoActiveWatchers()
	{
		using var folder = new TemporaryDirectory("FileWatcherStartDispose_");
		string rootFolder = folder.Path;

		for (int i = 0; i < 50; i++)
		{
			var watcher = new FileWatcher(
				rootFolder,
				(_, _) => Task.CompletedTask,
				[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
			);

			Task<FileWatcherStartOutcome> startTask = Task.Run(() => watcher.Start().Outcome);
			var disposeTask = Task.Run(watcher.Dispose, TestContext.CancellationToken);

			await Task.WhenAll(startTask, disposeTask).ConfigureAwait(false);

			Assert.IsTrue(watcher.IsDisposed);
			Assert.AreEqual(0, watcher.ActiveWatcherCount);

			watcher.Dispose();
		}
	}

	[TestMethod]
	[OSCondition(OperatingSystems.Windows)]
	public void Start_WhenAlreadyStarted_ReportsAlreadyRunning()
	{
		using var folder = new TemporaryDirectory("FileWatcherAlreadyRunning_");

		using var watcher = new FileWatcher(
			folder.Path,
			(_, _) => Task.CompletedTask,
			[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);
		Assert.AreEqual(FileWatcherStartOutcome.AlreadyRunning, watcher.Start().Outcome);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Start_RealFileSystemWatcher_ForwardsCreatedFileThroughDebouncedDispatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherRealEvents_");
		var dispatchedBatch = new TaskCompletionSource<FileChangeBatch>(TaskCreationOptions.RunContinuationsAsynchronously);

		string filePath = Path.Combine(folder.Path, "created.ext");

		await using var watcher = new FileWatcher(
			folder.Path,

			(batch, _) =>
			{
				dispatchedBatch.TrySetResult(batch);
				return Task.CompletedTask;
			},

			[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		FileChangeBatch batch = await RunFileOperationWithEventRetryAsync(() => File.WriteAllText(filePath, "return 1"), () => dispatchedBatch.Task)
			.ConfigureAwait(false);

		string normalizedFilePath = LocalPath.Normalize(filePath);

		Assert.Contains(
			entry => string.Equals(entry.FilePath, normalizedFilePath, StringComparison.OrdinalIgnoreCase),
			batch.Entries,
			string.Join(Environment.NewLine, batch.Entries.Select(entry => entry.FilePath))
		);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Start_RealFileSystemWatcher_ForwardsRenamedFileThroughDebouncedDispatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherRealRename_");

		string originalPath = Path.Combine(folder.Path, "original.ext");
		string renamedPath = Path.Combine(folder.Path, "renamed.ext");
		string normalizedRenamedPath = LocalPath.Normalize(renamedPath);

		var renamedEndpointDispatched = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			folder.Path,

			(batch, _) =>
			{
				if (batch.Entries.Any(entry => string.Equals(entry.FilePath, normalizedRenamedPath, StringComparison.OrdinalIgnoreCase)))
					renamedEndpointDispatched.TrySetResult(true);

				return Task.CompletedTask;
			},

			[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		await RunFileOperationWithEventRetryAsync(
				() =>
				{
					File.WriteAllText(originalPath, "return 1");
					File.Move(originalPath, renamedPath, overwrite: true);
				},

				() => renamedEndpointDispatched.Task
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Start_RealFileSystemWatcher_RenameIntoTheWatchedSet_SuppressesTheNonMatchingEndpoint()
	{
		using var folder = new TemporaryDirectory("FileWatcherRealRenameFilterIn_");

		string originalPath = Path.Combine(folder.Path, "original.other");
		string renamedPath = Path.Combine(folder.Path, "renamed.ext");
		string normalizedOriginalPath = LocalPath.Normalize(originalPath);
		string normalizedRenamedPath = LocalPath.Normalize(renamedPath);

		var matchingEndpointDispatched = new TaskCompletionSource<FileChangeBatch>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			folder.Path,

			(batch, _) =>
			{
				if (
					batch.Entries.Any(entry =>
						string.Equals(entry.FilePath, normalizedRenamedPath, StringComparison.OrdinalIgnoreCase)
						&& entry.Kind == FileChangeKind.Created
					)
				)
				{
					matchingEndpointDispatched.TrySetResult(batch);
				}

				return Task.CompletedTask;
			},

			[new FileWatchSpecification("*.ext", IncludeSubdirectories: true)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		// The FileSystemWatcher raises the Renamed event when either name matches its filter, and here only the new
		// name does: the create of the matching new name is forwarded and the delete of the old, non-matching name
		// is suppressed.
		FileChangeBatch batch = await RunFileOperationWithEventRetryAsync(
				() =>
				{
					File.WriteAllText(originalPath, "return 1");
					File.Move(originalPath, renamedPath, overwrite: true);
				},

				() => matchingEndpointDispatched.Task
			)
			.ConfigureAwait(false);

		Assert.Contains(
			entry => string.Equals(entry.FilePath, normalizedRenamedPath, StringComparison.OrdinalIgnoreCase) && entry.Kind == FileChangeKind.Created,
			batch.Entries
		);

		Assert.DoesNotContain(
			entry => string.Equals(entry.FilePath, normalizedOriginalPath, StringComparison.OrdinalIgnoreCase),
			batch.Entries,
			string.Join(Environment.NewLine, batch.Entries.Select(entry => entry.FilePath))
		);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Start_RealFileSystemWatcher_WithTheWildcardFilter_DeliversACreatedChangeForANewDirectory()
	{
		using var folder = new TemporaryDirectory("FileWatcherRealDirectoryCreated_");

		string directoryPath = Path.Combine(folder.Path, "created-folder");
		string normalizedDirectoryPath = LocalPath.Normalize(directoryPath);

		var delivered = new ConcurrentQueue<FileChange>();

		await using var watcher = new FileWatcher(
			folder.Path,

			(batch, _) =>
			{
				foreach (FileChange entry in batch.Entries)
					delivered.Enqueue(entry);

				return Task.CompletedTask;
			},

			[new FileWatchSpecification("*", IncludeSubdirectories: true)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		Directory.CreateDirectory(directoryPath);

		await TestPolling
			.UntilAsync(
				() =>
					delivered.Any(entry =>
						string.Equals(entry.FilePath, normalizedDirectoryPath, StringComparison.OrdinalIgnoreCase)
						&& entry.Kind == FileChangeKind.Created
					),

				TimeSpan.FromSeconds(15),
				"No Created change for the new directory was delivered."
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	[TestCategory(TestCategories.Integration)]
	[OSCondition(OperatingSystems.Windows)]
	[Timeout(120000, CooperativeCancellation = true)]
	public async Task Start_RealFileSystemWatcher_WithAFileFilter_DeliversNoChangeForACreatedOrMovedDirectoryWhoseNameDoesNotMatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherRealDirectoryFiltered_");
		using var outsideFolder = new TemporaryDirectory("FileWatcherRealDirectorySource_");

		string movedSourcePath = Path.Combine(outsideFolder.Path, "moved-folder");
		string movedPath = Path.Combine(folder.Path, "moved-folder");
		string createdPath = Path.Combine(folder.Path, "created-folder");
		string liveFilePath = Path.Combine(folder.Path, "live.cs");

		string normalizedMovedPath = LocalPath.Normalize(movedPath);
		string normalizedCreatedPath = LocalPath.Normalize(createdPath);
		string normalizedLiveFilePath = LocalPath.Normalize(liveFilePath);

		Directory.CreateDirectory(movedSourcePath);
		File.WriteAllText(Path.Combine(movedSourcePath, "inner.cs"), "class Inner;");

		var delivered = new ConcurrentQueue<FileChange>();

		await using var watcher = new FileWatcher(
			folder.Path,

			(batch, _) =>
			{
				foreach (FileChange entry in batch.Entries)
					delivered.Enqueue(entry);

				return Task.CompletedTask;
			},

			[new FileWatchSpecification("*.cs", IncludeSubdirectories: true)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		Directory.Move(movedSourcePath, movedPath);
		Directory.CreateDirectory(createdPath);

		// The matching file proves the watcher is live. Changes reach the owner in the order the file system raised them,
		// so the folders' changes would already be delivered by the time this one arrives.
		File.WriteAllText(liveFilePath, "class Live;");

		await TestPolling
			.UntilAsync(
				() => delivered.Any(entry => string.Equals(entry.FilePath, normalizedLiveFilePath, StringComparison.OrdinalIgnoreCase)),
				TimeSpan.FromSeconds(15),
				"The change for the matching file was not delivered, so the watcher is not live."
			)
			.ConfigureAwait(false);

		Assert.DoesNotContain(
			entry =>
				string.Equals(entry.FilePath, normalizedMovedPath, StringComparison.OrdinalIgnoreCase)
				|| string.Equals(entry.FilePath, normalizedCreatedPath, StringComparison.OrdinalIgnoreCase),

			delivered,
			string.Join(Environment.NewLine, delivered.Select(entry => entry.FilePath))
		);
	}

	[TestMethod]
	public void Constructor_WithEmptyWatchSpecifications_ThrowsArgumentException()
	{
		using var folder = new TemporaryDirectory("FileWatcherValidation_");
		Assert.ThrowsExactly<ArgumentException>(() => new FileWatcher(folder.Path, (_, _) => Task.CompletedTask, []));
	}

	[TestMethod]
	public void Start_ThroughTheInterface_ReportsStartedThenAlreadyRunning_AndDisposeIsTerminal()
	{
		using var folder = new TemporaryDirectory("FileWatcherInterface_");

		IFileWatcher watcher = new FileWatcher(
			folder.Path,
			(_, _) => Task.CompletedTask,
			[new FileWatchSpecification("*.ext", IncludeSubdirectories: false)]
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);
		Assert.AreEqual(FileWatcherStartOutcome.AlreadyRunning, watcher.Start().Outcome);

		watcher.Dispose();
		watcher.Dispose();

		Assert.AreEqual(FileWatcherStartOutcome.Disposed, watcher.Start().Outcome);
	}

	[TestMethod]
	public async Task DisposeAsync_WhenALifetimeCancellationCallbackThrows_StillCompletesDisposal()
	{
		using var folder = new TemporaryDirectory("FileWatcherThrowingCancelCallback_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		CancellationToken dispatchToken = default;

		await using var watcher = new FileWatcher(
			rootFolder,

			(_, cancellationToken) =>
			{
				dispatchToken = cancellationToken;
				return Task.CompletedTask;
			},

			watchSpecifications
		);

		QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		using CancellationTokenRegistration registration = dispatchToken.Register(static () =>
			throw new InvalidOperationException("Simulated throwing cancellation callback.")
		);

		await watcher.DisposeAsync().AsTask().WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(watcher.IsDisposed);
	}

	[TestMethod]
	public async Task Dispose_DuringFailedDispatch_DropsTheDrainedBatch()
	{
		using var folder = new TemporaryDirectory("FileWatcherDisposeRace_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		for (int iteration = 0; iteration < 25; iteration++)
		{
			var dispatchDrained = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
			var allowDispatchFailure = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			FileChangeBatch? laterBatch = null;
			int dispatchAttemptCount = 0;

			var watcher = new FileWatcher(
				rootFolder,

				async (batch, _) =>
				{
					if (Interlocked.Increment(ref dispatchAttemptCount) == 1)
					{
						dispatchDrained.TrySetResult(true);
						await allowDispatchFailure.Task.ConfigureAwait(false);

						throw new IOException("Simulated dispatch failure.");
					}

					laterBatch = batch;
				},

				watchSpecifications
			);

			try
			{
				string filePath = Path.Combine(rootFolder, "test.ext");

				QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);
				Task dispatchTask = DispatchPendingChangesForTestAsync(watcher);

				await dispatchDrained.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

				Task disposeTask = watcher.DisposeAsync().AsTask();

				allowDispatchFailure.TrySetResult(true);

				await Task.WhenAll(dispatchTask, disposeTask.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken)).ConfigureAwait(false);

				// Disposal drops the drained batch instead of flushing or requeueing it.
				Assert.AreEqual(1, dispatchAttemptCount);
				Assert.IsNull(laterBatch);
			}
			finally
			{
				await watcher.DisposeAsync().ConfigureAwait(false);
			}
		}
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenOwnerDisposesFromTheFailureNotification_DisposesWithoutThrowing()
	{
		using var folder = new TemporaryDirectory("FileWatcherOwnerDisposeRecovery_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];

		var ownerNotified = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Exception? ownerDisposeFailure = null;
		FileWatcher? watcher = null;

		try
		{
			watcher = new FileWatcher(
				rootFolderPath: rootFolder,
				dispatchAsync: (_, _) => throw new IOException("Persistent dispatch failure."),
				watchSpecifications,

				onWatcherFailed: (failedWatcher, _) =>
				{
					try
					{
						failedWatcher.Dispose();
					}
					catch (Exception exception)
					{
						ownerDisposeFailure = exception;
					}

					ownerNotified.TrySetResult(true);
				}
			);

			QueueChangeForTest(watcher, Path.Combine(rootFolder, "test.ext"), FileChangeKind.Changed);

			for (int i = 0; i < 5; i++)
				await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

			await ownerNotified.Task.WaitAsync(TimeSpan.FromSeconds(10), TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsNull(ownerDisposeFailure, ownerDisposeFailure?.ToString());
			Assert.IsTrue(watcher.IsDisposed);
			Assert.AreEqual(0, watcher.ActiveWatcherCount);
		}
		finally
		{
			if (watcher is not null)
				await watcher.DisposeAsync().ConfigureAwait(false);
		}
	}

	[TestMethod]
	public async Task DispatchPendingChangesForTestAsync_WhenOwnerRestartsTheWatcher_NotifiesAgainAfterANewFailureSequence()
	{
		using var folder = new TemporaryDirectory("FileWatcherEscalationRestart_");

		string rootFolder = folder.Path;
		FileWatchSpecification[] watchSpecifications = [new("*.ext", IncludeSubdirectories: true)];
		int notificationCount = 0;

		var secondNotification = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		await using var watcher = new FileWatcher(
			rootFolderPath: rootFolder,
			dispatchAsync: (_, _) => throw new IOException("Persistent dispatch failure."),
			watchSpecifications,

			onWatcherFailed: (_, _) =>
			{
				if (Interlocked.Increment(ref notificationCount) >= 2)
					secondNotification.TrySetResult(true);
			}
		);

		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		string filePath = Path.Combine(rootFolder, "test.ext");

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		for (int i = 0; i < 3; i++)
			await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		await TestPolling.UntilAsync(() => Volatile.Read(ref notificationCount) >= 1, TimeSpan.FromSeconds(10)).ConfigureAwait(false);

		Assert.AreEqual(1, Volatile.Read(ref notificationCount));

		// Restarting the watcher re-arms the failure notification; the next failure sequence notifies again.
		Assert.AreEqual(FileWatcherStartOutcome.Started, watcher.Start().Outcome);

		QueueChangeForTest(watcher, filePath, FileChangeKind.Changed);

		// The restart also began the dispatch failures again: the first failure of the new sequence is retried, not escalated.
		await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		Assert.AreEqual(1, Volatile.Read(ref notificationCount));

		for (int i = 0; i < 2; i++)
			await DispatchPendingChangesForTestAsync(watcher).ConfigureAwait(false);

		await secondNotification.Task.WaitAsync(TimeSpan.FromSeconds(20), TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsGreaterThanOrEqualTo(2, Volatile.Read(ref notificationCount));
	}

	/// <summary>
	/// Runs a file-system mutation and waits for its watcher effect, repeating both once when the first wait observes
	/// no event.
	/// </summary>
	/// <typeparam name="TResult">The effect the watcher is expected to dispatch.</typeparam>
	/// <param name="fileOperation">The file-system mutation that raises the watcher event.</param>
	/// <param name="waitForDispatch">Waits for the debounced dispatch that observes the effect.</param>
	/// <returns>The dispatched effect observed by the watcher.</returns>
	/// <remarks>
	/// A dropped event retries once with the same mutation.
	/// </remarks>
	private static async Task<TResult> RunFileOperationWithEventRetryAsync<TResult>(Action fileOperation, Func<Task<TResult>> waitForDispatch)
	{
		const int maxAttempts = 2;

		for (int attempt = 1; ; attempt++)
		{
			fileOperation();

			try
			{
				return await waitForDispatch().WaitAsync(TimeSpan.FromSeconds(15)).ConfigureAwait(false);
			}
			catch (TimeoutException) when (attempt < maxAttempts)
			{
				// The event was missed; redo the mutation and wait once more.
			}
		}
	}

	private static void QueueChangeForTest(FileWatcher watcher, string filePath, FileChangeKind changeKind) =>
		watcher.QueueChange(filePath, changeKind);

	private static Task DispatchPendingChangesForTestAsync(FileWatcher watcher) => watcher.DispatchPendingChangesAsync();

	private static void ReportErrorForTest(FileWatcher watcher, Exception exception) => watcher.HandleWatcherFailure(exception);

	private sealed class NonPumpingSynchronizationContext : SynchronizationContext
	{
		public override void Post(SendOrPostCallback d, object? state)
		{
			// Posted continuations are intentionally ignored.
		}

		public override void Send(SendOrPostCallback d, object? state) => d(state);
	}

	public required TestContext TestContext { get; set; }
}
