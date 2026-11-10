namespace Nickelony.Toolkit.FileWatching;

/// <summary>Owns the file-watching lifecycle for one root folder.</summary>
/// <remarks>
/// The owner creates one supervisor per root folder and routes
/// forwarded or replayed changes to the owning supervisor. A watcher failure is contained to its own root: the supervisor restarts its watcher,
/// reconciles the changes missed during the outage, and reports an unrecoverable failure only for its own root. The rationale lives
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/FileWatchingGuide.md">file-watching guide</see>.
/// </remarks>
public sealed class FileWatchSupervisor : IDisposable
{
	private readonly SupervisorContext _context;
	private readonly WatcherState _state = new();
	private readonly WatcherStartCoordinator _start;
	private readonly WatcherRecoveryCoordinator _recovery;
	private readonly ReconciliationRunner _reconciliation;

	// Disposal cancels the token, so a capture that is walking the root folder stops instead of finishing for a supervisor nobody reads.
	private readonly CancellationTokenSource _lifetime = new();

	/// <summary>Creates a supervisor with a no-op logger, which does not report a missing root.</summary>
	/// <param name="specification">
	/// The root, the display name, the watch patterns and, optionally, the watcher and tracker factories. A missing root is not reported,
	/// and the watcher starts again only when the owner calls <see cref="EnsureWatcherStartedAsync"/>.
	/// </param>
	/// <param name="hooks">
	/// The owner callbacks: the enabled and disposed probes, the failure report, the dispatch and, optionally, the background-task observer.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="specification"/> or <paramref name="hooks"/>, a member of the specification other than a factory or a delegate of the hooks
	/// is <see langword="null"/>.
	/// </exception>
	public FileWatchSupervisor(FileWatchSupervisorSpecification specification, FileWatchSupervisorHooks hooks)
		: this(specification, hooks, logger: null, rootRetryInterval: null, timeProvider: null) { }

	/// <summary>Creates a supervisor that logs to the given logger and does not report a missing root.</summary>
	/// <param name="specification">The root, the display name, the watch patterns and, optionally, the watcher and tracker factories.</param>
	/// <param name="hooks">
	/// The owner callbacks: the enabled and disposed probes, the failure report, the dispatch and, optionally, the background-task observer.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="specification"/> or <paramref name="hooks"/>, a member of the specification other than a factory or a delegate of the hooks
	/// is <see langword="null"/>.
	/// </exception>
	public FileWatchSupervisor(FileWatchSupervisorSpecification specification, FileWatchSupervisorHooks hooks, ILogger? logger)
		: this(specification, hooks, logger, rootRetryInterval: null, timeProvider: null) { }

	/// <summary>Creates a supervisor that reports a missing root and starts its watcher again when the root reappears.</summary>
	/// <param name="specification">The root, the display name, the watch patterns and, optionally, the watcher and tracker factories.</param>
	/// <param name="hooks">
	/// The owner callbacks: the enabled and disposed probes, the failure report, the dispatch and, optionally, the background-task observer.
	/// </param>
	/// <param name="rootRetryInterval">
	/// The time between two starts while the root folder does not exist. The first start and a recovery report a missing root
	/// once through <see cref="FileWatchSupervisorHooks.ReportFailure"/> with the code <see cref="FileWatchFailureCodes.RootUnavailable"/>.
	/// </param>
	/// <param name="timeProvider">The clock that times the retry.</param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="specification"/>, <paramref name="hooks"/> or <paramref name="timeProvider"/>, a member of the specification
	/// other than a factory or a delegate of the hooks is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="rootRetryInterval"/> is not positive.</exception>
	public FileWatchSupervisor(
		FileWatchSupervisorSpecification specification,
		FileWatchSupervisorHooks hooks,
		TimeSpan rootRetryInterval,
		TimeProvider timeProvider,
		ILogger? logger
	)
		: this(specification, hooks, logger, rootRetryInterval, timeProvider) { }

	private FileWatchSupervisor(
		FileWatchSupervisorSpecification specification,
		FileWatchSupervisorHooks hooks,
		ILogger? logger,
		TimeSpan? rootRetryInterval,
		TimeProvider? timeProvider
	)
	{
		ArgumentNullException.ThrowIfNull(specification);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(specification.RootFolderPath);
		ArgumentNullException.ThrowIfNull(specification.DisplayName);
		ArgumentNullException.ThrowIfNull(specification.WatchSpecifications);
		ArgumentNullException.ThrowIfNull(hooks.IsEnabled);
		ArgumentNullException.ThrowIfNull(hooks.IsDisposed);
		ArgumentNullException.ThrowIfNull(hooks.ReportFailure);
		ArgumentNullException.ThrowIfNull(hooks.DispatchAsync);

		RootFolderPath = specification.RootFolderPath;

		_context = new SupervisorContext(
			specification,
			hooks,
			dispatchAsync: (batch, cancellationToken) => hooks.DispatchAsync(this, batch, cancellationToken),
			onWatcherFailed: HandleWatcherFailure,
			lifetime: _lifetime,
			logger: logger ?? NullLogger.Instance
		);

		_reconciliation = new ReconciliationRunner(_context, _state);
		_start = new WatcherStartCoordinator(_context, _state, _reconciliation);
		_recovery = new WatcherRecoveryCoordinator(context: _context, state: _state, start: _start, reconciliation: _reconciliation);

		if (rootRetryInterval is { } interval)
		{
			ArgumentOutOfRangeException.ThrowIfLessThanOrEqual(interval, TimeSpan.Zero, nameof(rootRetryInterval));

			ArgumentNullException.ThrowIfNull(timeProvider);

			_context.Clock = timeProvider;
			_context.RootRetry = new RootRetryTimer(interval, _context.Clock, StartAfterRootRetry);
		}
	}

	/// <summary>The clock that times the retry of a faulted reconciliation dispatch, which a test replaces.</summary>
	internal TimeProvider Clock
	{
		get => _context.Clock;
		init => _context.Clock = value;
	}

	/// <summary>The normalized root folder this supervisor owns.</summary>
	public string RootFolderPath { get; }

	/// <remarks>
	/// The owner uses this to keep a nested root covered: while this supervisor's watcher is inactive (not started yet, or being recovered),
	/// the delivering outer watcher forwards and tracks the root's changes instead of filtering them away.
	/// </remarks>
	public bool IsWatcherActive
	{
		get
		{
			lock (_state.SyncRoot)
				return _state.Watcher is not null;
		}
	}

	/// <summary>Starts this root's file watcher when the owner enables watching and captures the recovery baseline snapshot.</summary>
	/// <param name="cancellationToken">A token that can cancel the baseline capture.</param>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	/// <remarks>
	/// The watcher factory, the watcher's start and the initial snapshot capture run outside the supervisor lock, so disposal,
	/// failure handling and the owner's watcher-activity checks stay responsive while they run. A call that arrives
	/// while another start is running waits for that start to settle, then decides again. A failure the watcher reports before its start settles
	/// is recovered after the baseline capture. The capture (a full enumeration of the root folder with file fingerprints) is awaited by the caller,
	/// so the recovery baseline is in place before the first change can be tracked. It runs on a thread-pool thread. A failure the watcher reports
	/// while the capture runs replaces the watcher at once, and its reconciliation waits for the baseline, so it compares against the baseline.
	/// A canceled capture disposes the watcher it was started for and leaves the supervisor without one, so the next call starts
	/// over and captures the baseline. Disposing the supervisor cancels a running capture too, and the call then returns without a baseline.
	/// </remarks>
	public Task EnsureWatcherStartedAsync(CancellationToken cancellationToken) => _start.EnsureStartedAsync(cancellationToken);

	/// <summary>Applies already forwarded file changes to this root's tracked snapshot.</summary>
	/// <param name="changes">The normalized forwarded file changes owned by this supervisor.</param>
	public void ApplyTrackedChanges(IReadOnlyList<FileChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);
		_context.SnapshotTracker.ApplyChanges(changes);
	}

	/// <summary>Captures this root again and dispatches the difference between the tracked snapshot and the files on disk.</summary>
	/// <param name="cancellationToken">A token that can cancel the capture and is passed to the dispatch of the difference.</param>
	/// <returns>A task that completes when the difference was dispatched.</returns>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled before the capture published.</exception>
	/// <remarks>
	/// The tracked snapshot holds the changes the owner applied after forwarding them, so the difference
	/// is what the receiver missed, as after a watcher recovery. An owner calls it when it had to drop buffered
	/// changes of this root. A rescan that follows a recovery whose dispatch faulted compares against what the owner saw before that recovery,
	/// so it also delivers the difference that dispatch lost. A supervisor whose watcher is not running does nothing, because its recovery
	/// or its next start captures the root itself. A cancellation before the capture published leaves the tracked
	/// snapshot as it was and dispatches nothing; after it, the difference is still dispatched and receives the token. A dispatch that faults faults
	/// the returned task, and the next rescan delivers the difference again. Disposing the supervisor during the capture cancels it, and the call
	/// then ends without a dispatch.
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
				exception => _context.Logger.LogDebug(exception, "A cancellation callback of the {DisplayName} file watch supervisor failed.", _context.DisplayName)
			);

			_lifetime.Dispose();
			_context.RootRetry?.Dispose();
		}

		_context.DisposeWatcher(watcher, $"Failed to dispose the {_context.DisplayName} file watcher.");
	}

	/// <summary>
	/// Handles a failure reported by this root's watcher: replaces the watcher, reconciles any missed tracked changes, and reports an unrecoverable
	/// failure for this root when recovery cannot continue.
	/// </summary>
	/// <param name="watcher">The failed watcher.</param>
	/// <param name="exception">The watcher error, if one was provided.</param>
	internal void HandleWatcherFailure(IFileWatcher watcher, Exception? exception) => _recovery.HandleWatcherFailure(watcher, exception);

	private void StartAfterRootRetry()
	{
		_context.ObserveBackgroundTask(
			_start.EnsureStartedAsync(_context.LifetimeToken),
			$"{_context.DisplayName} file watcher start after the root folder was missing"
		);
	}
}
