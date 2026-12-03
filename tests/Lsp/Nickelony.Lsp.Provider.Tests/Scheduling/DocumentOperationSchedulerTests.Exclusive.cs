using System.Runtime.CompilerServices;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class DocumentOperationSchedulerTests
{
	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_BlocksLaterPerDocumentWorkOnAffectedPath()
	{
		var scheduler = new DocumentOperationScheduler();
		var exclusiveStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowExclusiveToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int laterOperationCallCount = 0;

		Task<bool> exclusiveTask = scheduler.EnqueueExclusivePerDocumentAsync(
			firstFilePath: TestPaths.Script("old.ext"),
			secondFilePath: TestPaths.Script("new.ext"),

			operationAsync: async _ =>
			{
				exclusiveStarted.TrySetResult(true);
				await allowExclusiveToFinish.Task.ConfigureAwait(false);

				return true;
			},

			cancellationToken: CancellationToken.None
		);

		await exclusiveStarted.Task.ConfigureAwait(false);

		Task<bool> laterTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("new.ext"),

			_ =>
			{
				// The exclusive operation still owns an affected path here; checking the release point inside the
				// delegate keeps the blocking assertion free of timing windows.
				Assert.IsTrue(
					allowExclusiveToFinish.Task.IsCompleted,
					"Per-document work on a path affected by an exclusive operation must wait for it to finish."
				);

				Interlocked.Increment(ref laterOperationCallCount);
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		allowExclusiveToFinish.TrySetResult(true);

		Assert.IsTrue(await exclusiveTask.ConfigureAwait(false));
		Assert.IsTrue(await laterTask.ConfigureAwait(false));

		Assert.AreEqual(1, laterOperationCallCount);
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_WhileLatestUpdateIsRunning_CompletesWithoutDeadlock()
	{
		var scheduler = new DocumentOperationScheduler();
		var updateStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowUpdateToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int exclusiveStarted = 0;
		int laterWorkStarted = 0;

		Task updateTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				updateStarted.TrySetResult(true);
				await allowUpdateToFinish.Task.ConfigureAwait(false);
			}
		);

		await updateStarted.Task.ConfigureAwait(false);

		// The exclusive operation arrives while the update is still running and must wait for it, while the work
		// queued afterwards must wait for the exclusive operation. None of the participants may wait for itself.
		Task<bool> exclusiveTask = scheduler.EnqueueExclusivePerDocumentAsync(
			firstFilePath: TestPaths.Script("test.ext"),
			secondFilePath: TestPaths.Script("renamed.ext"),

			operationAsync: _ =>
			{
				Interlocked.Increment(ref exclusiveStarted);
				return Task.FromResult(true);
			},

			cancellationToken: CancellationToken.None
		);

		Task<bool> laterTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			_ =>
			{
				Interlocked.Increment(ref laterWorkStarted);
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		allowUpdateToFinish.TrySetResult(true);

		await Task.WhenAll(updateTask, exclusiveTask, laterTask)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.AreEqual(1, exclusiveStarted);
		Assert.AreEqual(1, laterWorkStarted);
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_WithEquivalentPaths_ClaimsOneLane()
	{
		var scheduler = new DocumentOperationScheduler();
		string canonicalFilePath = Path.Combine(Path.GetTempPath(), "DocumentOperationSchedulerTests", "test.ext");

		string directoryPath =
			Path.GetDirectoryName(canonicalFilePath) ?? throw new InvalidOperationException("The canonical test file path did not have a directory.");

		string aliasedFilePath = Path.Combine(directoryPath, ".", Path.GetFileName(canonicalFilePath));

		var exclusiveStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowExclusiveToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		int laterOperationCallCount = 0;

		Task<bool> exclusiveTask = scheduler.EnqueueExclusivePerDocumentAsync(
			firstFilePath: canonicalFilePath,
			secondFilePath: aliasedFilePath,

			operationAsync: async _ =>
			{
				exclusiveStarted.TrySetResult(true);
				await allowExclusiveToFinish.Task.ConfigureAwait(false);

				return true;
			},

			cancellationToken: CancellationToken.None
		);

		await exclusiveStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task<bool> laterTask = scheduler.EnqueuePerDocumentAsync(
			aliasedFilePath,

			_ =>
			{
				// The aliased spelling belongs to the same single affected path, so work queued for it must wait for the
				// exclusive operation; checking the release point inside the delegate keeps the assertion timing-free.
				Assert.IsTrue(
					allowExclusiveToFinish.Task.IsCompleted,
					"Work on an aliased spelling of an affected path must wait for the exclusive operation."
				);

				Interlocked.Increment(ref laterOperationCallCount);
				return Task.FromResult(true);
			},

			CancellationToken.None
		);

		allowExclusiveToFinish.TrySetResult(true);

		Assert.IsTrue(await exclusiveTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.IsTrue(await laterTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));

		Assert.AreEqual(1, laterOperationCallCount);
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_DoesNotGateUnaffectedPaths()
	{
		var scheduler = new DocumentOperationScheduler();
		var exclusiveStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowExclusiveToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> exclusiveTask = scheduler.EnqueueExclusivePerDocumentAsync(
			firstFilePath: TestPaths.Script("old.ext"),
			secondFilePath: TestPaths.Script("new.ext"),

			operationAsync: async _ =>
			{
				exclusiveStarted.TrySetResult(true);
				await allowExclusiveToFinish.Task.ConfigureAwait(false);

				return true;
			},

			cancellationToken: CancellationToken.None
		);

		await exclusiveStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		// The exclusive operation is still running, so the unaffected path can only complete if exclusive operations
		// gate nothing but their own affected paths.
		bool unaffectedRan = await scheduler
			.EnqueuePerDocumentAsync(TestPaths.Script("unaffected.ext"), _ => Task.FromResult(true), CancellationToken.None)
			.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.IsTrue(unaffectedRan);

		allowExclusiveToFinish.TrySetResult(true);

		Assert.IsTrue(await exclusiveTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_WhileAnotherExclusiveOperationRuns_WaitsEvenOnUnrelatedPaths()
	{
		var scheduler = new DocumentOperationScheduler();
		var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> firstTask = scheduler.EnqueueExclusivePerDocumentAsync(
			firstFilePath: TestPaths.Script("old.ext"),
			secondFilePath: TestPaths.Script("new.ext"),

			operationAsync: async _ =>
			{
				firstStarted.TrySetResult(true);
				await allowFirstToFinish.Task.ConfigureAwait(false);

				return true;
			},

			cancellationToken: CancellationToken.None
		);

		await firstStarted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Task<bool> secondTask = scheduler.EnqueueExclusivePerDocumentAsync(
			firstFilePath: TestPaths.Script("other-old.ext"),
			secondFilePath: TestPaths.Script("other-new.ext"),
			operationAsync: _ => Task.FromResult(true),
			cancellationToken: CancellationToken.None
		);

		// No path overlaps, so only the lane every exclusive operation shares can hold the second operation back. The scheduler raises no
		// signal for a queued operation that keeps waiting, so only the window can show that it did not start.
		Task completedTask = await Task.WhenAny(secondTask, Task.Delay(TestPolling.AbsenceWindow, TestContext.CancellationToken))
			.ConfigureAwait(false);

		Assert.AreNotSame(secondTask, completedTask, "An exclusive operation queued behind a running one must not start while it still runs.");

		allowFirstToFinish.TrySetResult(true);

		Assert.IsTrue(await firstTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
		Assert.IsTrue(await secondTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task EnqueueExclusivePerDocumentAsync_FromInsideAnotherOperation_FailsFast()
	{
		var scheduler = new DocumentOperationScheduler();

		Task<bool> outerTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("first.ext"),

			async _ =>
			{
				await Assert
					.ThrowsExactlyAsync<InvalidOperationException>(() =>
						scheduler.EnqueueExclusivePerDocumentAsync(
							firstFilePath: TestPaths.Script("first.ext"),
							secondFilePath: TestPaths.Script("second.ext"),
							operationAsync: _ => Task.FromResult(true),
							cancellationToken: CancellationToken.None
						)
					)
					.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		Assert.IsTrue(await outerTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}
}
