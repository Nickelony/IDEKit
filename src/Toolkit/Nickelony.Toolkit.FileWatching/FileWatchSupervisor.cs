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
	private readonly ILogger _logger;

	private enum FileWatcherRecoveryOutcome
	{
		Recovered,
		Unavailable,
		Failed,
	}

	private readonly string _displayName;
	private readonly FileWatcherFactory _fileWatcherFactory;
	private readonly Func<FileWatchSupervisor, FileChangeBatch, CancellationToken, Task> _dispatchAsync;
	private readonly Action<Task, string> _observeBackgroundTask;

	private readonly Func<bool> _isEnabled;
	private readonly Func<bool> _isDisposed;

	private readonly Action<FileWatchFailure> _reportFailure;

	// The tracker is created on first use, not in the constructor: the owner may construct the supervisor
	// from its own constructor, and the tracker factory can be a supplied delegate, so nothing reads the tracker
	// during construction and no supplied code runs before the owner is fully constructed.
	private readonly Lazy<IFileSnapshotTracker> _snapshotTracker;

	private readonly object _watcherSyncRoot = new();

	private IFileWatcher? _fileWatcher;
	private int _fileWatchFailureReported;

	/// <summary>Tracks whether a watcher start attempt is in progress, guarded by <see cref="_watcherSyncRoot"/>.</summary>
	/// <remarks>
	/// The watcher can report a failure synchronously from <c>Start</c> (for example while it is activating). The in-progress start frame observes
	/// the start outcome itself, so <see cref="HandleWatcherFailure"/> absorbs such a callback instead of re-entering recovery, which would start
	/// a second watcher the start frame cannot track.
	/// </remarks>
	private bool _isStartingFileWatcher;

	/// <param name="specification">The root, the display name, the watch patterns and the watcher and tracker factories.</param>
	/// <param name="hooks">
	/// The owner callbacks: the enabled and disposed probes, the failure report, the dispatch and the background-task observer.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="specification"/> or <paramref name="hooks"/>, a member of the specification or a delegate of the hooks
	/// is <see langword="null"/>.
	/// </exception>
	public FileWatchSupervisor(FileWatchSupervisorSpecification specification, FileWatchSupervisorHooks hooks, ILogger? logger = null)
	{
		ArgumentNullException.ThrowIfNull(specification);
		ArgumentNullException.ThrowIfNull(hooks);
		ArgumentNullException.ThrowIfNull(specification.RootFolderPath);
		ArgumentNullException.ThrowIfNull(specification.DisplayName);
		ArgumentNullException.ThrowIfNull(specification.WatchSpecifications);
		ArgumentNullException.ThrowIfNull(specification.FileWatcherFactory);
		ArgumentNullException.ThrowIfNull(specification.FileSnapshotTrackerFactory);
		ArgumentNullException.ThrowIfNull(hooks.IsEnabled);
		ArgumentNullException.ThrowIfNull(hooks.IsDisposed);
		ArgumentNullException.ThrowIfNull(hooks.ReportFailure);
		ArgumentNullException.ThrowIfNull(hooks.DispatchAsync);
		ArgumentNullException.ThrowIfNull(hooks.ObserveBackgroundTask);

		_logger = logger ?? NullLogger.Instance;
		_displayName = specification.DisplayName;
		RootFolderPath = specification.RootFolderPath;
		_fileWatcherFactory = specification.FileWatcherFactory;
		_isEnabled = hooks.IsEnabled;
		_isDisposed = hooks.IsDisposed;
		_reportFailure = hooks.ReportFailure;
		_dispatchAsync = hooks.DispatchAsync;
		_observeBackgroundTask = hooks.ObserveBackgroundTask;

		_snapshotTracker = new Lazy<IFileSnapshotTracker>(() =>
			specification.FileSnapshotTrackerFactory(specification.RootFolderPath, specification.WatchSpecifications)
		);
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
			lock (_watcherSyncRoot)
				return _fileWatcher is not null;
		}
	}

	/// <summary>Starts this root's file watcher when the owner enables watching and captures the recovery baseline snapshot.</summary>
	/// <param name="cancellationToken">A token that can cancel the baseline capture.</param>
	/// <remarks>
	/// The initial snapshot capture (a full enumeration of the root folder with file fingerprints)
	/// is awaited by the caller, so the recovery baseline is in place before the first change can be tracked. It runs on a thread-pool thread
	/// and outside the supervisor lock, so disposal, failure handling, and the owner's watcher-activity checks stay responsive while it runs.
	/// A canceled capture disposes the watcher it was started for and leaves the supervisor without one, so the next call starts over and
	/// captures the baseline.
	/// </remarks>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	public async Task EnsureWatcherStartedAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		IFileWatcher? watcherToDispose = null;
		IFileWatcher? startedWatcher = null;
		Exception? startupException = null;

		bool shouldReportFailure = false;

		lock (_watcherSyncRoot)
		{
			if (_fileWatcher is not null || !_isEnabled() || string.IsNullOrEmpty(RootFolderPath) || _isDisposed())
				return;

			// Absorb a failure callback the start raises synchronously: this frame observes the start outcome
			// itself, so a nested recovery would start a second watcher this frame cannot track.
			_isStartingFileWatcher = true;

			try
			{
				bool watcherStarted = TryStartFileWatcher(out IFileWatcher? watcher, out FileWatcherStartResult startResult);

				if (!watcherStarted)
				{
					watcherToDispose = watcher;
					shouldReportFailure = startResult.Outcome == FileWatcherStartOutcome.StartupFailed;
					startupException = startResult.StartupException;
				}
				else
				{
					_fileWatcher = watcher;
					startedWatcher = watcher;
					Interlocked.Exchange(ref _fileWatchFailureReported, 0);
				}
			}
			finally
			{
				_isStartingFileWatcher = false;
			}
		}

		// The capture runs outside the supervisor lock so disposal, failure handling, and the owner's
		// watcher-activity checks stay responsive, and on a background thread because it enumerates the whole
		// root folder and fingerprints every watched file.
		if (startedWatcher is not null)
		{
			try
			{
				await Task.Run(() => _snapshotTracker.Value.CaptureTrackedSnapshot(cancellationToken), cancellationToken).ConfigureAwait(false);
			}
			catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
			{
				ReleaseWatcherWithoutBaseline(startedWatcher);
				throw;
			}
		}

		DisposeWatcher(watcherToDispose, $"Failed to dispose an unstarted {_displayName} file watcher.");

		if (shouldReportFailure)
			ReportFileWatchStartFailure(startupException);
	}

	/// <summary>
	/// Handles a failure reported by this root's watcher: replaces the watcher, reconciles any missed tracked changes, and reports an unrecoverable
	/// failure for this root when recovery cannot continue.
	/// </summary>
	/// <param name="watcher">The failed watcher.</param>
	/// <param name="exception">The watcher error, if one was provided.</param>
	public void HandleWatcherFailure(IFileWatcher watcher, Exception? exception)
	{
		ArgumentNullException.ThrowIfNull(watcher);

		if (_isDisposed())
			return;

		// A failure callback from a watcher that was already replaced is stale: recovering or logging a restart
		// for it would describe work that is not happening. A callback that arrives while no watcher is active
		// still runs recovery, because that state can be a failed replacement attempt.
		IFileWatcher? activeWatcher;

		lock (_watcherSyncRoot)
		{
			// A failure raised synchronously while a watcher is being started is accounted for by that start
			// attempt (which observes the start outcome), not by a nested recovery that would start a second
			// watcher the start frame cannot track.
			if (_isStartingFileWatcher)
			{
				_logger.LogDebug(
					"Absorbed a {DisplayName} file-watcher failure for '{RootFolder}' raised while a watcher start was in progress.",
					_displayName,
					RootFolderPath
				);

				return;
			}

			activeWatcher = _fileWatcher;
		}

		if (activeWatcher is not null && !ReferenceEquals(activeWatcher, watcher))
		{
			_logger.LogDebug(
				"Ignored a stale {DisplayName} file-watcher failure callback for '{RootFolder}' because its watcher was already replaced.",
				_displayName,
				RootFolderPath
			);

			return;
		}

		_logger.LogWarning(
			exception,
			"{DisplayName} file watching failed for '{RootFolder}'. Attempting to restart the watcher automatically and replay any missed tracked changes.",
			_displayName,
			RootFolderPath
		);

		FileWatcherRecoveryOutcome recoveryOutcome = RecoverFileWatcher(watcher);

		if (recoveryOutcome is FileWatcherRecoveryOutcome.Recovered or FileWatcherRecoveryOutcome.Unavailable)
			return;

		if (Interlocked.Exchange(ref _fileWatchFailureReported, 1) != 0)
			return;

		_reportFailure(new FileWatchFailure(FileWatchFailureCodes.RecoveryFailed, RootFolderPath, exception));
	}

	/// <summary>Applies already forwarded file changes to this root's tracked snapshot.</summary>
	/// <param name="changes">The normalized forwarded file changes owned by this supervisor.</param>
	public void ApplyTrackedChanges(IReadOnlyList<FileChange> changes)
	{
		ArgumentNullException.ThrowIfNull(changes);
		_snapshotTracker.Value.ApplyChanges(changes);
	}

	/// <summary>Captures this root again and dispatches the difference between the tracked snapshot and the files on disk.</summary>
	/// <param name="cancellationToken">A token that can cancel the capture and is passed to the dispatch of the difference.</param>
	/// <returns>A task that completes when the difference was dispatched.</returns>
	/// <remarks>
	/// The tracked snapshot holds the changes the owner applied after forwarding them, so the difference is what the receiver missed,
	/// as after a watcher recovery. An owner calls it when it had to drop buffered changes of this root. A supervisor whose watcher
	/// is not running does nothing, because its recovery or its next start captures the root itself.
	/// </remarks>
	public Task RescanAsync(CancellationToken cancellationToken)
	{
		Dictionary<string, FileSnapshotEntry> previousSnapshot;

		lock (_watcherSyncRoot)
		{
			if (_fileWatcher is null || _isDisposed())
				return Task.CompletedTask;

			previousSnapshot = _snapshotTracker.Value.CloneTrackedSnapshot();
		}

		return RecoverTrackedSnapshotAndReconcileAsync(previousSnapshot, cancellationToken);
	}

	/// <summary>Disposes this root's active watcher.</summary>
	public void Dispose()
	{
		IFileWatcher? watcher;

		lock (_watcherSyncRoot)
		{
			watcher = _fileWatcher;
			_fileWatcher = null;
		}

		DisposeWatcher(watcher, $"Failed to dispose the {_displayName} file watcher.");
	}

	/// <summary>Attempts to replace a failed watcher, reconcile any missed tracked changes, and classify the recovery outcome.</summary>
	/// <param name="failedWatcher">The watcher that reported the failure.</param>
	private FileWatcherRecoveryOutcome RecoverFileWatcher(IFileWatcher failedWatcher)
	{
		bool watcherRecovered = false;
		bool replacementWatcherStarted = false;
		bool startupFailed = false;
		bool rootFolderUnavailable = false;

		Exception? startupException = null;

		IFileWatcher? failedWatcherToDispose = failedWatcher;
		IFileWatcher? replacementWatcherToDispose = null;

		Dictionary<string, FileSnapshotEntry>? previousSnapshot = null;

		// Decide under the lock whether recovery is needed, and capture the baseline snapshot required for
		// reconciliation; the fresh capture that follows runs outside the lock (see below).
		lock (_watcherSyncRoot)
		{
			if (!ReferenceEquals(_fileWatcher, failedWatcher))
			{
				watcherRecovered = _fileWatcher is not null;
			}
			else
			{
				previousSnapshot = _snapshotTracker.Value.CloneTrackedSnapshot();
				_fileWatcher = null;
			}

			if (!watcherRecovered && !_isDisposed() && _isEnabled() && !string.IsNullOrEmpty(RootFolderPath))
			{
				// Absorb a failure callback the replacement start raises synchronously: this frame classifies the
				// failed start, and a nested recovery would start a watcher chain this frame cannot track.
				_isStartingFileWatcher = true;

				try
				{
					bool replacementStarted = TryStartFileWatcher(out IFileWatcher? replacementWatcher, out FileWatcherStartResult startResult);

					if (replacementStarted)
					{
						_fileWatcher = replacementWatcher;
						watcherRecovered = true;
						replacementWatcherStarted = true;
						Interlocked.Exchange(ref _fileWatchFailureReported, 0);
					}
					else
					{
						startupFailed = startResult.Outcome == FileWatcherStartOutcome.StartupFailed;
						rootFolderUnavailable = startResult.Outcome == FileWatcherStartOutcome.RootFolderMissing;
						startupException = startResult.StartupException;
						replacementWatcherToDispose = replacementWatcher;
					}
				}
				finally
				{
					_isStartingFileWatcher = false;
				}
			}
		}

		// Dispose watcher instances outside the lock so recovery bookkeeping stays responsive.
		DisposeWatcher(failedWatcherToDispose, $"Failed to dispose a {_displayName} file watcher while recovering from a watcher error.");

		DisposeWatcher(
			replacementWatcherToDispose,
			$"Failed to dispose a {_displayName} file watcher while recovering from a watcher error."
		);

		if (watcherRecovered)
		{
			_logger.LogInformation(
				"{DisplayName} file watching recovered successfully for '{RootFolder}'.",
				_displayName,
				RootFolderPath
			);

			// Reconcile any tracked changes that may have happened while the watcher was unavailable. The fresh
			// capture and the replay run on a background thread (see RecoverTrackedSnapshotAndReconcileAsync), so
			// the watcher-failure callback returns promptly instead of walking the whole root folder on the
			// notification thread that also serializes disposal.
			if (replacementWatcherStarted && previousSnapshot is not null)
			{
				_observeBackgroundTask(
					RecoverTrackedSnapshotAndReconcileAsync(previousSnapshot, CancellationToken.None),
					$"{_displayName} file watcher recovery reconciliation"
				);
			}

			return FileWatcherRecoveryOutcome.Recovered;
		}

		if (rootFolderUnavailable)
		{
			_logger.LogInformation(
				"{DisplayName} file watching remains unavailable for '{RootFolder}' because the root folder does not exist.",
				_displayName,
				RootFolderPath
			);

			return FileWatcherRecoveryOutcome.Unavailable;
		}

		// Log startup failures separately so the caller can surface the right watcher-failure message.
		if (startupFailed)
		{
			_logger.LogWarning(
				startupException,
				"{DisplayName} file watching could not be restarted for '{RootFolder}' because watcher startup failed.",
				_displayName,
				RootFolderPath
			);
		}

		return FileWatcherRecoveryOutcome.Failed;
	}

	/// <summary>
	/// Reports a watcher startup failure once until a watcher starts again: logs the warning and raises the file-watcher-failure report
	/// when none was raised yet.
	/// </summary>
	/// <param name="exception">The startup exception reported by the watcher, if any.</param>
	private void ReportFileWatchStartFailure(Exception? exception)
	{
		if (Interlocked.Exchange(ref _fileWatchFailureReported, 1) != 0)
			return;

		_logger.LogWarning(
			exception,
			"{DisplayName} file watching could not start for '{RootFolder}'. External file changes will not be forwarded until the watcher can be started successfully.",
			_displayName,
			RootFolderPath
		);

		_reportFailure(new FileWatchFailure(FileWatchFailureCodes.StartFailed, RootFolderPath, exception));
	}

	/// <summary>
	/// Captures the current folder state on a background thread and replays its delta against an earlier tracked snapshot, after a watcher
	/// recovery or a rescan.
	/// </summary>
	/// <param name="previousSnapshot">The tracked snapshot captured before the watcher was replaced or the rescan began.</param>
	/// <param name="cancellationToken">A token that can cancel the capture and is passed to the dispatch.</param>
	/// <remarks>
	/// The capture enumerates the whole root folder and fingerprints every watched file, so it must not run
	/// on the watcher's failure-notification thread, which also serializes disposal. It runs on a thread-pool thread, mirroring the initial
	/// capture in <see cref="EnsureWatcherStartedAsync"/>. An owner that was disposed while the recovery was scheduled skips the capture,
	/// because the tracked snapshot has no readers then.
	/// </remarks>
	private async Task RecoverTrackedSnapshotAndReconcileAsync(
		Dictionary<string, FileSnapshotEntry> previousSnapshot,
		CancellationToken cancellationToken
	)
	{
		if (_isDisposed())
			return;

		Dictionary<string, FileSnapshotEntry> currentSnapshot = await Task.Run(
				_snapshotTracker.Value.ReplaceTrackedSnapshotWithCurrent,
				cancellationToken
			)
			.ConfigureAwait(false);

		await ReconcileSnapshotAsync(previousSnapshot, currentSnapshot, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>Replays the tracked file delta between an earlier tracked snapshot and a fresh capture.</summary>
	/// <param name="previousSnapshot">The tracked snapshot captured before the watcher was replaced or the rescan began.</param>
	/// <param name="currentSnapshot">The fresh snapshot captured afterwards.</param>
	/// <param name="cancellationToken">A token that is passed to the dispatch.</param>
	private async Task ReconcileSnapshotAsync(
		Dictionary<string, FileSnapshotEntry> previousSnapshot,
		Dictionary<string, FileSnapshotEntry> currentSnapshot,
		CancellationToken cancellationToken
	)
	{
		if (_isDisposed())
			return;

		FileChangeBatch batch = _snapshotTracker.Value.BuildDeltaBatch(previousSnapshot, currentSnapshot);

		if (batch.Count == 0)
			return;

		_logger.LogInformation(
			"Replaying {Count} reconciled {DisplayName} file change(s) for '{RootFolder}'.",
			batch.Count,
			_displayName,
			RootFolderPath
		);

		await _dispatchAsync(this, batch, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Attempts to create and start a file watcher, classifying a throwing factory or start call as a startup failure instead of letting
	/// it escape.
	/// </summary>
	/// <param name="watcher">Receives the created watcher, when any.</param>
	/// <param name="startResult">Receives the watcher start result, carrying the outcome and any startup exception.</param>
	/// <returns><see langword="true"/> when the watcher started; otherwise, <see langword="false"/>.</returns>
	private bool TryStartFileWatcher(out IFileWatcher? watcher, out FileWatcherStartResult startResult)
	{
		watcher = null;

		try
		{
			watcher = _fileWatcherFactory(
				RootFolderPath,
				(batch, cancellationToken) => _dispatchAsync(this, batch, cancellationToken),
				HandleWatcherFailure
			);

			ArgumentNullException.ThrowIfNull(watcher);

			startResult = watcher.Start();
		}
		catch (Exception exception)
		{
			// A throwing watcher factory must not escape into request APIs; classify it as a startup failure so it
			// surfaces through the watcher-failure report instead.
			startResult = new(FileWatcherStartOutcome.StartupFailed, exception);
		}

		return startResult.Succeeded;
	}

	/// <summary>Disposes a watcher whose baseline capture was canceled, unless a recovery already replaced it.</summary>
	/// <param name="watcher">The watcher the canceled start created.</param>
	private void ReleaseWatcherWithoutBaseline(IFileWatcher watcher)
	{
		IFileWatcher? watcherToDispose = null;

		lock (_watcherSyncRoot)
		{
			if (ReferenceEquals(_fileWatcher, watcher))
			{
				_fileWatcher = null;
				watcherToDispose = watcher;
			}
		}

		DisposeWatcher(watcherToDispose, $"Failed to dispose a {_displayName} file watcher after its start was canceled.");
	}

	private void DisposeWatcher(IFileWatcher? watcher, string message)
	{
		if (watcher is null)
			return;

		try
		{
			watcher.Dispose();
		}
		catch (Exception exception)
		{
			_logger.LogDebug(exception, "{Message}", message);
		}
	}
}
