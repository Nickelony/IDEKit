using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

public sealed partial class WorkspaceChangeForwarderTests
{
	[TestMethod]
	public async Task ReplayBufferedAsync_WhenCallerCancels_RetainsBufferedChangesForLaterReplay()
	{
		bool startResult = false;
		IReadOnlyList<FileChange>? replayedChanges = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(startResult)
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder.DispatchAsync(changes, (_, _) => Task.CompletedTask, CancellationToken.None).ConfigureAwait(false);

		startResult = true;

		using (var cancellationTokenSource = new CancellationTokenSource())
		{
			cancellationTokenSource.Cancel();
			await forwarder.ReplayBufferedAsync((_, token) => Task.FromCanceled(token), cancellationTokenSource.Token).ConfigureAwait(false);
		}

		await forwarder
			.ReplayBufferedAsync(
				(items, _) =>
				{
					replayedChanges = [.. items];
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(replayedChanges);
		Assert.HasCount(1, replayedChanges);
	}

	[TestMethod]
	public async Task ReplayBufferedAsync_WhenForwardingNotCurrentlyAllowed_RetainsBufferedChangesForLaterReplay()
	{
		bool canForward = true;
		bool startResult = false;

		IReadOnlyList<FileChange>? replayedChanges = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => canForward,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(startResult)
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder.DispatchAsync(changes, (_, _) => Task.CompletedTask, CancellationToken.None).ConfigureAwait(false);

		canForward = false;
		startResult = true;

		var replayRecorder = new CallbackRecorder();

		await forwarder.ReplayBufferedAsync(replayRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, replayRecorder.InvocationCount, "Changes should remain buffered while forwarding is not allowed.");

		canForward = true;

		await forwarder
			.ReplayBufferedAsync(
				(items, _) =>
				{
					replayedChanges = [.. items];
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(replayedChanges);
		Assert.HasCount(1, replayedChanges);
		Assert.AreEqual(changes[0].FilePath, replayedChanges[0].FilePath);
		Assert.AreEqual(changes[0].Kind, replayedChanges[0].Kind);
	}

	[TestMethod]
	public async Task ReplayBufferedAsync_WhenReplayIsInFlight_WaitsBeforeForwardingNewDispatch()
	{
		bool startResult = false;

		var forwardedBatches = new List<IReadOnlyList<FileChange>>();
		var replayEntered = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var allowReplayToFinish = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
		var dispatchObserved = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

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

		Task dispatchTask = forwarder.DispatchAsync(
			liveChanges,

			(items, _) =>
			{
				forwardedBatches.Add([.. items]);
				dispatchObserved.TrySetResult(true);

				return Task.CompletedTask;
			},

			CancellationToken.None
		);

		// The connection start completes synchronously, so the dispatch runs up to the forwarding gate before it returns its task. A dispatch that
		// had overtaken the replay would have forwarded by then, and one that waits at the gate is the only one still incomplete.
		Assert.IsFalse(
			dispatchObserved.Task.IsCompleted,
			"A live dispatch should not overtake an older buffered replay while the replay is still in flight."
		);

		Assert.IsFalse(dispatchTask.IsCompleted, "The live dispatch should wait for the forwarding gate that the replay holds.");

		allowReplayToFinish.TrySetResult(true);

		await replayTask.ConfigureAwait(false);
		await dispatchTask.ConfigureAwait(false);

		Assert.HasCount(2, forwardedBatches);
		Assert.AreEqual(bufferedChanges[0].FilePath, forwardedBatches[0][0].FilePath);
		Assert.AreEqual(liveChanges[0].FilePath, forwardedBatches[1][0].FilePath);
	}

	[TestMethod]
	public async Task ReplayBufferedAsync_ReplaysBufferedPathsInFirstPendingOccurrenceOrder()
	{
		bool startResult = false;
		IReadOnlyList<FileChange>? replayedChanges = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(startResult)
			)
		);

		var dispatchRecorder = new CallbackRecorder();

		await forwarder
			.DispatchAsync(
				[
					new FileChange(TestPaths.Script("first.ext"), FileChangeKind.Created),
					new FileChange(TestPaths.Script("second.ext"), FileChangeKind.Changed),
				],

				dispatchRecorder.Invoke,
				CancellationToken.None
			)
			.ConfigureAwait(false);

		await forwarder
			.DispatchAsync([new FileChange(TestPaths.Script("first.ext"), FileChangeKind.Changed)], dispatchRecorder.Invoke, CancellationToken.None)
			.ConfigureAwait(false);

		Assert.AreEqual(0, dispatchRecorder.InvocationCount, "Changes should be buffered while startup is unavailable.");

		startResult = true;

		await forwarder
			.ReplayBufferedAsync(
				(items, _) =>
				{
					replayedChanges = [.. items];
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.IsNotNull(replayedChanges);

		Assert.AreSequenceEqual(
			[TestPaths.Script("first.ext"), TestPaths.Script("second.ext")],
			[.. replayedChanges.Select(change => change.FilePath)]
		);

		Assert.AreSequenceEqual([FileChangeKind.Created, FileChangeKind.Changed], [.. replayedChanges.Select(change => change.Kind)]);
	}

	[TestMethod]
	public async Task ReplayBufferedAsync_WhenTheRetriedBatchFails_PreservesDeleteCreateOrderAcrossBothBuffers()
	{
		string path = TestPaths.Script("test.ext");
		bool startResult = true;

		var forwardedBatches = new List<IReadOnlyList<FileChange>>();

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(startResult)
			)
		);

		// Buffer a delete through a failed dispatch; it lands in the failed-replay buffer.
		await forwarder
			.DispatchAsync(
				[new(path, FileChangeKind.Deleted)],
				(_, _) => throw new IOException("Simulated first dispatch failure."),
				CancellationToken.None
			)
			.ConfigureAwait(false);

		// The replay fails after a concurrent dispatch buffered a newer create for the same path: the delete must
		// stay ahead of the create instead of canceling against it.
		await forwarder
			.ReplayBufferedAsync(
				async (_, _) =>
				{
					startResult = false;

					await forwarder
						.DispatchAsync([new(path, FileChangeKind.Created)], (_, _) => Task.CompletedTask, CancellationToken.None)
						.ConfigureAwait(false);

					startResult = true;
					throw new IOException("Simulated replay failure.");
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		await forwarder
			.ReplayBufferedAsync(
				(items, _) =>
				{
					forwardedBatches.Add([.. items]);
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.HasCount(1, forwardedBatches);
		Assert.HasCount(2, forwardedBatches[0]);
		Assert.AreEqual(FileChangeKind.Deleted, forwardedBatches[0][0].Kind);
		Assert.AreEqual(FileChangeKind.Created, forwardedBatches[0][1].Kind);
	}
}
