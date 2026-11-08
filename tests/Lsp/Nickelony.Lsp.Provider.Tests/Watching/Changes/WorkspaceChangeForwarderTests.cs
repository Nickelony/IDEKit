using System.Diagnostics.CodeAnalysis;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider.Tests;

[TestClass]
public sealed partial class WorkspaceChangeForwarderTests
{
	private static ProviderLifetime CreateDisposedDisposal()
	{
		var disposal = new ProviderLifetime();
		disposal.Signal();

		return disposal;
	}

	[TestMethod]
	public async Task DispatchAsync_Success_ForwardsImmediatelyWithoutBuffering()
	{
		bool ensureStartedCalled = false;
		IReadOnlyList<FileChange>? forwardedChanges = null;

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

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder
			.DispatchAsync(
				changes,

				(items, _) =>
				{
					forwardedChanges = [.. items];
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		var replayRecorder = new CallbackRecorder();

		await forwarder.ReplayBufferedAsync(replayRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, replayRecorder.InvocationCount, "No buffered changes should remain.");
		Assert.IsTrue(ensureStartedCalled);
		Assert.IsNotNull(forwardedChanges);
		Assert.HasCount(1, forwardedChanges);
	}

	[TestMethod]
	public async Task DispatchAsync_WhenForwardingNotCurrentlyAllowed_DropsChanges()
	{
		bool ensureStartedCalled = false;
		bool forwardCalled = false;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => false,
				Disposal: new ProviderLifetime(),

				EnsureConnectionStartedAsync: _ =>
				{
					ensureStartedCalled = true;
					return Task.FromResult(true);
				}
			)
		);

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

		var replayRecorder = new CallbackRecorder();

		await forwarder.ReplayBufferedAsync(replayRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, replayRecorder.InvocationCount, "Ignored changes should not be retained for replay.");
		Assert.IsFalse(ensureStartedCalled);
		Assert.IsFalse(forwardCalled);
	}

	[TestMethod]
	public async Task DispatchAsync_WhenStartupFails_BuffersAndReplayDispatchesChanges()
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

		var dispatchRecorder = new CallbackRecorder();

		await forwarder.DispatchAsync(changes, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, dispatchRecorder.InvocationCount, "Dispatch should be buffered while startup fails.");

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
		Assert.HasCount(1, replayedChanges);
		Assert.AreEqual(changes[0].FilePath, replayedChanges[0].FilePath);
		Assert.AreEqual(changes[0].Kind, replayedChanges[0].Kind);
	}

	[TestMethod]
	public async Task DispatchAsync_DuringAProlongedOutage_KeepsTheBufferWithinItsLimitAndHandsTheRestToTheOverflowHook()
	{
		const int limit = 10;

		bool startResult = false;

		var collapsed = new List<FileChange>();
		var forwarded = new List<FileChange>();

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(startResult),
				ReportOverflow: collapsed.AddRange,
				MaxBufferedPaths: limit
			)
		);

		var dispatchRecorder = new CallbackRecorder();

		for (int i = 0; i < 25; i++)
		{
			FileChange[] change = [new(TestPaths.Script($"file{i}.ext"), FileChangeKind.Changed)];
			await forwarder.DispatchAsync(change, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);
		}

		startResult = true;

		IReadOnlyList<FileChange> replayed = await forwarder
			.ReplayBufferedAsync(
				(items, _) =>
				{
					forwarded.AddRange(items);
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.ConfigureAwait(false);

		Assert.AreEqual(0, dispatchRecorder.InvocationCount, "Nothing reaches the server during the outage.");
		Assert.IsLessThanOrEqualTo(limit, replayed.Count);
		Assert.HasCount(22, collapsed, "The buffer collapses each time it holds eleven paths, so twice.");

		Assert.AreSequenceEqual(
			expected: [.. Enumerable.Range(0, 25).Select(i => TestPaths.Script($"file{i}.ext"))],
			actual: [.. collapsed.Concat(forwarded).Select(change => change.FilePath)],
			order: SequenceOrder.InAnyOrder,
			message: "Every changed path reaches either the overflow hook or the replay."
		);
	}

	[TestMethod]
	public async Task DispatchAsync_WithoutAnOverflowHook_BuffersPastTheLimit()
	{
		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(false),
				MaxBufferedPaths: 2
			)
		);

		var dispatchRecorder = new CallbackRecorder();

		for (int i = 0; i < 5; i++)
		{
			FileChange[] change = [new(TestPaths.Script($"file{i}.ext"), FileChangeKind.Changed)];
			await forwarder.DispatchAsync(change, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);
		}

		IReadOnlyList<FileChange> replayed = await forwarder
			.ReplayBufferedAsync((_, _) => Task.CompletedTask, CancellationToken.None)
			.ConfigureAwait(false);

		Assert.HasCount(5, replayed);
	}

	[TestMethod]
	public async Task DispatchAsync_WhenEnsureStartedThrows_BuffersChangesAndDoesNotPropagate()
	{
		IReadOnlyList<FileChange>? replayedChanges = null;
		WorkspaceChangeForwardingFailure? reportedFailure = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => throw new InvalidOperationException("The connection could not be started."),
				LogForwardingFailure: failure => reportedFailure = failure
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];
		var dispatchRecorder = new CallbackRecorder();

		// A throwing ensure-start must not escape into the watcher that dispatched the batch, and the batch must be
		// buffered for a later replay instead of being dropped.
		bool forwarded = await forwarder.DispatchAsync(changes, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.IsFalse(forwarded);
		Assert.AreEqual(0, dispatchRecorder.InvocationCount);
		Assert.IsNotNull(reportedFailure);
		Assert.AreEqual(WorkspaceChangeForwardingFailureCodes.EnsureStartFailed, reportedFailure.Value.Code);
		Assert.IsFalse(reportedFailure.Value.WasDropped);
		Assert.AreEqual(changes[0].FilePath, reportedFailure.Value.FirstPath);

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
	}

	[TestMethod]
	public async Task DispatchAsync_WhenEnsureStartedThrowsObjectDisposed_BuffersChangesWithoutReportingFailure()
	{
		IReadOnlyList<FileChange>? replayedChanges = null;
		int logForwardingFailureCallCount = 0;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => throw new ObjectDisposedException("connection"),
				LogForwardingFailure: _ => logForwardingFailureCallCount++
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];
		var dispatchRecorder = new CallbackRecorder();

		// A connection that is already disposed cannot start; the batch is buffered for a later replay, and the
		// disposed-connection case is expected rather than a forwarding failure, so nothing is reported.
		bool forwarded = await forwarder.DispatchAsync(changes, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.IsFalse(forwarded);
		Assert.AreEqual(0, dispatchRecorder.InvocationCount);
		Assert.AreEqual(0, logForwardingFailureCallCount, "A disposed connection is not reported as a forwarding failure.");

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
	}

	[TestMethod]
	public async Task DispatchAsync_WhenEnsureStartedThrowsObjectDisposedWhileOwnerAlreadyDisposed_DoesNotBuffer()
	{
		int logForwardingFailureCallCount = 0;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: CreateDisposedDisposal(),
				EnsureConnectionStartedAsync: _ => throw new ObjectDisposedException("connection"),
				LogForwardingFailure: _ => logForwardingFailureCallCount++
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];
		var dispatchRecorder = new CallbackRecorder();

		bool forwarded = await forwarder.DispatchAsync(changes, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		var replayRecorder = new CallbackRecorder();

		await forwarder.ReplayBufferedAsync(replayRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.IsFalse(forwarded);
		Assert.AreEqual(0, dispatchRecorder.InvocationCount);
		Assert.AreEqual(0, logForwardingFailureCallCount);
		Assert.AreEqual(0, replayRecorder.InvocationCount, "A disposed owner does not retain buffered changes.");
	}

	[TestMethod]
	public async Task DispatchAsync_WhenIOExceptionDuringForwarding_BuffersChangesAndLogsTheFailure()
	{
		int logForwardingFailureCallCount = 0;

		WorkspaceChangeForwardingFailure? loggedFailure = null;
		IReadOnlyList<FileChange>? replayedChanges = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true),

				LogForwardingFailure: failure =>
				{
					logForwardingFailureCallCount++;
					loggedFailure = failure;
				}
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder
			.DispatchAsync(changes, (_, _) => throw new IOException("Simulated forwarding failure."), CancellationToken.None)
			.ConfigureAwait(false);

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

		Assert.AreEqual(1, logForwardingFailureCallCount);
		Assert.IsNotNull(loggedFailure);
		Assert.IsInstanceOfType<IOException>(loggedFailure.Value.Exception);
		Assert.AreEqual(1, loggedFailure.Value.BatchCount);
		Assert.AreEqual(changes[0].FilePath, loggedFailure.Value.FirstPath);
		Assert.AreEqual(WorkspaceChangeForwardingFailureCodes.ConnectionFailed, loggedFailure.Value.Code);
		Assert.IsFalse(loggedFailure.Value.WasDropped);
		Assert.IsNotNull(replayedChanges);
		Assert.HasCount(1, replayedChanges);
	}

	[TestMethod]
	public async Task DispatchAsync_WhenEnsureStartedReplaysBufferedChanges_CompletesCurrentDispatchWithoutDeadlock()
	{
		bool startupSucceeds = false;
		var forwardedBatches = new List<IReadOnlyList<FileChange>>();
		WorkspaceChangeForwarder? forwarder = null;

		forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),

				EnsureConnectionStartedAsync: async cancellationToken =>
				{
					if (!startupSucceeds)
						return false;

					WorkspaceChangeForwarder currentForwarder =
						forwarder ?? throw new InvalidOperationException("The forwarder was not initialized before startup.");

					await currentForwarder
						.ReplayBufferedAsync(
							(items, _) =>
							{
								forwardedBatches.Add([.. items]);
								return Task.CompletedTask;
							},

							cancellationToken
						)
						.ConfigureAwait(false);

					return true;
				}
			)
		);

		FileChange[] bufferedChanges = [new(TestPaths.Script("buffered.ext"), FileChangeKind.Changed)];
		FileChange[] currentChanges = [new(TestPaths.Script("current.ext"), FileChangeKind.Changed)];

		var dispatchRecorder = new CallbackRecorder();

		await forwarder.DispatchAsync(bufferedChanges, dispatchRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, dispatchRecorder.InvocationCount, "Changes should be buffered while startup fails.");

		startupSucceeds = true;

		await forwarder
			.DispatchAsync(
				currentChanges,

				(items, _) =>
				{
					forwardedBatches.Add([.. items]);
					return Task.CompletedTask;
				},

				CancellationToken.None
			)
			.WaitAsync(TimeSpan.FromSeconds(2), TestContext.CancellationToken)
			.ConfigureAwait(false);

		Assert.HasCount(2, forwardedBatches);
		Assert.AreEqual(bufferedChanges[0].FilePath, forwardedBatches[0][0].FilePath);
		Assert.AreEqual(bufferedChanges[0].Kind, forwardedBatches[0][0].Kind);
		Assert.AreEqual(currentChanges[0].FilePath, forwardedBatches[1][0].FilePath);
		Assert.AreEqual(currentChanges[0].Kind, forwardedBatches[1][0].Kind);
	}

	[TestMethod]
	public async Task DispatchAsync_WhenConnectionClosesWhileOwnerIsAlive_BuffersChanges()
	{
		IReadOnlyList<FileChange>? replayedChanges = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true)
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder
			.DispatchAsync(changes, (_, _) => throw new ObjectDisposedException("connection"), CancellationToken.None)
			.ConfigureAwait(false);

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
	public async Task DispatchAsync_WhenForwardingThrowsUnexpectedException_LogsAndDropsChangesWithoutReplay()
	{
		int logForwardingFailureCallCount = 0;

		WorkspaceChangeForwardingFailure? loggedFailure = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true),

				LogForwardingFailure: failure =>
				{
					logForwardingFailureCallCount++;
					loggedFailure = failure;
				}
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder
			.DispatchAsync(changes, (_, _) => throw new InvalidOperationException("Simulated unexpected forwarding failure."), CancellationToken.None)
			.ConfigureAwait(false);

		var replayRecorder = new CallbackRecorder();

		await forwarder.ReplayBufferedAsync(replayRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, replayRecorder.InvocationCount, "Unexpected forwarding failures should not be replayed.");
		Assert.AreEqual(1, logForwardingFailureCallCount);
		Assert.IsNotNull(loggedFailure);
		Assert.IsInstanceOfType<InvalidOperationException>(loggedFailure.Value.Exception);
		Assert.AreEqual(1, loggedFailure.Value.BatchCount);
		Assert.AreEqual(changes[0].FilePath, loggedFailure.Value.FirstPath);
		Assert.AreEqual(WorkspaceChangeForwardingFailureCodes.Unexpected, loggedFailure.Value.Code);
		Assert.IsTrue(loggedFailure.Value.WasDropped);
	}

	[TestMethod]
	public async Task DispatchAsync_WhenOwnerAlreadyDisposed_DoesNotBufferObjectDisposedFailure()
	{
		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: CreateDisposedDisposal(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true)
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await forwarder
			.DispatchAsync(changes, (_, _) => throw new ObjectDisposedException("connection"), CancellationToken.None)
			.ConfigureAwait(false);

		var replayRecorder = new CallbackRecorder();

		await forwarder.ReplayBufferedAsync(replayRecorder.Invoke, CancellationToken.None).ConfigureAwait(false);

		Assert.AreEqual(0, replayRecorder.InvocationCount, "Disposed owners should not retain buffered changes.");
	}

	[TestMethod]
	public async Task DispatchAsync_WhenTheCallerCancelsDuringTheConnectionStart_BuffersTheBatchAndRethrows()
	{
		using var callerSource = new CancellationTokenSource();

		WorkspaceChangeForwardingFailure? reportedFailure = null;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),

				EnsureConnectionStartedAsync: token =>
				{
					callerSource.Cancel();
					token.ThrowIfCancellationRequested();

					return Task.FromResult(true);
				},

				LogForwardingFailure: failure => reportedFailure = failure
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];
		var dispatchRecorder = new CallbackRecorder();

		await Assert
			.ThrowsAsync<OperationCanceledException>(() => forwarder.DispatchAsync(changes, dispatchRecorder.Invoke, callerSource.Token))
			.ConfigureAwait(false);

		Assert.AreEqual(0, dispatchRecorder.InvocationCount);
		Assert.IsNull(reportedFailure, "A cancellation by the caller is no failure to start the connection.");

		IReadOnlyList<FileChange> replayedChanges = await forwarder
			.ReplayBufferedAsync((_, _) => Task.CompletedTask, CancellationToken.None)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual([changes[0].FilePath], replayedChanges.Select(static change => change.FilePath));
	}

	[TestMethod]
	public async Task DispatchAsync_WhenTheCallerCancelsWhileWaitingForTheForwardingGate_BuffersTheBatchAndRethrows()
	{
		bool connectionStarted = false;

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(connectionStarted)
			)
		);

		// A change buffered while the connection is down lets a replay hold the forwarding gate.
		await forwarder
			.DispatchAsync(
				[new FileChange(TestPaths.Script("old.ext"), FileChangeKind.Created)],
				(_, _) => Task.CompletedTask,
				CancellationToken.None
			)
			.ConfigureAwait(false);

		connectionStarted = true;

		var replayEntered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
		var replayGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

		Task replay = forwarder.ReplayBufferedAsync(
			async (_, _) =>
			{
				replayEntered.TrySetResult();
				await replayGate.Task.ConfigureAwait(false);
			},

			CancellationToken.None
		);

		try
		{
			await replayEntered.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.CancellationToken).ConfigureAwait(false);

			using var callerSource = new CancellationTokenSource();

			FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];
			var dispatchRecorder = new CallbackRecorder();

			// The dispatch queues on the forwarding gate that the replay holds.
			Task<bool> dispatch = forwarder.DispatchAsync(changes, dispatchRecorder.Invoke, callerSource.Token);

			callerSource.Cancel();

			await Assert.ThrowsAsync<OperationCanceledException>(() => dispatch).ConfigureAwait(false);

			Assert.AreEqual(0, dispatchRecorder.InvocationCount);

			replayGate.SetResult();

			await replay.ConfigureAwait(false);

			IReadOnlyList<FileChange> replayedChanges = await forwarder
				.ReplayBufferedAsync((_, _) => Task.CompletedTask, CancellationToken.None)
				.ConfigureAwait(false);

			Assert.AreSequenceEqual([changes[0].FilePath], replayedChanges.Select(static change => change.FilePath));
		}
		finally
		{
			replayGate.TrySetResult();
		}
	}

	[TestMethod]
	public async Task DispatchAsync_WhenTheCallerCancelsWhileForwarding_BuffersTheBatchAndRethrows()
	{
		using var callerSource = new CancellationTokenSource();

		var forwarder = new WorkspaceChangeForwarder(
			new WorkspaceChangeForwarderContext(
				CanForwardAccessor: () => true,
				Disposal: new ProviderLifetime(),
				EnsureConnectionStartedAsync: _ => Task.FromResult(true)
			)
		);

		FileChange[] changes = [new(TestPaths.Script("test.ext"), FileChangeKind.Changed)];

		await Assert
			.ThrowsAsync<OperationCanceledException>(() =>
				forwarder.DispatchAsync(
					changes,

					(_, token) =>
					{
						callerSource.Cancel();
						token.ThrowIfCancellationRequested();

						return Task.CompletedTask;
					},

					callerSource.Token
				)
			)
			.ConfigureAwait(false);

		IReadOnlyList<FileChange> replayedChanges = await forwarder
			.ReplayBufferedAsync((_, _) => Task.CompletedTask, CancellationToken.None)
			.ConfigureAwait(false);

		Assert.AreSequenceEqual([changes[0].FilePath], replayedChanges.Select(static change => change.FilePath));
	}

	private sealed class CallbackRecorder
	{
		private int _invocationCount;

		public int InvocationCount => Volatile.Read(ref _invocationCount);

		[SuppressMessage(
			"Style",
			"IDE0060:Remove unused parameter",
			Justification = "The method binds to the forwarder callback delegate, so the signature must stay."
		)]
		public Task Invoke(IReadOnlyList<FileChange> changes, CancellationToken cancellationToken)
		{
			Interlocked.Increment(ref _invocationCount);
			return Task.CompletedTask;
		}
	}

	public required TestContext TestContext { get; set; }
}
