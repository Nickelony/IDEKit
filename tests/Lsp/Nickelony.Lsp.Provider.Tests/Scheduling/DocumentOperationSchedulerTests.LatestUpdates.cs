using System.Runtime.CompilerServices;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class DocumentOperationSchedulerTests
{
	[TestMethod]
	public async Task EnqueueLatestUpdateAsync_SerializesRunningWorkAndSkipsSupersededPendingUpdates()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int secondStarted = 0;
		int thirdStarted = 0;

		Task firstTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);
			}
		);

		await firstStarted.Task.ConfigureAwait(false);

		Task secondTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				Interlocked.Increment(ref secondStarted);
				return Task.CompletedTask;
			}
		);

		Task thirdTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				// The pending update runs only after the running update finished; checking the release point inside the
				// delegate keeps the serialization assertion free of timing windows.
				Assert.IsTrue(allowFirstToFinish.Task.IsCompleted, "A pending latest update must wait for the running update before it executes.");

				Interlocked.Increment(ref thirdStarted);
				return Task.CompletedTask;
			}
		);

		allowFirstToFinish.TrySetResult(true);

		await Task.WhenAll(firstTask, secondTask, thirdTask).ConfigureAwait(false);

		Assert.AreEqual(0, secondStarted);
		Assert.AreEqual(1, thirdStarted);
	}

	[TestMethod]
	public async Task EnqueueLatestUpdateAsync_SupersedingPendingWork_DoesNotCancelRunningUpdate()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var secondQueued = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int thirdStarted = 0;

		Task firstTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			async cancellationToken =>
			{
				firstStarted.TrySetResult(true);
				await secondQueued.Task.ConfigureAwait(false);

				Assert.IsFalse(cancellationToken.IsCancellationRequested, "Enqueuing a newer update should not cancel the already-running update.");
				Assert.IsNotNull(cancellationToken.WaitHandle, "The running update should keep owning its token source until it finishes.");

				await allowFirstToFinish.Task.ConfigureAwait(false);
			}
		);

		await firstStarted.Task.ConfigureAwait(false);

		Task secondTask = scheduler.EnqueueLatestUpdateAsync(TestPaths.Script("test.ext"), _ => Task.CompletedTask);

		Task thirdTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				// The superseding update runs only after the running update finished; checking the release point
				// inside the delegate keeps the serialization assertion free of timing windows.
				Assert.IsTrue(allowFirstToFinish.Task.IsCompleted, "A superseding update must not start before the running update finishes.");

				Interlocked.Increment(ref thirdStarted);
				return Task.CompletedTask;
			}
		);

		secondQueued.TrySetResult(true);
		allowFirstToFinish.TrySetResult(true);

		await Task.WhenAll(firstTask, secondTask, thirdTask).ConfigureAwait(false);

		Assert.AreEqual(1, thirdStarted);
	}

	[TestMethod]
	public async Task EnqueueLatestUpdateAsync_AfterTheUpdateSettled_ReleasesItsCancellationSource()
	{
		var scheduler = new DocumentOperationScheduler();

		CancellationToken updateToken = default;

		await scheduler
			.EnqueueLatestUpdateAsync(
				TestPaths.Script("test.ext"),

				cancellationToken =>
				{
					updateToken = cancellationToken;
					return Task.CompletedTask;
				}
			)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		// The caller's task settles before the node releases the source, so the release is awaited instead of assumed.
		await TestPolling
			.UntilAsync(
				() =>
				{
					try
					{
						_ = updateToken.WaitHandle;
						return false;
					}
					catch (ObjectDisposedException)
					{
						return true;
					}
				},

				TestPolling.DefaultTimeout,
				"The scheduler must release the cancellation source of a settled update."
			)
			.ConfigureAwait(false);
	}

	[TestMethod]
	public async Task EnqueueLatestUpdateAsync_AfterTheUpdateSettled_ReleasesThePath()
	{
		var scheduler = new DocumentOperationScheduler();

		(Task updateTask, WeakReference path) = EnqueueUpdateForAFreshPath(scheduler);

		await updateTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The caller's task settles before the node forgets the path, so the release is awaited instead of assumed.
		await TestPolling
			.UntilAsync(
				() =>
				{
					GC.Collect();
					GC.WaitForPendingFinalizers();

					return !path.IsAlive;
				},

				TestPolling.DefaultTimeout,
				"The scheduler must not retain the path of a settled update."
			)
			.ConfigureAwait(false);

		// The scheduler stays reachable during the collections, so the wait cannot succeed because the whole scheduler was collected.
		GC.KeepAlive(scheduler);
	}

	[TestMethod]
	public async Task CancelLatestUpdate_WithAnEquivalentPath_SkipsThePendingUpdate()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		string canonicalFilePath = TestPaths.Script("test.ext");
		string aliasedFilePath = Path.Combine(TestPaths.Script("."), "test.ext");

		int pendingRan = 0;

		Task firstTask = scheduler.EnqueueLatestUpdateAsync(
			canonicalFilePath,

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);
			}
		);

		await firstStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task pendingTask = scheduler.EnqueueLatestUpdateAsync(
			canonicalFilePath,

			_ =>
			{
				Interlocked.Increment(ref pendingRan);
				return Task.CompletedTask;
			}
		);

		scheduler.CancelLatestUpdate(aliasedFilePath);
		allowFirstToFinish.TrySetResult(true);

		await firstTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await pendingTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, pendingRan);
	}

	[TestMethod]
	public async Task CancelLatestUpdate_SkipsPendingUpdateWithoutRunningItsDelegate()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int pendingRan = 0;

		Task firstTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);
			}
		);

		await firstStarted.Task.ConfigureAwait(false);

		Task pendingTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				Interlocked.Increment(ref pendingRan);
				return Task.CompletedTask;
			}
		);

		scheduler.CancelLatestUpdate(TestPaths.Script("test.ext"));
		allowFirstToFinish.TrySetResult(true);

		await firstTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await pendingTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, pendingRan);
	}

	[TestMethod]
	public async Task CancelAllLatestUpdates_SkipsEveryPendingUpdate()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var secondStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowSecondToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int pendingRan = 0;

		Task runningFirst = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("first.ext"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);
			}
		);

		Task runningSecond = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("second.ext"),

			async _ =>
			{
				secondStarted.TrySetResult(true);
				await allowSecondToFinish.Task.ConfigureAwait(false);
			}
		);

		await Task.WhenAll(firstStarted.Task, secondStarted.Task)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Task pendingFirst = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("first.ext"),

			_ =>
			{
				Interlocked.Increment(ref pendingRan);
				return Task.CompletedTask;
			}
		);

		Task pendingSecond = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("second.ext"),

			_ =>
			{
				Interlocked.Increment(ref pendingRan);
				return Task.CompletedTask;
			}
		);

		scheduler.CancelAllLatestUpdates();

		allowFirstToFinish.TrySetResult(true);
		allowSecondToFinish.TrySetResult(true);

		await Task.WhenAll(runningFirst, runningSecond).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
		await Task.WhenAll(pendingFirst, pendingSecond).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, pendingRan);
	}

	[TestMethod]
	public async Task CancelLatestUpdate_WhenRunningUpdateWasSuperseded_StopsTheRunningDelegate()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var secondQueued = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int firstCancellationObserved = 0;

		Task firstTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			async cancellationToken =>
			{
				firstStarted.TrySetResult(true);
				await secondQueued.Task.ConfigureAwait(false);

				try
				{
					await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					Interlocked.Increment(ref firstCancellationObserved);
					throw;
				}
			}
		);

		await firstStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task secondTask = scheduler.EnqueueLatestUpdateAsync(TestPaths.Script("test.ext"), _ => Task.CompletedTask);
		secondQueued.TrySetResult(true);

		// The enqueue superseded the running update on the lane; the cancel must still reach it instead of only
		// skipping the newer pending update.
		scheduler.CancelLatestUpdate(TestPaths.Script("test.ext"));

		await Assert
			.ThrowsExactlyAsync<TaskCanceledException>(async () =>
				await firstTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false)
			)
			.ConfigureAwait(false);

		await secondTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(1, firstCancellationObserved);
	}
}
