namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Replaces a failed watcher, schedules the reconciliation of the changes missed meanwhile, and reports a failure
/// it cannot recover from.
/// </summary>
/// <remarks>
/// The replacement start runs outside the supervisor lock, as every start does. The reconciliation runs on a background
/// task that waits for the baseline capture first, so a failure that arrives while the baseline is still being captured
/// recovers against the baseline and not against an empty snapshot. A replacement that fails while it starts
/// is replaced in turn, and a failure notice replaces at most <see cref="MaxChainedRecoveries"/> watchers in a row
/// before it reports the failure.
/// </remarks>
internal sealed class WatcherRecoveryCoordinator
{
	/// <summary>
	/// The most replacements in a row that one failure notice starts, when each replacement fails
	/// before its start settles.
	/// </summary>
	internal const int MaxChainedRecoveries = 5;

	private enum RecoveryOutcome
	{
		Recovered,
		Unavailable,
		Failed,
		Abandoned,
	}

	private readonly SupervisorContext _context;
	private readonly WatcherState _state;
	private readonly WatcherStartCoordinator _start;
	private readonly ReconciliationRunner _reconciliation;

	internal WatcherRecoveryCoordinator(
		SupervisorContext context,
		WatcherState state,
		WatcherStartCoordinator start,
		ReconciliationRunner reconciliation
	)
	{
		_context = context;
		_state = state;
		_start = start;
		_reconciliation = reconciliation;
	}

	/// <summary>
	/// Handles a failure reported by this root's watcher: replaces the watcher, reconciles any missed tracked changes,
	/// and reports an unrecoverable failure for this root when recovery cannot continue.
	/// </summary>
	/// <param name="watcher">The failed watcher.</param>
	/// <param name="exception">The watcher error, if one was provided.</param>
	internal void HandleWatcherFailure(IFileWatcher watcher, Exception? exception)
	{
		for (int chained = 1; ; chained++)
		{
			if (RecoverOnce(watcher, exception) is not { } raced)
				return;

			if (chained >= MaxChainedRecoveries)
			{
				GiveUp(raced.Watcher, raced.Failure);
				return;
			}

			watcher = raced.Watcher;
			exception = raced.Failure;
		}
	}

	/// <summary>Replaces the failed watcher once.</summary>
	/// <returns>
	/// The replacement and its failure when the replacement failed before its start settled, so the caller recovers
	/// it in turn; otherwise, <see langword="null"/>.
	/// </returns>
	private (IFileWatcher Watcher, Exception? Failure)? RecoverOnce(IFileWatcher watcher, Exception? exception)
	{
		if (_context.IsOwnerDisposed())
			return null;

		// A failure callback from a watcher that was already replaced is stale: recovering or logging a restart
		// for it would describe work that is not happening. A callback that arrives while no watcher is active
		// still runs recovery, because that state can be a failed replacement attempt.
		IFileWatcher? activeWatcher;

		lock (_state.SyncRoot)
		{
			if (_state.IsClosed)
				return null;

			// A failure raised while a watcher is being started is accounted for by that start attempt, which
			// observes the start outcome, not by a nested recovery that would start a second watcher the start
			// frame cannot track. The start keeps the failure, so a watcher that reports it and still starts is
			// recovered once the start settles instead of staying installed after its native watchers stopped.
			if (_state.PendingStart is { } pendingStart)
			{
				pendingStart.FailedWatcher = watcher;
				pendingStart.Failure = exception;

				_context.Logger.LogDebug(
					"Absorbed a {DisplayName} file-watcher failure for '{RootFolder}' raised while a watcher start was in progress.",
					_context.DisplayName,
					_context.RootFolderPath
				);

				return null;
			}

			activeWatcher = _state.Watcher;
		}

		if (activeWatcher is not null && !ReferenceEquals(activeWatcher, watcher))
		{
			_context.Logger.LogDebug(
				"Ignored a stale {DisplayName} file-watcher failure callback for '{RootFolder}' because its watcher was already replaced.",
				_context.DisplayName,
				_context.RootFolderPath
			);

			return null;
		}

		_context.Logger.LogWarning(
			exception,
			"{DisplayName} file watching failed for '{RootFolder}'. Attempting to restart the watcher automatically and replay any missed tracked changes.",
			_context.DisplayName,
			_context.RootFolderPath
		);

		RecoveryOutcome recoveryOutcome = Recover(watcher, out IFileWatcher? racedWatcher, out Exception? racedFailure);

		if (recoveryOutcome is RecoveryOutcome.Recovered && racedWatcher is not null)
			return (racedWatcher, racedFailure);

		if (recoveryOutcome is RecoveryOutcome.Recovered or RecoveryOutcome.Unavailable or RecoveryOutcome.Abandoned)
			return null;

		ReportRecoveryFailure(exception);

		return null;
	}

	private void ReportRecoveryFailure(Exception? exception)
	{
		if (!_state.TryClaimFailureReport(FileWatchFailureCodes.RecoveryFailed))
			return;

		_context.ReportFailure(new FileWatchFailure(FileWatchFailureCodes.RecoveryFailed, _context.RootFolderPath, exception));
	}

	// The replacements keep failing as they start, so the last one is released and the failure is reported, which leaves the supervisor
	// without a watcher until the owner starts it again.
	private void GiveUp(IFileWatcher failedWatcher, Exception? exception)
	{
		lock (_state.SyncRoot)
		{
			if (ReferenceEquals(_state.Watcher, failedWatcher))
				_state.Watcher = null;
		}

		_context.DisposeWatcher(
			failedWatcher,
			$"Failed to dispose a {_context.DisplayName} file watcher while giving up on recovering from a watcher error."
		);

		_context.Logger.LogWarning(
			exception,
			"{DisplayName} file watching for '{RootFolder}' could not be restarted: {MaxRecoveries} replacement watchers in a row failed as they started.",
			_context.DisplayName,
			_context.RootFolderPath,
			MaxChainedRecoveries
		);

		ReportRecoveryFailure(exception);
	}

	/// <summary>
	/// Attempts to replace a failed watcher, reconcile any missed tracked changes, and classify the recovery outcome.
	/// </summary>
	/// <param name="failedWatcher">The watcher that reported the failure.</param>
	/// <param name="racedWatcher">
	/// Receives the replacement when it reported a failure before its start settled, so the caller recovers it in turn.
	/// </param>
	/// <param name="racedFailure">Receives the failure of <paramref name="racedWatcher"/>.</param>
	private RecoveryOutcome Recover(IFileWatcher failedWatcher, out IFileWatcher? racedWatcher, out Exception? racedFailure)
	{
		racedWatcher = null;
		racedFailure = null;

		bool watcherRecovered = false;
		bool replacementWatcherStarted = false;
		bool startupFailed = false;
		bool rootFolderUnavailable = false;
		bool abandoned = false;
		bool replacementFailureRaced = false;
		bool failedWatcherWasActive = false;

		Exception? startupException = null;
		Exception? replacementFailure = null;

		IFileWatcher? replacementWatcher = null;
		IFileWatcher? replacementWatcherToDispose = null;

		PendingWatcherStart? start = null;

		// Decide under the lock whether recovery is needed; the replacement start that follows runs outside the lock.
		lock (_state.SyncRoot)
		{
			if (!ReferenceEquals(_state.Watcher, failedWatcher))
			{
				watcherRecovered = _state.Watcher is not null;
			}
			else
			{
				failedWatcherWasActive = true;
				_state.Watcher = null;
			}

			if (!watcherRecovered)
			{
				if (_state.IsClosed || _state.PendingStart is not null)
				{
					// Disposal ends recovery, and a start that is already running settles the watcher itself.
					abandoned = true;
				}
				else if (!_context.IsOwnerDisposed() && _context.IsEnabled() && !string.IsNullOrEmpty(_context.RootFolderPath))
				{
					// Absorb a failure callback the replacement start raises: this frame classifies the failed start,
					// and a nested recovery would start a watcher chain this frame cannot track.
					start = _state.PendingStart = new PendingWatcherStart();
				}
			}
		}

		if (start is not null)
		{
			bool replacementStarted = _start.Launch(out replacementWatcher, out FileWatcherStartResult startResult);
			StartSettlement settlement = _start.Settle(start, watcherStarted: replacementStarted, watcher: replacementWatcher, opensBaseline: false);

			if (settlement.Installed)
			{
				watcherRecovered = true;
				replacementWatcherStarted = true;
				replacementFailureRaced = settlement.FailureRaced;
				replacementFailure = settlement.RacedFailure;
			}
			else if (settlement.SupervisorDisposed)
			{
				abandoned = true;
				replacementWatcherToDispose = replacementWatcher;
			}
			else
			{
				startupFailed = startResult.Outcome == FileWatcherStartOutcome.StartupFailed;
				rootFolderUnavailable = startResult.Outcome == FileWatcherStartOutcome.RootFolderMissing;
				startupException = startResult.Exception;
				replacementWatcherToDispose = replacementWatcher;
			}
		}

		// Dispose watcher instances outside the lock so recovery bookkeeping stays responsive.
		_context.DisposeWatcher(failedWatcher, $"Failed to dispose a {_context.DisplayName} file watcher while recovering from a watcher error.");

		_context.DisposeWatcher(
			replacementWatcherToDispose,
			$"Failed to dispose a {_context.DisplayName} file watcher while recovering from a watcher error."
		);

		if (abandoned)
			return RecoveryOutcome.Abandoned;

		if (watcherRecovered)
		{
			_context.Logger.LogInformation(
				"{DisplayName} file watching recovered successfully for '{RootFolder}'.",
				_context.DisplayName,
				_context.RootFolderPath
			);

			// Reconcile any tracked changes that may have happened while the watcher was unavailable. The reconciliation waits for the
			// baseline capture and then captures the root on a background thread, so the watcher-failure callback returns promptly
			// instead of walking the whole root folder on the notification thread that also serializes disposal.
			if (replacementWatcherStarted && failedWatcherWasActive)
			{
				_context.ObserveBackgroundTask(
					_reconciliation.RunAsync(retriesDispatch: true, CancellationToken.None),
					$"{_context.DisplayName} file watcher recovery reconciliation"
				);
			}

			// The replacement failed before its start settled, so that failure was absorbed. The caller recovers it now.
			if (replacementFailureRaced && replacementWatcher is not null)
			{
				racedWatcher = replacementWatcher;
				racedFailure = replacementFailure;
			}

			return RecoveryOutcome.Recovered;
		}

		if (rootFolderUnavailable)
		{
			if (failedWatcherWasActive && _context.RootRetry is not null)
				_reconciliation.RetainOwnerSnapshot();

			_start.ReportRootUnavailable();

			_context.Logger.LogInformation(
				"{DisplayName} file watching remains unavailable for '{RootFolder}' because the root folder does not exist.",
				_context.DisplayName,
				_context.RootFolderPath
			);

			return RecoveryOutcome.Unavailable;
		}

		// Log startup failures separately so the caller can surface the right watcher-failure message.
		if (startupFailed)
		{
			_context.Logger.LogWarning(
				startupException,
				"{DisplayName} file watching could not be restarted for '{RootFolder}' because watcher startup failed.",
				_context.DisplayName,
				_context.RootFolderPath
			);
		}

		return RecoveryOutcome.Failed;
	}
}
