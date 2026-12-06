namespace Nickelony.Toolkit.FileWatching;

/// <summary>Owns the file-watching lifecycle for one root folder.</summary>
/// <remarks>
/// The owner creates one supervisor per root folder and routes forwarded or replayed changes to the owning supervisor.
/// A watcher failure is contained to its own root: the supervisor restarts its watcher, reconciles the changes
/// missed during the outage, and reports an unrecoverable failure only for its own root. The rationale lives
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FileWatchingGuide.md">file-watching guide</see>.
/// </remarks>
public sealed class FileWatchSupervisor : IDisposable
{
	private readonly SupervisorContext _context;
	private readonly WatcherState _state = new();
	private readonly WatcherStartCoordinator _start;
	private readonly WatcherRecoveryCoordinator _recovery;
	private readonly ReconciliationRunner _reconciliation;
	private readonly FileWatchSupervisorHooks _hooks;

	// Every batch of this root reaches the owner through this gate: the batch of the current watcher, one of a failed watcher that still
	// drains, a recovery replay and a rescan. The semaphore is never disposed, because a call that waits on it may outlive the supervisor.
	private readonly SemaphoreSlim _dispatchGate = new(1, 1);

	// Disposal cancels the token, so a capture that is walking the root folder stops instead of finishing for a supervisor nobody reads.
	private readonly CancellationTokenSource _lifetime = new();

	/// <summary>Creates a supervisor for one root folder.</summary>
	/// <param name="request">
	/// The root, the display name, the watch patterns, the optional watcher and tracker factories, the retry interval
	/// of a missing root and the clock. A missing root is reported either way, and without a retry interval the watcher
	/// starts again only when the owner calls <see cref="EnsureWatcherStartedAsync"/>.
	/// </param>
	/// <param name="hooks">
	/// The owner callbacks: the enabled and disposed probes, the failure report, the dispatch and, optionally,
	/// the background-task observer.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or <paramref name="hooks"/>, a member of the request other than a factory,
	/// the retry interval or the clock, or a delegate of the hooks other than the observer is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <see cref="FileWatchSupervisorRequest.RootRetryInterval"/> of <paramref name="request"/> is not positive.
	/// </exception>
	public FileWatchSupervisor(FileWatchSupervisorRequest request, FileWatchSupervisorHooks hooks, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(request);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(request.RootFolderPath);
		ArgumentNullException.ThrowIfNull(request.DisplayName);
		ArgumentNullException.ThrowIfNull(request.WatchSpecifications);
		ArgumentNullException.ThrowIfNull(hooks.IsEnabled);
		ArgumentNullException.ThrowIfNull(hooks.IsDisposed);
		ArgumentNullException.ThrowIfNull(hooks.ReportFailure);
		ArgumentNullException.ThrowIfNull(hooks.DispatchAsync);

		if (request.RootRetryInterval is { } rootRetryInterval)
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(rootRetryInterval, TimeSpan.Zero, "request.RootRetryInterval");

		RootFolderPath = request.RootFolderPath;

		_hooks = hooks;

		_context = new SupervisorContext(
			request,
			hooks,
			dispatchAsync: DispatchSerializedAsync,
			onWatcherFailed: HandleWatcherFailure,
			lifetime: _lifetime,
			logger: logger ?? NullLogger.Instance
		);

		_reconciliation = new ReconciliationRunner(_context, _state);
		_start = new WatcherStartCoordinator(_context, _state, _reconciliation);
		_recovery = new WatcherRecoveryCoordinator(context: _context, state: _state, start: _start, reconciliation: _reconciliation);

		if (request.RootRetryInterval is { } interval)
			_context.RootRetry = new RootRetryTimer(interval, _context.TimeProvider, StartAfterRootRetry);
	}

	/// <summary>The normalized root folder this supervisor owns.</summary>
	public string RootFolderPath { get; }

	/// <summary>Whether the watcher of this root is active.</summary>
	/// <remarks>
	/// The owner uses this to keep a nested root covered: while this supervisor's watcher is inactive
	/// (not started yet, or being recovered), the delivering outer watcher forwards and tracks the root's changes
	/// instead of filtering them away.
	/// </remarks>
	public bool IsWatcherActive
	{
		get
		{
			lock (_state.SyncRoot)
				return _state.Watcher is not null;
		}
	}

	/// <summary>
	/// Starts this root's file watcher when the owner enables watching and captures the recovery baseline snapshot.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the baseline capture.</param>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The watcher factory, the watcher's start and the initial snapshot
	/// capture run outside the supervisor lock, so disposal, failure handling and the owner's watcher-activity checks
	/// stay responsive.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A call that arrives while another start runs waits for that start to settle, then decides again.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The baseline capture, a full enumeration of the root folder with file fingerprints,
	/// runs on a thread-pool thread, and the caller awaits it, so the recovery baseline is in place before the first
	/// change can be tracked.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A failure that the watcher reports before its start settles is recovered after the baseline capture.
	/// A failure that it reports while the capture runs replaces the watcher at once, and its reconciliation waits
	/// for the baseline.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A canceled capture disposes the watcher it was started for and leaves the supervisor without one, so the next
	/// call starts over and captures the baseline. Disposing the supervisor cancels a running capture too, and the call
	/// then returns without a baseline.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Task EnsureWatcherStartedAsync(CancellationToken cancellationToken) => _start.EnsureStartedAsync(cancellationToken);

	/// <summary>Applies already forwarded file changes to this root's tracked snapshot.</summary>
	/// <param name="changes">The normalized forwarded file changes owned by this supervisor.</param>
	public void ApplyTrackedChanges(IReadOnlyList<FileChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);
		_context.SnapshotTracker.ApplyChanges(changes);
	}

	/// <summary>
	/// Captures this root again and dispatches the difference between the tracked snapshot and the files on disk.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that can cancel the capture and is passed to the dispatch of the difference.
	/// </param>
	/// <returns>A task that completes when the difference was dispatched.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the capture published.
	/// </exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The tracked snapshot holds the changes that the owner applied after forwarding them, so the difference
	/// is what the receiver missed, as after a watcher recovery.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An owner calls it when it had to drop buffered changes of this root. A rescan that follows
	/// a recovery whose dispatch faulted compares against what the owner saw before that recovery, so it also delivers
	/// the difference that dispatch lost.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A supervisor whose watcher is not running does nothing, because its recovery or its next start captures
	/// the root itself.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A cancellation before the capture publishes leaves the tracked snapshot
	/// as it was and dispatches nothing. After that point, the difference is still dispatched, and the dispatch
	/// receives the token.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A dispatch that faults faults the returned task, and the next rescan
	/// delivers the difference again. Disposing the supervisor during the capture cancels it, and the call then ends
	/// without a dispatch.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Task RescanAsync(CancellationToken cancellationToken)
	{
		lock (_state.SyncRoot)
		{
			if (_state.Watcher is null || _context.IsOwnerDisposed())
				return Task.CompletedTask;
		}

		return _reconciliation.RunAsync(retriesDispatch: false, cancellationToken);
	}

	/// <summary>Disposes this root's active watcher and stops any later start.</summary>
	/// <remarks>
	/// A watcher whose start is in progress is disposed when that start ends, and the start reports no failure.
	/// Disposal does not wait for it. A capture that is running is canceled, so it publishes nothing.
	/// </remarks>
	public void Dispose()
	{
		IFileWatcher? watcher;
		bool isFirstDisposal;

		lock (_state.SyncRoot)
		{
			isFirstDisposal = !_state.IsClosed;
			_state.IsClosed = true;
			watcher = _state.Watcher;
			_state.Watcher = null;
		}

		if (isFirstDisposal)
		{
			// A callback registered on the lifetime token that throws must not keep the watcher from being disposed.
			CallbackContainment.TryCancel(
				_lifetime,

				exception =>
					_context.Logger.LogDebug(
						exception,
						"A cancellation callback of the {DisplayName} file watch supervisor failed.",
						_context.DisplayName
					)
			);

			_lifetime.Dispose();
			_context.RootRetry?.Dispose();
		}

		_context.DisposeWatcher(watcher, $"Failed to dispose the {_context.DisplayName} file watcher.");
	}

	/// <summary>
	/// Handles a failure reported by this root's watcher: replaces the watcher, reconciles any missed tracked changes,
	/// and reports an unrecoverable failure for this root when recovery cannot continue.
	/// </summary>
	/// <param name="watcher">The failed watcher.</param>
	/// <param name="exception">The watcher error, if one was provided.</param>
	internal void HandleWatcherFailure(IFileWatcher watcher, Exception? exception) => _recovery.HandleWatcherFailure(watcher, exception);

	private async Task DispatchSerializedAsync(FileChangeBatch batch, CancellationToken cancellationToken)
	{
		await _dispatchGate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			await _hooks.DispatchAsync(this, batch, cancellationToken).ConfigureAwait(false);
		}
		finally
		{
			_ = _dispatchGate.Release();
		}
	}

	private void StartAfterRootRetry()
	{
		_context.ObserveBackgroundTask(
			_start.EnsureStartedAsync(_context.LifetimeToken),
			$"{_context.DisplayName} file watcher start after the root folder was missing"
		);
	}
}
