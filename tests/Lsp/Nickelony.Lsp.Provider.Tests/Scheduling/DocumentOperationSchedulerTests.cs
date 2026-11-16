using System.Runtime.CompilerServices;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed partial class DocumentOperationSchedulerTests
{
	[TestMethod]
	public async Task EnqueuePerDocumentAsync_CanceledWhileWaiting_DoesNotInvokeDelegate()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var cancellationTokenSource = new CancellationTokenSource();

		int canceledOperationCallCount = 0;

		Task<bool> firstTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.ConfigureAwait(false);

		Task<bool> canceledTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				Interlocked.Increment(ref canceledOperationCallCount);
				return Task.FromResult(true);
			},

			cancellationTokenSource.Token
		);

		cancellationTokenSource.Cancel();
		allowFirstToFinish.TrySetResult(true);

		await firstTask.ConfigureAwait(false);
		await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => canceledTask).ConfigureAwait(false);

		Assert.AreEqual(0, canceledOperationCallCount);
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_LaterWorkStillRunsAfterCanceledOperation()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		using var cancellationTokenSource = new CancellationTokenSource();

		int canceledOperationCallCount = 0;
		int laterOperationCallCount = 0;

		Task<bool> firstTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.ConfigureAwait(false);

		Task<bool> canceledTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				Interlocked.Increment(ref canceledOperationCallCount);
				return Task.FromResult(true);
			},

			cancellationTokenSource.Token
		);

		Task<bool> laterTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				Interlocked.Increment(ref laterOperationCallCount);
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		cancellationTokenSource.Cancel();
		allowFirstToFinish.TrySetResult(true);

		await firstTask.ConfigureAwait(false);

		await Assert.ThrowsExactlyAsync<TaskCanceledException>(() => canceledTask).ConfigureAwait(false);
		Assert.IsTrue(await laterTask.ConfigureAwait(false));

		Assert.AreEqual(0, canceledOperationCallCount);
		Assert.AreEqual(1, laterOperationCallCount);
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_NormalizesEquivalentPathsIntoSameQueue()
	{
		var scheduler = new DocumentOperationScheduler();
		string canonicalFilePath = Path.Combine(Path.GetTempPath(), "DocumentOperationSchedulerTests", "test.ext");

		string directoryPath =
			Path.GetDirectoryName(canonicalFilePath) ?? throw new InvalidOperationException("The canonical test file path did not have a directory.");

		string aliasedFilePath = Path.Combine(directoryPath, ".", Path.GetFileName(canonicalFilePath));

		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int secondOperationCallCount = 0;

		Task<bool> firstTask = scheduler.EnqueuePerDocumentAsync(
			canonicalFilePath,

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.ConfigureAwait(false);

		Task<bool> secondTask = scheduler.EnqueuePerDocumentAsync(
			aliasedFilePath,

			_ =>
			{
				// Equivalent paths share one queue, so the second operation cannot start before the first finished;
				// checking the release point inside the delegate keeps the ordering assertion free of timing windows.
				Assert.IsTrue(
					allowFirstToFinish.Task.IsCompleted,
					"An aliased path must serialize behind the already-running operation for the canonical path."
				);

				Interlocked.Increment(ref secondOperationCallCount);
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		allowFirstToFinish.TrySetResult(true);

		Assert.IsTrue(await firstTask.ConfigureAwait(false));
		Assert.IsTrue(await secondTask.ConfigureAwait(false));
		Assert.AreEqual(1, secondOperationCallCount);
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_UnderACaseInsensitiveComparison_QueuesACaseVariantBehindTheRunningOperation()
	{
		var scheduler = new DocumentOperationScheduler(TestOptions.CaseInsensitive);
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int secondOperationCallCount = 0;

		Task<bool> firstTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("Case.lua"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task<bool> secondTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("CASE.lua"),

			_ =>
			{
				Interlocked.Increment(ref secondOperationCallCount);
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		// The first operation is still running, so the case variant can only start if the scheduler treats it as another document. The
		// scheduler raises no signal for a queued operation that keeps waiting, so only the window can show that it did not start.
		await Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.AreEqual(0, Volatile.Read(ref secondOperationCallCount));

		allowFirstToFinish.TrySetResult(true);

		Assert.IsTrue(await firstTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.IsTrue(await secondTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.AreEqual(1, secondOperationCallCount);
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_UnderACaseSensitiveComparison_RunsACaseVariantWhileTheOtherOperationRuns()
	{
		var scheduler = new DocumentOperationScheduler(TestOptions.CaseSensitive);
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> firstTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("Case.lua"),

			async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		await firstStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The first operation is still running, so the case variant can only complete if the scheduler keeps it apart.
		bool variantRan = await scheduler
			.EnqueuePerDocumentAsync(TestPaths.Script("CASE.lua"), _ => Task.FromResult(true), CancellationToken.None)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(variantRan);

		allowFirstToFinish.TrySetResult(true);

		Assert.IsTrue(await firstTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	private static void StartDetachedEnqueue(DocumentOperationScheduler scheduler, TaskCompletionSource<bool> completed)
	{
		_ = Task.Run(async () =>
		{
			try
			{
				bool ran = await scheduler
					.EnqueuePerDocumentAsync(TestPaths.Script("second.ext"), _ => Task.FromResult(true), CancellationToken.None)
					.ConfigureAwait(false);

				completed.TrySetResult(ran);
			}
			catch (Exception exception)
			{
				completed.TrySetException(exception);
			}
		});
	}

	[MethodImpl(MethodImplOptions.NoInlining)]
	private static (Task Update, WeakReference Path) EnqueueUpdateForAFreshPath(DocumentOperationScheduler scheduler)
	{
		string path = TestPaths.Script("fresh-" + Guid.NewGuid().ToString("N") + ".ext");
		return (scheduler.EnqueueLatestUpdateAsync(path, _ => Task.CompletedTask), new WeakReference(path));
	}

	public required TestContext TestContext { get; set; }
}
