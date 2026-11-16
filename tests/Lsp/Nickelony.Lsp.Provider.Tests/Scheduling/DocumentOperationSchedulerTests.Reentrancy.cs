using System.Runtime.CompilerServices;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class DocumentOperationSchedulerTests
{
	[TestMethod]
	public async Task EnqueuePerDocumentAsync_FromInsideAnOperationForTheSamePath_FailsFast()
	{
		var scheduler = new DocumentOperationScheduler();

		Task<bool> outerTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				await Assert
					.ThrowsExactlyAsync<InvalidOperationException>(() =>
						scheduler.EnqueuePerDocumentAsync(TestPaths.Script("test.ext"), _ => Task.FromResult(true), CancellationToken.None)
					)
					.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		Assert.IsTrue(await outerTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task EnqueueLatestUpdateAsync_FromInsideAnUpdateForTheSamePath_FailsFast()
	{
		var scheduler = new DocumentOperationScheduler();

		Task updateTask = scheduler.EnqueueLatestUpdateAsync(
			TestPaths.Script("test.ext"),

			async _ =>
			{
				await Assert
					.ThrowsExactlyAsync<InvalidOperationException>(() =>
						scheduler.EnqueueLatestUpdateAsync(TestPaths.Script("test.ext"), _ => Task.CompletedTask)
					)
					.ConfigureAwait(false);
			}
		);

		await updateTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);
	}

	[TestMethod]
	public async Task EnqueuePerDocumentAsync_FromInsideAnOperationForAnotherPath_FailsFast()
	{
		var scheduler = new DocumentOperationScheduler();

		Task<bool> outerTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("first.ext"),

			async _ =>
			{
				await Assert
					.ThrowsExactlyAsync<InvalidOperationException>(() =>
						scheduler.EnqueuePerDocumentAsync(TestPaths.Script("second.ext"), _ => Task.FromResult(true), CancellationToken.None)
					)
					.ConfigureAwait(false);

				return true;
			},

			CancellationToken.None
		);

		Assert.IsTrue(await outerTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task RunDetachedFromActiveContext_WorkStartedInsideAnOperation_DoesNotInheritTheReentrancyScope()
	{
		var scheduler = new DocumentOperationScheduler();
		var detachedEnqueueCompleted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> outerTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("first.ext"),

			async _ =>
			{
				// Start detached work through the helper; it enqueues while this operation is still running. Without the
				// detach, the enqueue would inherit this operation's re-entrancy scope and throw instead of completing.
				scheduler.RunDetachedFromActiveContext(() => StartDetachedEnqueue(scheduler, detachedEnqueueCompleted));

				Assert.IsTrue(
					await detachedEnqueueCompleted.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false)
				);

				return true;
			},

			CancellationToken.None
		);

		Assert.IsTrue(await outerTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}

	[TestMethod]
	public async Task ReentrancyGuard_WorkStartedFromInsideAnOperationWithoutDetaching_FailsFast()
	{
		var scheduler = new DocumentOperationScheduler();
		var detachedEnqueueOutcome = new TaskCompletionSource<Exception?>(TaskCreationOptions.RunContinuationsAsynchronously);

		Task<bool> outerTask = scheduler.EnqueuePerDocumentAsync(
			TestPaths.Script("first.ext"),

			async operationToken =>
			{
				// A queued task captures this operation's flow, so its enqueue must be rejected while the operation runs;
				// the operation stays alive until the detached task reports, so the rejection is deterministic.
				_ = Task.Run(
					async () =>
					{
						try
						{
							await scheduler
								.EnqueuePerDocumentAsync(TestPaths.Script("second.ext"), _ => Task.FromResult(true), CancellationToken.None)
								.ConfigureAwait(false);

							detachedEnqueueOutcome.TrySetResult(null);
						}
						catch (Exception exception)
						{
							detachedEnqueueOutcome.TrySetResult(exception);
						}
					},

					TestContext.CancellationToken
				);

				Exception? failure = await detachedEnqueueOutcome
					.Task.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken)
					.ConfigureAwait(false);

				Assert.IsInstanceOfType<InvalidOperationException>(failure);

				return true;
			},

			CancellationToken.None
		);

		Assert.IsTrue(await outerTask.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false));
	}
}
