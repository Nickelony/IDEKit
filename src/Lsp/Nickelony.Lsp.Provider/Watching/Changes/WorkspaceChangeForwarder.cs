namespace Nickelony.Lsp.Provider;

/// <summary>
/// Forwards workspace changes when the owner allows it, buffers recoverable delivery failures for replay,
/// and reports dropped batches.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// This is an internal helper of the provider composition: the workspace change dispatcher builds its forwarding on it.
/// </description>
/// </item>
/// <item>
/// <description>
/// Buffered changes are replayed only when the caller invokes <see cref="ReplayBufferedAsync"/>;
/// <see cref="DispatchAsync"/> never drains the buffered set, so a caller that wants guaranteed ordering must replay
/// the buffered changes before forwarding new ones. A batch that fails a dispatch attempt stays ahead of changes
/// that were buffered while the attempt was in flight, so a re-buffered delete cannot cancel against a newer create
/// for the same path.
/// </description>
/// </item>
/// <item>
/// <description>
/// Disposal drops undelivered state: an incoming change set is discarded instead of being buffered or forwarded,
/// and buffered changes are not replayed. It stops admitting operations first, and releases the forwarding
/// gate only after the last operation in flight has left, so a late operation never observes a disposed gate.
/// It does not wait for those operations, so a callback that an operation invokes may dispose the forwarder:
/// the release then follows the exit of that operation.
/// </description>
/// </item>
/// <item>
/// <description>
/// With an overflow hook, the buffer holds at most <see cref="DefaultMaxBufferedPaths"/> distinct paths. Past the limit
/// it hands every buffered change to the hook and empties, so a prolonged outage costs one rescan of the roots
/// that own the paths instead of a buffer that grows with every changed path.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class WorkspaceChangeForwarder : IDisposable
{
	/// <summary>The number of distinct buffered paths past which the buffer collapses into the overflow hook.</summary>
	internal const int DefaultMaxBufferedPaths = 10_000;

	// Forwarding prerequisites.
	private readonly Func<bool> _canForwardAccessor;
	private readonly ProviderLifetime _disposal;

	private readonly Func<CancellationToken, Task<bool>> _ensureConnectionStartedAsync;
	private readonly Action<WorkspaceChangeForwardingFailure>? _logForwardingFailure;
	private readonly Action<IReadOnlyList<FileChange>>? _reportOverflow;
	private readonly int _maxBufferedPaths;

	// Buffered changes use the shared two-coalescer component: the replay buffer holds batches that failed a dispatch
	// attempt (they keep their original order and stay ahead of changes that arrived while the attempt was in flight), and
	// the pending buffer holds changes buffered while forwarding was not allowed.

	// Keeping them apart prevents a re-buffered delete from canceling against a newer create for the same path.
	private readonly FileChangeBuffer _bufferedChanges;
	private readonly SemaphoreSlim _forwardingGate = new(1, 1);

	// Forwarding operations are admitted until disposal begins, and the lock orders the flag with the count of the operations in flight. The
	// disposal does not wait for them, so a callback inside one may request it: whichever of the disposal and the last operation to leave
	// comes second disposes the forwarding gate.
	private readonly object _operationsLock = new();

	private int _operationsInFlight;
	private bool _isDisposeRequested;

	private int _forwardingGateDisposals;

	/// <param name="context">
	/// The forwarding prerequisites, the hooks that report a failure or an overflow, and the buffer limits.
	/// </param>
	internal WorkspaceChangeForwarder(WorkspaceChangeForwarderContext context)
	{
		_canForwardAccessor = context.CanForwardAccessor;
		_disposal = context.Disposal;
		_ensureConnectionStartedAsync = context.EnsureConnectionStartedAsync;
		_logForwardingFailure = context.LogForwardingFailure;
		_reportOverflow = context.ReportOverflow;
		_maxBufferedPaths = context.MaxBufferedPaths;
		_bufferedChanges = new FileChangeBuffer(context.Options?.IdentityPolicy.DefaultPathComparison);
	}

	/// <summary>
	/// The number of times the forwarding gate was disposed, which a test reads and production code never branches on.
	/// </summary>
	internal int ForwardingGateDisposals => Volatile.Read(ref _forwardingGateDisposals);

	/// <summary>
	/// Begins the disposal and releases the owned synchronization gate once no forwarding operations remain in flight.
	/// </summary>
	/// <remarks>
	/// No operation is admitted after the disposal began, and the gate of this forwarder
	/// is disposed only after the last operation in flight has left, so a late forwarding operation can never observe
	/// a disposed gate. The call returns without waiting for those operations.
	/// </remarks>
	public void Dispose()
	{
		lock (_operationsLock)
		{
			if (_isDisposeRequested)
				return;

			_isDisposeRequested = true;

			if (_operationsInFlight > 0)
				return;
		}

		DisposeForwardingGate();
	}

	private void DisposeForwardingGate()
	{
		Interlocked.Increment(ref _forwardingGateDisposals);
		_forwardingGate.Dispose();
	}

	/// <summary>Registers one forwarding operation unless the disposal began.</summary>
	/// <returns>
	/// <see langword="true"/> when the operation is admitted, and the caller
	/// then calls <see cref="ExitOperation"/>; otherwise, <see langword="false"/>.
	/// </returns>
	private bool TryEnterOperation()
	{
		lock (_operationsLock)
		{
			if (_isDisposeRequested)
				return false;

			_operationsInFlight++;
			return true;
		}
	}

	/// <summary>Reports whether the disposal began, so no new forwarding starts.</summary>
	private bool IsDisposeRequested
	{
		get
		{
			lock (_operationsLock)
				return _isDisposeRequested;
		}
	}

	/// <summary>
	/// Marks one forwarding operation finished, which lets a pending disposal release the synchronization gate.
	/// </summary>
	private void ExitOperation()
	{
		bool releaseForwardingGate;

		lock (_operationsLock)
			releaseForwardingGate = --_operationsInFlight == 0 && _isDisposeRequested;

		if (releaseForwardingGate)
			DisposeForwardingGate();
	}

	/// <summary>Attempts to forward a new change set immediately.</summary>
	/// <param name="changes">The file changes to forward.</param>
	/// <param name="forwardAsync">The connection forwarding callback.</param>
	/// <param name="cancellationToken">A token that can cancel the forwarding operation.</param>
	/// <returns>
	/// <see langword="true"/> when the batch was forwarded immediately; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The change set is buffered when the startup callback reports no usable
	/// connection or throws, or when a recoverable live connection failure occurs. A startup throw is a connection gap:
	/// it must not escape into the watcher that dispatched the batch, and the changes must not be lost.
	/// When forwarding is not currently allowed, the change set is ignored. A change set that arrives after disposal
	/// was requested is dropped.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A cancellation of the caller's token buffers the batch while the owner is alive and rethrows, whether it ends
	/// the connection start, the wait for the forwarding gate or the send.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A recoverable failure re-buffers the whole batch, so a notification that was already delivered
	/// before the failure can be delivered again by a later replay. The batches this helper forwards are idempotent
	/// notification sets and the forwarding callback reports no per-notification progress, so the replay unit stays
	/// the whole batch.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	internal async Task<bool> DispatchAsync(
		IReadOnlyList<FileChange> changes,
		Func<IReadOnlyList<FileChange>, CancellationToken, Task> forwardAsync,
		CancellationToken cancellationToken
	)
	{
		if (!TryEnterOperation())
			return false;

		bool forwardingGateHeld = false;

		try
		{
			if (changes.Count == 0)
				return false;

			if (!_canForwardAccessor())
				return false;

			bool started;

			try
			{
				started = await _ensureConnectionStartedAsync(cancellationToken).ConfigureAwait(false);
			}
			catch (ObjectDisposedException)
			{
				// A disposed connection cannot start; the batch is buffered unless the owner is disposed, the same
				// rule as the live-connection ObjectDisposedException path of TryForwardAsync.
				if (!_disposal.IsDisposed)
					BufferPending(changes);

				return false;
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				// The caller gave up while the connection started: buffer the batch and surface the cancellation, as TryForwardAsync does.
				if (!_disposal.IsDisposed)
					BufferPending(changes);

				throw;
			}
			catch (Exception exception)
			{
				// An ensure-start failure is a connection gap, not a protocol defect: the batch is buffered for a
				// later replay unless the owner is disposed, and the failure is reported through the forwarding-failure
				// hook instead of escaping into the watcher that dispatched this batch.
				if (!_disposal.IsDisposed)
					BufferPending(changes);

				LogForwardingFailure(code: WorkspaceChangeForwardingFailureCodes.EnsureStartFailed, exception, changes, wasDropped: false);
				return false;
			}

			if (IsDisposeRequested)
				return false;

			if (!started)
			{
				BufferPending(changes);
				return false;
			}

			try
			{
				await _forwardingGate.WaitAsync(cancellationToken).ConfigureAwait(false);
				forwardingGateHeld = true;
			}
			catch (OperationCanceledException)
			{
				// The caller gave up while another operation held the forwarding gate: nothing was forwarded, so the batch is buffered.
				if (!_disposal.IsDisposed)
					BufferPending(changes);

				throw;
			}

			if (IsDisposeRequested)
				return false;

			if (!_canForwardAccessor())
				return false;

			return await TryForwardAsync(changes, forwardAsync, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			if (forwardingGateHeld)
				_forwardingGate.Release();

			ExitOperation();
		}
	}

	/// <summary>Replays the buffered changes now that forwarding is allowed again.</summary>
	/// <param name="forwardAsync">The connection forwarding callback.</param>
	/// <param name="cancellationToken">A token that can cancel the replay operation.</param>
	/// <returns>
	/// The buffered changes that were replayed successfully, or an empty list when none were forwarded.
	/// </returns>
	/// <remarks>
	/// If forwarding is still not allowed, the buffered set is preserved for a later replay attempt.
	/// A batch that failed a dispatch attempt is replayed before the changes that were buffered while the failed
	/// attempt was in flight.
	/// </remarks>
	internal async Task<IReadOnlyList<FileChange>> ReplayBufferedAsync(
		Func<IReadOnlyList<FileChange>, CancellationToken, Task> forwardAsync,
		CancellationToken cancellationToken
	)
	{
		if (!TryEnterOperation())
			return [];

		bool forwardingGateHeld = false;
		IReadOnlyList<FileChange>? bufferedChanges = null;

		try
		{
			// The early check runs inside the try so a throwing host accessor cannot leak the operation count.
			if (!_canForwardAccessor() || _bufferedChanges.IsEmpty)
				return [];

			await _forwardingGate.WaitAsync(cancellationToken).ConfigureAwait(false);
			forwardingGateHeld = true;

			if (IsDisposeRequested)
				return [];

			if (!_canForwardAccessor() || _bufferedChanges.IsEmpty)
				return [];

			bufferedChanges = _bufferedChanges.DrainBatch().Changes;

			if (bufferedChanges.Count == 0)
				return [];

			if (IsDisposeRequested)
				return [];

			bool forwarded = await TryForwardAsync(bufferedChanges, forwardAsync, cancellationToken).ConfigureAwait(false);

			return forwarded ? bufferedChanges : [];
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested && bufferedChanges is null)
		{
			// The gate wait was canceled before any changes were drained, so there is nothing to restore and
			// nothing was forwarded. Once a batch is drained, caller cancellation propagates instead (the drained
			// batch is re-buffered by TryForwardAsync so it is not lost).
			return [];
		}
		finally
		{
			if (forwardingGateHeld)
				_forwardingGate.Release();

			ExitOperation();
		}
	}

	/// <summary>
	/// Forwards a change set and converts recoverable transient live-forwarding failures into buffered replay state.
	/// </summary>
	/// <param name="changes">The file changes to forward.</param>
	/// <param name="forwardAsync">The connection forwarding callback.</param>
	/// <param name="cancellationToken">A token that can cancel the forwarding operation.</param>
	/// <returns>
	/// <see langword="true"/> when the batch was forwarded successfully; otherwise, <see langword="false"/>.
	/// </returns>
	private async Task<bool> TryForwardAsync(
		IReadOnlyList<FileChange> changes,
		Func<IReadOnlyList<FileChange>, CancellationToken, Task> forwardAsync,
		CancellationToken cancellationToken
	)
	{
		try
		{
			await forwardAsync(changes, cancellationToken).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
		{
			BufferReplayed(changes);
			return false;
		}
		catch (IOException exception)
		{
			BufferReplayed(changes);

			LogForwardingFailure(code: WorkspaceChangeForwardingFailureCodes.ConnectionFailed, exception, changes, wasDropped: false);
			return false;
		}
		catch (ObjectDisposedException)
		{
			if (!_disposal.IsDisposed)
				BufferReplayed(changes);

			return false;
		}
		catch (OperationCanceledException)
		{
			// The caller's token fired: re-buffer the batch so it is not lost, then surface the cancellation
			// instead of absorbing it, honoring the framework-wide caller-cancellation convention.
			if (!_disposal.IsDisposed)
				BufferReplayed(changes);

			throw;
		}
		catch (Exception exception)
		{
			// Intentional: unexpected failures are treated as logic/protocol defects rather than
			// transient connection gaps. Replaying here risks duplicating a partially observed batch
			// during later recovery, so the batch is logged and dropped on purpose.
			LogForwardingFailure(code: WorkspaceChangeForwardingFailureCodes.Unexpected, exception, changes, wasDropped: true);
			return false;
		}
	}

	private void BufferPending(IReadOnlyList<FileChange> changes)
	{
		_bufferedChanges.AddPendingRange(changes);
		CollapseOverLimit();
	}

	private void BufferReplayed(IReadOnlyList<FileChange> changes)
	{
		_bufferedChanges.AddReplayedRange(changes);
		CollapseOverLimit();
	}

	private void CollapseOverLimit()
	{
		if (_reportOverflow is null || _bufferedChanges.Count <= _maxBufferedPaths)
			return;

		// Two callers past the limit each drain a part, and the hook receives both parts, so no path escapes it.
		IReadOnlyList<FileChange> collapsed = _bufferedChanges.DrainBatch().Changes;

		if (collapsed.Count > 0)
			_reportOverflow(collapsed);
	}

	private void LogForwardingFailure(string code, Exception exception, IReadOnlyList<FileChange> changes, bool wasDropped)
	{
		string? firstPath = changes.Count > 0 ? changes[0].FilePath : null;
		_logForwardingFailure?.Invoke(new WorkspaceChangeForwardingFailure(code, exception, BatchCount: changes.Count, firstPath, wasDropped));
	}
}
