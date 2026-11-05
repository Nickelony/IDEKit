using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class WorkspaceChangeForwarderTests
{
	[TestMethod]
	public async Task Dispose_AfterDisposal_IgnoresDispatchAndReplay()
	{
		bool ensureStartedCalled = false;
		bool forwardCalled = false;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),

				EnsureConnectionStartedAsync: _ =>
				{
					ensureStartedCalled = true;
					return Task.FromResult(true);
				}
			)
		);

		forwarder.Dispose();

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder
			.DispatchAsync(
				changes,

				(_, _) =>
				{
					forwardCalled = true;
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		await forwarder
			.ReplayBufferedAsync(
				(_, _) =>
				{
					forwardCalled = true;
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsFalse(ensureStartedCalled);
		Assert.IsFalse(forwardCalled);
	}

	[TestMethod]
	public async Task Dispose_WhileReplayIsInFlight_AllowsReplayToFinishAndBlocksNewDispatch()
	{
		bool startResult = false;

		var forwardedBatches = new List<IReadOnlyList<FileChange>>();
		var replayEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowReplayToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(startResult)
			)
		);

		FileChange[] bufferedChanges = [new(TestPaths.Script("buffered.ext"), FileChangeKind.Changed)];
		FileChange[] liveChanges = [new(TestPaths.Script("live.ext"), FileChangeKind.Created)];

		var dispatchRecorder = new CallbackRecorder();

		await forwarder.DispatchAsync(bufferedChanges, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, dispatchRecorder.InvocationCount, "Changes should be buffered while startup is unavailable.");

		startResult = true;

		Task replayTask = forwarder.ReplayBufferedAsync(
			async (changes, _) =>
			{
				forwardedBatches.Add([.. changes]);
				replayEntered.TrySetResult(true);
				await allowReplayToFinish.Task.ConfigureAwait(false);
			},

			CancellationToken.None
		);

		await replayEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);
		forwarder.Dispose();

		await forwarder
			.DispatchAsync(
				liveChanges,

				(items, _) =>
				{
					forwardedBatches.Add([.. items]);
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		allowReplayToFinish.TrySetResult(true);

		await replayTask.ConfigureAwait(false);

		Assert.HasCount(1, forwardedBatches);
		Assert.AreEqual(bufferedChanges[0].FilePath, forwardedBatches[0][0].FilePath);
	}

	[TestMethod]
	public async Task Dispose_WhileDispatchWaitsForGate_DoesNotStartBlockedForwarding()
	{
		bool ensureStartedCalled = false;
		bool forwardCalled = false;

		var firstForwardEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowFirstForwardToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),

				EnsureConnectionStartedAsync: _ =>
				{
					ensureStartedCalled = true;
					return Task.FromResult(true);
				}
			)
		);

		Task firstDispatchTask = forwarder.DispatchAsync(
			[new FileChange(TestPaths.Script("first.ext"), FileChangeKind.Changed)],

			async (_, _) =>
			{
				firstForwardEntered.TrySetResult(true);
				await allowFirstForwardToFinish.Task.ConfigureAwait(false);
			},

			CancellationToken.None
		);

		await firstForwardEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		Task blockedDispatchTask = forwarder.DispatchAsync(
			[new FileChange(TestPaths.Script("blocked.ext"), FileChangeKind.Created)],

			(_, _) =>
			{
				forwardCalled = true;
				return Task.CompletedTask;
			},

			CancellationToken.None
		);

		// The connection start completes synchronously, so the dispatch runs up to the forwarding gate before it returns its task, and it can only
		// be incomplete there: every earlier exit would have returned a completed task.
		Assert.IsFalse(blockedDispatchTask.IsCompleted, "The second dispatch must wait for the forwarding gate that the first holds.");

		forwarder.Dispose();
		allowFirstForwardToFinish.TrySetResult(true);

		await firstDispatchTask.ConfigureAwait(false);
		await blockedDispatchTask.ConfigureAwait(false);

		Assert.IsTrue(ensureStartedCalled);
		Assert.IsFalse(forwardCalled);
	}

	[TestMethod]
	public void Dispose_WhenNoOperationIsInFlight_ReleasesTheForwardingGateNowAndOnlyOnce()
	{
		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true)
			)
		);

		forwarder.Dispose();
		forwarder.Dispose();

		Assert.AreEqual(1, forwarder.ForwardingGateDisposals);
	}

	[TestMethod]
	public async Task Dispose_WhileAnOperationIsInFlight_ReleasesTheForwardingGateOnlyAfterTheLastOperationLeaves()
	{
		var forwardEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowForwardToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true)
			)
		);

		Task dispatch = forwarder.DispatchAsync(
			[new FileChange(TestPaths.Script("first.ext"), FileChangeKind.Changed)],

			async (_, _) =>
			{
				forwardEntered.TrySetResult(true);
				await allowForwardToFinish.Task.ConfigureAwait(false);
			},

			CancellationToken.None
		);

		await forwardEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

		forwarder.Dispose();
		forwarder.Dispose();

		// The disposal returned without waiting, and the operation in flight still owns the gate.
		Assert.AreEqual(0, forwarder.ForwardingGateDisposals);

		allowForwardToFinish.TrySetResult(true);
		await dispatch.WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(() => forwarder.ForwardingGateDisposals == 1, TestPolling.DefaultTimeout).ConfigureAwait(false),
			"The last operation to leave must release the forwarding gate."
		);

		forwarder.Dispose();

		Assert.AreEqual(1, forwarder.ForwardingGateDisposals);
	}

	[TestMethod]
	public async Task Dispose_FromInsideAForwardingCallback_ReturnsAdmitsNothingMoreAndReleasesTheForwardingGateOnceAfterTheOperationLeaves()
	{
		WorkspaceChangeForwarder? forwarder = null;
		Exception? disposeFailure = null;
		int disposalsInsideTheCallback = -1;

		forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true)
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		bool forwarded = await forwarder
			.DispatchAsync(
				changes,

				(_, _) =>
				{
					try
					{
						forwarder.Dispose();
					}
					catch (Exception exception)
					{
						disposeFailure = exception;
					}

					disposalsInsideTheCallback = forwarder.ForwardingGateDisposals;
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		// The disposal does not wait for the operation that requests it, and the operation still owns the forwarding gate.
		Assert.IsTrue(forwarded);
		Assert.IsNull(disposeFailure);
		Assert.AreEqual(0, disposalsInsideTheCallback);

		bool lateForwardCalled = false;

		bool lateForwarded = await forwarder
			.DispatchAsync(
				changes,

				(_, _) =>
				{
					lateForwardCalled = true;
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsFalse(lateForwarded);
		Assert.IsFalse(lateForwardCalled);

		Assert.IsTrue(
			await TestPolling.ForConditionAsync(() => forwarder.ForwardingGateDisposals == 1, TestPolling.DefaultTimeout).ConfigureAwait(false),
			"The operation that requested the disposal must release the forwarding gate when it leaves."
		);

		forwarder.Dispose();

		Assert.AreEqual(1, forwarder.ForwardingGateDisposals);
	}

	[TestMethod]
	public async Task ConcurrentDispatchesAndDisposal_ReleaseTheForwardingGateExactlyOnceWithoutFaultingAnOperation()
	{
		const int rounds = 100;
		const int workers = 8;

		for (int round = 0; round < rounds; round++)
		{
			var forwarder = new WorkspaceChangeForwarder(
				new WorkspaceChangeForwarderContext(
					CanForwardAccessor: () => true,
					Disposal: new ProviderLifetime(),
					EnsureConnectionStartedAsync: _ => Task.FromResult(true)
				)
			);

			var start = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

			Task[] dispatches =
			[
				.. Enumerable
					.Range(0, workers)
					.Select(worker =>
						Task.Run(
							async () =>
							{
								await start.Task.ConfigureAwait(false);

								await forwarder
									.DispatchAsync(
										[new FileChange(TestPaths.Script($"{worker}.ext"), FileChangeKind.Changed)],
										async (_, _) => await Task.Yield(),
										CancellationToken.None
									)
									.ConfigureAwait(false);
							},

							TestContext.CancellationToken
						)
					),
			];

			var disposal = Task.Run(
				async () =>
				{
					await start.Task.ConfigureAwait(false);
					forwarder.Dispose();
				},

				TestContext.CancellationToken
			);

			start.TrySetResult(true);

			// An operation that observed a disposed gate would fault here.
			await Task.WhenAll([.. dispatches, disposal]).WaitAsync(TestPolling.DefaultTimeout, TestContext.CancellationToken).ConfigureAwait(false);

			Assert.IsTrue(
				await TestPolling.ForConditionAsync(() => forwarder.ForwardingGateDisposals == 1, TestPolling.DefaultTimeout).ConfigureAwait(false),
				$"Round {round} did not release the forwarding gate."
			);

			Assert.AreEqual(1, forwarder.ForwardingGateDisposals, $"Round {round} released the forwarding gate more than once.");
		}
	}
}
