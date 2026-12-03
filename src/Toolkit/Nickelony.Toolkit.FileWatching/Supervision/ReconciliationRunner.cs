namespace Nickelony.Toolkit.FileWatching;

/// <summary>
/// Captures the root again and dispatches the delta between the tracked snapshot the owner saw and the files on disk,
/// for a recovery or a rescan.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A run first waits for the baseline capture of the latest start, because the tracked snapshot holds
/// nothing before that capture publishes, and a delta against nothing reports every file as created.
/// </description>
/// </item>
/// <item>
/// <description>
/// A baseline that ends without publishing leaves nothing to compare with, so the run captures the root
/// and dispatches nothing. That capture is the baseline of the runs after it.
/// </description>
/// </item>
/// <item>
/// <description>
/// The latest run owns the delta, so an earlier run that finishes its capture later dispatches nothing.
/// </description>
/// </item>
/// <item>
/// <description>
/// A latest run whose capture did not publish hands the delta to the newest earlier run that is still capturing.
/// When no such run is left, the delta waits for the next run.
/// </description>
/// </item>
/// <item>
/// <description>
/// The snapshot that the owner saw stays in <see cref="WatcherState.UnreconciledSnapshot"/>
/// until a dispatch of the delta succeeds. The next run compares against the owner's view, and not against the capture
/// whose dispatch faulted, because that capture already replaced the tracked snapshot.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class ReconciliationRunner
{
	// A recovery has no caller to hand a fault to, so its dispatch retries with bounded exponential backoff, then reports the failure, and the delta
	// waits for the next run.
	private const int MaxDispatchAttempts = 3;

	private static readonly TimeSpan s_dispatchRetryBaseDelay = TimeSpan.FromSeconds(1);

	private readonly SupervisorContext _context;
	private readonly WatcherState _state;

	internal ReconciliationRunner(SupervisorContext context, WatcherState state)
	{
		_context = context;
		_state = state;
	}

	/// <summary>
	/// Keeps the tracked snapshot as the snapshot the owner saw, so a later reconciliation reports what changed since.
	/// </summary>
	/// <remarks>
	/// A recovery that finds the root missing calls it before the next start replaces the tracked
	/// snapshot with a new baseline. A baseline that did not publish leaves no snapshot the owner saw, so the call
	/// keeps nothing.
	/// </remarks>
	internal void RetainOwnerSnapshot()
	{
		BaselineGate? baseline;

		lock (_state.SyncRoot)
			baseline = _state.Baseline;

		if (baseline is { Published: { IsCompletedSuccessfully: false } or { Result: false } })
			return;

		lock (_state.SyncRoot)
			_state.UnreconciledSnapshot ??= _context.SnapshotTracker.CloneTrackedSnapshot();
	}

	/// <summary>
	/// Whether a reconciliation that did not finish, or a missing root, left a snapshot the owner saw
	/// to compare against.
	/// </summary>
	internal bool HasUnreconciledSnapshot()
	{
		lock (_state.SyncRoot)
			return _state.UnreconciledSnapshot is not null;
	}

	/// <summary>Runs one reconciliation.</summary>
	/// <param name="retriesDispatch">
	/// Whether a faulted dispatch is retried, as a recovery does because nobody awaits it, instead of thrown
	/// to the caller.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the capture and is passed to the dispatch.</param>
	/// <returns>
	/// A task that completes when the delta was dispatched, or when the run found nothing to dispatch.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> was canceled before the capture published.
	/// </exception>
	internal async Task RunAsync(bool retriesDispatch, CancellationToken cancellationToken)
	{
		if (IsOver())
			return;

		using var reconciliation = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _context.LifetimeToken);

		bool baselinePublished = true;
		BaselineGate? baseline;

		try
		{
			lock (_state.SyncRoot)
				baseline = _state.Baseline;

			if (baseline is not null)
				baselinePublished = await baseline.Published.WaitAsync(reconciliation.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (IsCanceledByDisposalOnly(cancellationToken))
		{
			return;
		}

		if (IsOver())
			return;

		(long generation, IReadOnlyDictionary<string, FileSnapshotEntry>? previousSnapshot, bool introduced) = BeginRun(baselinePublished);

		IReadOnlyDictionary<string, FileSnapshotEntry> currentSnapshot;

		try
		{
			currentSnapshot = await Task.Run(
					() => _context.SnapshotTracker.ReplaceTrackedSnapshotWithCurrent(reconciliation.Token),
					reconciliation.Token
				)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (IsCanceledByDisposalOnly(cancellationToken))
		{
			// Only disposal canceled the capture, and nobody reads the tracked snapshot of a disposed supervisor.
			return;
		}
		catch
		{
			// A capture that did not publish left the tracked snapshot as the owner saw it.
			AbandonRun(generation, introduced);
			throw;
		}

		EndCapture(generation);

		if (!baselinePublished)
			AdoptCaptureAsBaseline(baseline);

		if (previousSnapshot is null || IsOver() || !OwnsDelta(generation))
			return;

		FileChangeBatch batch = _context.SnapshotTracker.CompareSnapshots(previousSnapshot, currentSnapshot);

		if (batch.Count == 0)
		{
			MarkReconciled(generation);
			return;
		}

		_context.Logger.LogInformation(
			"Replaying {Count} reconciled {DisplayName} file change(s) for '{RootFolder}'.",
			batch.Count,
			_context.DisplayName,
			_context.RootFolderPath
		);

		await DispatchAsync(batch, generation, retriesDispatch, reconciliation, cancellationToken).ConfigureAwait(false);
	}

	private async Task DispatchAsync(
		FileChangeBatch batch,
		long generation,
		bool retriesDispatch,
		CancellationTokenSource reconciliation,
		CancellationToken cancellationToken
	)
	{
		for (int attempt = 1; ; attempt++)
		{
			try
			{
				await _context.DispatchAsync(batch, cancellationToken).ConfigureAwait(false);

				MarkReconciled(generation);

				return;
			}
			catch (Exception exception) when (retriesDispatch && !IsOver() && !cancellationToken.IsCancellationRequested && OwnsDelta(generation))
			{
				if (attempt >= MaxDispatchAttempts)
				{
					// The fault still reaches the observer of the task, and the owner learns that its view of the root is stale.
					ReportReconciliationFailure(exception);
					throw;
				}

				TimeSpan delay = s_dispatchRetryBaseDelay * Math.Pow(2, attempt - 1);

				_context.Logger.LogWarning(
					exception,
					"Replaying the reconciled {DisplayName} file changes for '{RootFolder}' did not complete (attempt {Attempt} of {MaxAttempts}). Trying again in {Delay}.",
					_context.DisplayName,
					_context.RootFolderPath,
					attempt,
					MaxDispatchAttempts,
					delay
				);

				try
				{
					await Task.Delay(delay, _context.TimeProvider, reconciliation.Token).ConfigureAwait(false);
				}
				catch (OperationCanceledException)
				{
					// Disposal ended the wait, or the caller canceled the token that the dispatch also observes.
					return;
				}

				// A newer run took the delta while this one waited, so sending this batch again would put an older delta after the newer one.
				if (IsOver() || !OwnsDelta(generation))
					return;
			}
		}
	}

	private void ReportReconciliationFailure(Exception exception)
	{
		if (!_state.TryClaimFailureReport(FileWatchFailureCodes.ReconciliationFailed))
			return;

		_context.ReportFailure(new FileWatchFailure(FileWatchFailureCodes.ReconciliationFailed, _context.RootFolderPath, exception));
	}

	/// <summary>Claims a generation and picks the snapshot to compare against, under the supervisor lock.</summary>
	/// <param name="baselinePublished">Whether the baseline capture of the latest start published.</param>
	/// <returns>
	/// The generation of this run, the snapshot the owner
	/// saw (or <see langword="null"/> when there is none), and whether this run is the one that took that snapshot
	/// from the tracker.
	/// </returns>
	private (long Generation, IReadOnlyDictionary<string, FileSnapshotEntry>? PreviousSnapshot, bool Introduced) BeginRun(bool baselinePublished)
	{
		lock (_state.SyncRoot)
		{
			long generation = ++_state.ReconciliationGeneration;
			IReadOnlyDictionary<string, FileSnapshotEntry>? previousSnapshot = _state.UnreconciledSnapshot;
			bool introduced = false;

			_state.DeltaOwnerGeneration = generation;

			if (previousSnapshot is null && baselinePublished)
			{
				// The capture replaces the tracked snapshot, so from here on the owner's view lives only in this reference.
				previousSnapshot = _state.UnreconciledSnapshot = _context.SnapshotTracker.CloneTrackedSnapshot();
				introduced = true;
			}

			if (previousSnapshot is not null)
				_state.ComparingReconciliations.Add(generation);

			return (generation, previousSnapshot, introduced);
		}
	}

	// The capture of this run published, so the tracked snapshot is a baseline now, and the gate of the baseline that did not publish is cleared
	// because it does not stand for the tracked snapshot. A newer start has replaced the gate by then, and its baseline stands.
	private void AdoptCaptureAsBaseline(BaselineGate? gate)
	{
		lock (_state.SyncRoot)
		{
			if (ReferenceEquals(_state.Baseline, gate))
				_state.Baseline = null;
		}
	}

	private void EndCapture(long generation)
	{
		lock (_state.SyncRoot)
			_state.ComparingReconciliations.Remove(generation);
	}

	// A capture that did not publish gives up the delta. The run that took the snapshot clears it, because nothing else compares against it;
	// a run that only used it passes the delta to the newest earlier run that still compares and has not captured yet.
	private void AbandonRun(long generation, bool introduced)
	{
		lock (_state.SyncRoot)
		{
			_state.ComparingReconciliations.Remove(generation);

			if (_state.DeltaOwnerGeneration != generation)
				return;

			if (introduced)
				_state.UnreconciledSnapshot = null;
			else if (_state.ComparingReconciliations.Count > 0)
				_state.DeltaOwnerGeneration = _state.ComparingReconciliations.Max;
		}
	}

	private bool OwnsDelta(long generation)
	{
		lock (_state.SyncRoot)
			return _state.DeltaOwnerGeneration == generation;
	}

	private void MarkReconciled(long generation)
	{
		lock (_state.SyncRoot)
		{
			if (_state.DeltaOwnerGeneration == generation)
				_state.UnreconciledSnapshot = null;
		}
	}

	private bool IsOver() => _context.IsOwnerDisposed() || _context.LifetimeToken.IsCancellationRequested;

	private bool IsCanceledByDisposalOnly(CancellationToken cancellationToken) =>
		_context.LifetimeToken.IsCancellationRequested && !cancellationToken.IsCancellationRequested;
}
