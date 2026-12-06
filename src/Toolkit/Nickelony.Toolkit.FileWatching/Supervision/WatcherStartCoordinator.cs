namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Starts the watcher of a supervisor and captures the baseline snapshot, and settles the start of a replacement
/// for a recovery.
/// </summary>
/// <remarks>
/// The factory and the start of the watcher run outside the supervisor lock. A start claims
/// <see cref="WatcherState.PendingStart"/> under the lock, so a second call waits for it and a failure callback
/// raised meanwhile is absorbed. Settling the start installs the watcher under the lock and, for the first start,
/// opens the baseline capture in the same step, so no failure can reach the recovery between the install and the fence.
/// </remarks>
internal sealed class WatcherStartCoordinator
{
	private readonly SupervisorContext _context;
	private readonly WatcherState _state;
	private readonly ReconciliationRunner _reconciliation;

	internal WatcherStartCoordinator(SupervisorContext context, WatcherState state, ReconciliationRunner reconciliation)
	{
		_context = context;
		_state = state;
		_reconciliation = reconciliation;
	}

	/// <summary>
	/// Starts the watcher when the owner enables watching and captures the recovery baseline snapshot.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the baseline capture.</param>
	/// <exception cref="OperationCanceledException"><paramref name="cancellationToken"/> was canceled.</exception>
	internal async Task EnsureStartedAsync(CancellationToken cancellationToken)
	{
		cancellationToken.ThrowIfCancellationRequested();

		PendingWatcherStart start;

		while (true)
		{
			Task startInProgress;

			lock (_state.SyncRoot)
			{
				if (
					_state.Watcher is not null
					|| !_context.IsEnabled()
					|| string.IsNullOrEmpty(_context.RootFolderPath)
					|| _state.IsClosed
					|| _context.IsOwnerDisposed()
				)
				{
					return;
				}

				if (_state.PendingStart is null)
				{
					// Claim the start. A failure callback the start raises is absorbed while the claim is held: this frame
					// observes the start outcome itself, so a nested recovery would start a second watcher it cannot track.
					start = _state.PendingStart = new PendingWatcherStart();
					break;
				}

				startInProgress = _state.PendingStart.Completion.Task;
			}

			// Another call or a recovery is starting the watcher. Wait for that start to settle, then decide again,
			// as a call that queued behind a lock would.
			await startInProgress.WaitAsync(cancellationToken).ConfigureAwait(false);
		}

		bool watcherStarted = TryLaunch(out IFileWatcher? watcher, out FileWatcherStartResult startResult);
		StartSettlement settlement = Settle(start, watcherStarted, watcher, opensBaseline: true);

		if (!settlement.Installed || watcher is null)
		{
			_context.DisposeWatcher(
				watcher,

				watcherStarted
					? $"Failed to dispose a {_context.DisplayName} file watcher that started after the supervisor was disposed."
					: $"Failed to dispose an unstarted {_context.DisplayName} file watcher."
			);

			if (!watcherStarted && !settlement.SupervisorDisposed)
			{
				if (startResult.Outcome == FileWatcherStartOutcome.Failed)
					ReportStartFailure(startResult.Exception);
				else if (startResult.Outcome == FileWatcherStartOutcome.RootUnavailable)
					ReportRootUnavailable();
			}

			return;
		}

		await CaptureBaselineAsync(watcher, settlement, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Creates a file watcher and starts it, classifying a throwing factory or start call as a startup failure
	/// instead of letting it escape.
	/// </summary>
	/// <param name="watcher">Receives the created watcher, when any.</param>
	/// <param name="startResult">
	/// Receives the watcher start result, carrying the outcome and any startup exception.
	/// </param>
	/// <returns><see langword="true"/> when the watcher started; otherwise, <see langword="false"/>.</returns>
	internal bool TryLaunch(out IFileWatcher? watcher, out FileWatcherStartResult startResult)
	{
		watcher = null;

		try
		{
			watcher = _context.FileWatcherFactory(_context.RootFolderPath, _context.DispatchAsync, _context.OnWatcherFailed);

			ArgumentNullException.ThrowIfNull(watcher);

			startResult = watcher.Start();
		}
		catch (Exception exception)
		{
			// A throwing watcher factory must not escape into request APIs; classify it as a startup failure so it
			// surfaces through the watcher-failure report instead.
			startResult = new(FileWatcherStartOutcome.Failed, exception);
		}

		return startResult.Succeeded;
	}

	/// <summary>
	/// Ends the start in progress and installs the started watcher unless the supervisor or its owner
	/// was disposed meanwhile.
	/// </summary>
	/// <param name="start">The start the caller claimed.</param>
	/// <param name="watcherStarted">Whether the watcher started.</param>
	/// <param name="watcher">The watcher the start created, when any.</param>
	/// <param name="opensBaseline">
	/// Whether an installed watcher opens the baseline capture that a recovery waits for.
	/// </param>
	/// <returns>
	/// Whether the watcher was installed, whether disposal ended the start, and the failure the watcher
	/// reported meanwhile.
	/// </returns>
	internal StartSettlement Settle(PendingWatcherStart start, bool watcherStarted, IFileWatcher? watcher, bool opensBaseline)
	{
		try
		{
			lock (_state.SyncRoot)
			{
				_state.PendingStart = null;

				if (_state.IsClosed || _context.IsOwnerDisposed())
					return new StartSettlement(Installed: false, SupervisorDisposed: true, FailureRaced: false, RacedFailure: null, Baseline: null);

				if (!watcherStarted)
					return new StartSettlement(Installed: false, SupervisorDisposed: false, FailureRaced: false, RacedFailure: null, Baseline: null);

				_state.Watcher = watcher;
				_state.RearmFailureReport();

				BaselineGate? baseline = null;

				if (opensBaseline)
					baseline = _state.Baseline = new BaselineGate();

				bool failureRaced = watcher is not null && ReferenceEquals(start.FailedWatcher, watcher);

				return new StartSettlement(
					Installed: true,
					SupervisorDisposed: false,
					failureRaced,
					RacedFailure: failureRaced ? start.Failure : null,
					baseline
				);
			}
		}
		finally
		{
			// Complete after the lock is released, so a waiting call decides again without contending with this frame.
			start.Completion.TrySetResult();
		}
	}

	/// <summary>
	/// Reports a watcher startup failure once until a watcher starts again: logs the warning and raises
	/// the file-watcher-failure report when none was raised yet.
	/// </summary>
	/// <param name="exception">The startup exception reported by the watcher, if any.</param>
	internal void ReportStartFailure(Exception? exception)
	{
		if (!_state.TryClaimFailureReport(FileWatchFailureCodes.StartFailed))
			return;

		_context.Logger.LogWarning(
			exception,
			"{DisplayName} file watching could not start for '{RootFolder}'. External file changes will not be forwarded until the watcher can be started successfully.",
			_context.DisplayName,
			_context.RootFolderPath
		);

		_context.ReportFailure(new FileWatchFailure(FileWatchFailureCodes.StartFailed, _context.RootFolderPath, exception));
	}

	/// <summary>
	/// Reports a missing root once until a watcher starts again, and arms the retry when the owner opted in with a root
	/// retry interval.
	/// </summary>
	/// <remarks>
	/// The report does not depend on the opt-in. Without an interval, the root stays unwatched until the owner calls
	/// <see cref="EnsureStartedAsync"/> again.
	/// </remarks>
	internal void ReportRootUnavailable()
	{
		_context.RootRetry?.Arm();

		if (!_state.TryClaimFailureReport(FileWatchFailureCodes.RootUnavailable))
			return;

		if (_context.RootRetry is null)
		{
			_context.Logger.LogWarning(
				"{DisplayName} file watching is unavailable for '{RootFolder}' because the root folder does not exist. The owner starts it again.",
				_context.DisplayName,
				_context.RootFolderPath
			);
		}
		else
		{
			_context.Logger.LogWarning(
				"{DisplayName} file watching is unavailable for '{RootFolder}' because the root folder does not exist. The start is retried until the folder reappears.",
				_context.DisplayName,
				_context.RootFolderPath
			);
		}

		_context.ReportFailure(new FileWatchFailure(FileWatchFailureCodes.RootUnavailable, _context.RootFolderPath, Exception: null));
	}

	// The capture runs outside the supervisor lock so disposal, failure handling, and the owner's watcher-activity checks stay
	// responsive. It runs on a background thread because it enumerates the whole root folder and fingerprints every watched file
	// whose held fingerprint it cannot reuse.
	//
	// The baseline completes in every outcome, so a recovery that waits for it never waits for a capture that ended.
	private async Task CaptureBaselineAsync(IFileWatcher watcher, StartSettlement settlement, CancellationToken cancellationToken)
	{
		using var capture = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _context.LifetimeToken);

		bool published = false;

		try
		{
			await Task.Run(() => _context.SnapshotTracker.CaptureTrackedSnapshot(capture.Token), capture.Token).ConfigureAwait(false);
			published = true;
		}
		catch (OperationCanceledException) when (capture.IsCancellationRequested)
		{
			ReleaseWatcherWithoutBaseline(watcher);

			if (cancellationToken.IsCancellationRequested)
				throw;

			// Only disposal canceled the capture, and a disposed supervisor starts nothing, so the call ends as it does when it finds the supervisor disposed.
			return;
		}
		finally
		{
			settlement.Baseline?.Complete(published);
		}

		// The watcher failed before the start settled, so it was absorbed. Recover now that the baseline is in place.
		if (settlement.FailureRaced)
		{
			_context.OnWatcherFailed(watcher, settlement.RacedFailure);
			return;
		}

		// A recovery that found the root missing kept the snapshot the owner saw, and the baseline replaced the tracked one,
		// so the changes made while the root was missing are reconciled now.
		if (_reconciliation.HasUnreconciledSnapshot())
		{
			_context.ObserveBackgroundTask(
				_reconciliation.RunAsync(retriesDispatch: true, CancellationToken.None),
				$"{_context.DisplayName} file watcher reconciliation after the root reappeared"
			);
		}
	}

	/// <summary>
	/// Disposes a watcher whose baseline capture was canceled, unless a recovery already replaced it.
	/// </summary>
	/// <param name="watcher">The watcher the canceled start created.</param>
	private void ReleaseWatcherWithoutBaseline(IFileWatcher watcher)
	{
		IFileWatcher? watcherToDispose = null;

		lock (_state.SyncRoot)
		{
			if (ReferenceEquals(_state.Watcher, watcher))
			{
				_state.Watcher = null;
				watcherToDispose = watcher;
			}
		}

		_context.DisposeWatcher(watcherToDispose, $"Failed to dispose a {_context.DisplayName} file watcher after its start was canceled.");
	}
}
