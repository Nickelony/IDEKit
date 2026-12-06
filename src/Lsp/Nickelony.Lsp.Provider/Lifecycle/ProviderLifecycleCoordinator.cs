using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Lsp.Provider;

/// <summary>Runs the lifecycle of a provider's language-server connection.</summary>
/// <remarks>
/// <para>
/// One startup lock serializes startup and restart,
/// so concurrent callers share one recovery flow. The startup lock is never disposed: the semaphore allocates
/// a kernel handle only when its wait handle is requested, so skipping disposal avoids racing in-flight startup leases
/// that may still release it. The coordinator is therefore not <see cref="IDisposable"/>.
/// </para>
/// </remarks>
[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The startup lock is never disposed on purpose; see the remarks."
)]
internal sealed class ProviderLifecycleCoordinator
{
	private readonly ILanguageServerClient? _client;
	private readonly StartupState _startupState;
	private readonly ProviderLifetime _disposal;
	private readonly ProviderEvents _events;
	private readonly StartupFailureReporter _failureReporter;
	private readonly MirroredDocumentTracker _documents;
	private readonly LanguageServerFeatureProviderOptions _options;
	private readonly LanguageServerFeatureProviderTestHooks _testHooks;

	private readonly string _workspaceRootFolderPathsDisplayText;

	private readonly string _providerDisplayName;
	private readonly RequestTimeoutCounter _timeouts;
	private readonly RestartBudget _restartBudget;

	// Counts the restarts that the provider started itself because requests kept timing out, apart from the restarts of a server that dies, so a
	// slow server ends in the failed state with a report instead of restarting without end.
	private readonly RestartBudget _timeoutRestartBudget;

	private readonly ILogger _logger;

	private readonly SemaphoreSlim _startLock = new(1, 1);

	// The restart that every caller of a down connection shares, so a caller that is canceled leaves the wait and the
	// restart goes on for the callers that remain.

	// The field is read and written under its own lock, and the restart clears it before it releases the startup lock, so a
	// caller that takes the lock afterwards never joins a restart that already ended.
	private readonly object _sharedRestartGate = new();
	private Task<bool>? _sharedRestart;

	// Snapshots whose post-restart reopen did not run to completion. Written and read under the startup lock; the
	// lock-free view in PendingReopenDocuments is for tests, so the field is volatile.
	private volatile IReadOnlyList<MirroredDocumentSnapshot>? _pendingReopenDocuments;

	// The collaborators that bring state back after a start. They depend on this coordinator, so the composition attaches them once, after it
	// built them and before any caller can start the provider.
	private IDocumentReopener? _reopener;
	private IWorkspaceWatchRestorer? _watchRestorer;

	/// <param name="context">The collaborators the coordinator runs against.</param>
	internal ProviderLifecycleCoordinator(ProviderLifecycleContext context)
	{
		_client = context.Provider.Client;
		_startupState = context.StartupState;
		_disposal = context.Provider.Disposal;
		_events = context.Events;
		_failureReporter = context.FailureReporter;
		_documents = context.Provider.Documents;
		_options = context.Provider.Options;
		_testHooks = context.TestHooks;
		_workspaceRootFolderPathsDisplayText = context.WorkspaceRootFolderPathsDisplayText;
		_providerDisplayName = context.Provider.ProviderDisplayName;
		_timeouts = context.Timeouts;
		_logger = context.Provider.Logger;

		_restartBudget = new RestartBudget(_options.MaxServerRestarts, _options.ServerRestartWindow, context.TimeProvider ?? TimeProvider.System);

		_timeoutRestartBudget = new RestartBudget(
			_options.MaxServerRestarts,
			_options.ServerRestartWindow,
			context.TimeProvider ?? TimeProvider.System
		);
	}

	/// <summary>The provider's lifecycle state.</summary>
	/// <remarks>
	/// The host's readiness decision is the provider's availability; the state serves the provider's own transitions
	/// and its tests.
	/// </remarks>
	internal LanguageServerFeatureProviderState State => _startupState.State;

	private IDocumentReopener Reopener => _reopener ?? throw new InvalidOperationException("The restart participants are not attached.");

	private IWorkspaceWatchRestorer WatchRestorer =>
		_watchRestorer ?? throw new InvalidOperationException("The restart participants are not attached.");

	/// <summary>Attaches the collaborators that bring state back after a start succeeded.</summary>
	/// <param name="reopener">Reopens the documents that a restart captured.</param>
	/// <param name="watchRestorer">Brings workspace watching back.</param>
	/// <remarks>
	/// Both collaborators call back into this coordinator, so the composition builds them after it and attaches
	/// them before the provider is handed out.
	/// </remarks>
	internal void Attach(IDocumentReopener reopener, IWorkspaceWatchRestorer watchRestorer)
	{
		_reopener = reopener;
		_watchRestorer = watchRestorer;
	}

	/// <summary>Whether the connection is ready to carry a document operation, as a lock-free snapshot.</summary>
	/// <remarks>
	/// The connection is ready
	/// when a client is present and ready, its most recent startup succeeded on the current connection generation,
	/// and the provider is not disposed. The start path reads the same rule through <see cref="IsStartReady"/>:
	/// the provider's availability adds the state check on top, and the per-document operations observe this snapshot
	/// instead of starting the connection themselves. The conjunction deliberately repeats conditions that look implied
	/// by the provider state, because <see cref="MarkConnectionUnavailable"/> invalidates the startup-succeeded flag
	/// before the state transition runs, so availability must not be reported during that transient window.
	/// </remarks>
	internal bool IsConnectionReady => !_disposal.IsDisposed && _client is { } client && IsStartReady(client);

	/// <summary>
	/// Whether the provider ended its session because the server was restarted more often than the options allow,
	/// or because its requests timed out more often than they allow.
	/// </summary>
	/// <remarks>
	/// The refusal fails the provider until <see cref="RestartServerAsync"/> clears it, so no member may call
	/// the client meanwhile. The budget is exhausted when the refusal is decided, shortly before the session is ended,
	/// so a member that reads this flag as set never reaches a client that is still ending its session.
	/// </remarks>
	internal bool HasEndedClient => _restartBudget.IsExhausted || _timeoutRestartBudget.IsExhausted;

	/// <summary>
	/// The snapshots a restart replay still owes, or <see langword="null"/> when no replay is pending.
	/// </summary>
	/// <remarks>
	/// The read takes no lock, so it is a snapshot for tests; the local-commit decision reads the field
	/// under the startup lock.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot>? PendingReopenDocuments => _pendingReopenDocuments;

	/// <summary>
	/// Ensures the language-server connection is running and that tracked documents and workspace watching are restored
	/// after reconnects.
	/// </summary>
	/// <returns><see langword="true"/> when the connection is ready; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// Run this outside a document lane: a restart replays tracked documents
	/// by queueing per-document scheduler operations, and queueing scheduler work from inside an operation is rejected
	/// by the scheduler and would deadlock the operation's own lane while it waits on the startup lock.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Document operations observe the connection readiness snapshot instead of starting the connection themselves.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A caller writes provider state only for an attempt it owns, which begins once the caller holds the startup
	/// lock and finds no completed start to join. A caller canceled earlier writes nothing, so a start that completed
	/// while it waited stays ready.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A canceled owner marks the provider unavailable unless its own start had already completed.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A restart, which is a start after an earlier one completed while the client is down, is one task
	/// that every caller of the down connection shares, because it replays the tracked documents
	/// for all of them. The token ends only the caller's wait for it: a canceled caller throws, and the restart goes
	/// on until it completes, fails or the provider is disposed.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	internal async Task<bool> EnsureConnectionStartedAsync(CancellationToken cancellationToken)
	{
		if (_disposal.IsDisposed || _client is not { } client)
			return false;

		if (TryLatchHardFailure())
			return false;

		using var fastPathDisposeAwareCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposal.Token);

		// Fast path: once the client is healthy, keep the workspace watcher alive and avoid taking the startup lock.
		if (await TryReuseHealthyConnectionAsync(client, fastPathDisposeAwareCts.Token).ConfigureAwait(false))
			return true;

		if (_startupState.HasCompletedStartupOnce && !client.IsReady)
			return await JoinSharedRestartAsync(client, cancellationToken).ConfigureAwait(false);

		return await StartAsync(client, observesLockWait: true, isSharedRestart: false, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Waits for the restart that the callers of a down connection share, and starts it when none runs.
	/// </summary>
	/// <param name="client">The client whose session the restart replaces.</param>
	/// <param name="cancellationToken">A token that can end the wait of this caller.</param>
	/// <returns><see langword="true"/> when the connection is ready; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The restart runs with no caller token, so only disposal ends it. A caller that is canceled leaves the wait,
	/// and a caller that arrives while the restart runs joins it, so the replay of the tracked documents runs once.
	/// </remarks>
	private async Task<bool> JoinSharedRestartAsync(ILanguageServerClient client, CancellationToken cancellationToken)
	{
		// A caller that is canceled before it joins owns no restart, so it does not start one.
		cancellationToken.ThrowIfCancellationRequested();
		return await WaitForSharedRestartAsync(StartOrJoinSharedRestartAsync(client), cancellationToken).ConfigureAwait(false);
	}

	private Task<bool> StartOrJoinSharedRestartAsync(ILanguageServerClient client)
	{
		lock (_sharedRestartGate)
		{
			if (_sharedRestart is { } running)
				return running;

			Task<bool> restart = Task.Run(() => RunSharedRestartAsync(client), CancellationToken.None);

			// A restart that faults after every caller left would raise an unobserved task exception, so its fault is read here; the callers
			// that remain still receive it from the task.
			_ = restart.ContinueWith(
				continuationAction: static task => _ = task.Exception,
				cancellationToken: CancellationToken.None,
				continuationOptions: TaskContinuationOptions.OnlyOnFaulted | TaskContinuationOptions.ExecuteSynchronously,
				scheduler: TaskScheduler.Default
			);

			_sharedRestart = restart;

			return restart;
		}
	}

	private async Task<bool> WaitForSharedRestartAsync(Task<bool> restart, CancellationToken cancellationToken)
	{
		// Observation seam (unset in production): fires as this caller reaches the restart that it waits for.
		_testHooks.StartupLockWaitObserver?.Invoke();

		try
		{
			return await restart.WaitAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (_disposal.IsDisposed && exception is OperationCanceledException or ObjectDisposedException)
		{
			// A client disposed after the restart began fails the start with its disposal exception; only a disposal makes that a refusal.
			return false;
		}
	}

	private async Task<bool> RunSharedRestartAsync(ILanguageServerClient client)
	{
		try
		{
			return await StartAsync(client, observesLockWait: false, isSharedRestart: true, cancellationToken: CancellationToken.None)
				.ConfigureAwait(false);
		}
		catch (Exception exception) when (LogUnobservedFailure(exception))
		{
			throw;
		}
	}

	// A restart that fails after every caller left has nobody to throw to, so the failure is logged; the callers that remain receive it too.
	private bool LogUnobservedFailure(Exception exception)
	{
		if (!_disposal.IsDisposed)
		{
			_logger.LogDebug(
				exception,
				"The {DisplayName} language server restart for workspace '{Workspace}' ended with an exception.",
				_providerDisplayName,
				_workspaceRootFolderPathsDisplayText
			);
		}

		return false;
	}

	private async Task<bool> StartAsync(
		ILanguageServerClient client,
		bool observesLockWait,
		bool isSharedRestart,
		CancellationToken cancellationToken
	)
	{
		using var disposeAwareStartupCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposal.Token);

		CancellationToken effectiveStartupCancellationToken = disposeAwareStartupCts.Token;

		bool startLockHeld = false;
		bool ownsAttempt = false;

		try
		{
			// Observation seam (unset in production): fires as this caller reaches the startup lock.
			if (observesLockWait)
				_testHooks.StartupLockWaitObserver?.Invoke();

			// Serialize startup and restart work so concurrent callers share one recovery flow.
			await _startLock.WaitAsync(effectiveStartupCancellationToken).ConfigureAwait(false);
			startLockHeld = true;

			// The connection generation the reopen decision below is made on. A concurrent connection invalidation can
			// make EnsureStartedAsync replace the session; RecaptureReopenList compares this generation with the started one.
			long observedConnectionGeneration = client.ConnectionGeneration;

			// Re-check state after taking the lock so concurrent callers share the same restart/startup work.
			if (TryLatchHardFailure())
				return false;

			if (await TryJoinCompletedStartAsync(client, effectiveStartupCancellationToken).ConfigureAwait(false))
				return true;

			// The caller owns an attempt from here on, and only an owner writes provider state for it.
			ownsAttempt = true;

			// A server that starts and dies is started again by the next request, so the restarts in the window are counted
			// before another one runs.

			// Only an attempt that finds the client down starts a server, and only one after an earlier session is a restart: a
			// resumed replay on a ready client starts no process, so the budget neither refuses it nor disposes the live client.
			bool isRestart = !client.IsReady && _startupState.HasCompletedStartupOnce;

			// A start that replaces a session the provider ended because its requests timed out is counted against the budget of those restarts.
			bool endedByTimeouts = isRestart && _timeouts.IsRestartRequested;

			if (isRestart && !(endedByTimeouts ? _timeoutRestartBudget : _restartBudget).TryAdmitRestart(out int restartsInWindow))
			{
				await RegisterRestartLimitReachedAsync(client, restartsInWindow, endedByTimeouts).ConfigureAwait(false);
				return false;
			}

			SetProviderState(LanguageServerFeatureProviderState.Starting);

			IReadOnlyList<MirroredDocumentSnapshot> documentsToReopen = PrepareReopen(client, out bool isReplayListPartial);

			// Start the client, replay the documents that were tracked before the start, then settle the start.
			(bool startupSucceeded, long startedConnectionGeneration, Exception? startupException) = await EnsureClientStartedAsync(
					client,
					effectiveStartupCancellationToken
				)
				.ConfigureAwait(false);

			if (startupSucceeded)
			{
				documentsToReopen = RecaptureReopenList(
					documentsToReopen,
					isReplayListPartial,
					observedConnectionGeneration,
					startedConnectionGeneration
				);

				startupSucceeded = await ReplayTrackedDocumentsAsync(documentsToReopen, effectiveStartupCancellationToken).ConfigureAwait(false);
			}

			return await SettleStartAsync(
					startupSucceeded,
					startedConnectionGeneration,
					startupException,
					isRestart,
					cancellationToken: effectiveStartupCancellationToken
				)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (_disposal.IsDisposed)
		{
			return false;
		}
		catch (OperationCanceledException)
		{
			// A waiter canceled at the lock, or while it joined a completed start, owns no attempt and leaves the state alone, so the
			// start it queued behind stays ready. An owner leaves the state alone as well once its own start completed.
			if (ownsAttempt && !IsStartReady(client))
				SetProviderState(LanguageServerFeatureProviderState.Unavailable, notifyCapabilitiesChanged: true);

			throw;
		}
		catch (Exception exception)
		{
			// An unexpected startup exception counts like a start that the client reports as not ready, so repeated failures
			// still reach the hard-failure latch instead of retrying forever; caller cancellation and disposal are handled above,
			// and a fault observed while disposing is not a startup failure.

			// A caller that owns no attempt, such as a joiner whose workspace watching restore faults, started nothing, so it
			// counts nothing.
			if (ownsAttempt && !_disposal.IsDisposed)
				RegisterFailedStartupAttempt(exception);

			throw;
		}
		finally
		{
			// The shared restart ends here, before the lock is released, so a caller that takes the lock next starts its own restart instead of
			// joining the one that finished.
			if (isSharedRestart)
			{
				lock (_sharedRestartGate)
					_sharedRestart = null;
			}

			if (startLockHeld)
				_startLock.Release();
		}
	}

	/// <summary>
	/// Ends the session if one runs, forgets the failures that stopped the provider, and starts the server again.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that can end the wait for the startup lock and for the restart, though not the stop or the start
	/// once the lock is held.
	/// </param>
	/// <returns><see langword="true"/> when the connection is ready; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The restart takes its turn with the starts through the startup lock, so it never ends the session
	/// of a start that is running. The restart budget and the count of failed starts are cleared inside the lock,
	/// so the start that follows is admitted and a failure of it is reported again. That start is a restart
	/// like any other, so the tracked documents are replayed on the new session and the restart is recorded
	/// against the budget.
	/// </para>
	/// <para>
	/// The provider is not restarted when it was disposed or has no client;
	/// it returns <see langword="false"/> then, as it does for a call that races disposal.
	/// </para>
	/// </remarks>
	internal async Task<bool> RestartServerAsync(CancellationToken cancellationToken)
	{
		if (_disposal.IsDisposed || _client is not { } client)
			return false;

		using var disposeAwareCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _disposal.Token);

		try
		{
			await _startLock.WaitAsync(disposeAwareCts.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (_disposal.IsDisposed && !cancellationToken.IsCancellationRequested)
		{
			return false;
		}

		Task<bool> restart;

		try
		{
			_restartBudget.Reset();
			_timeoutRestartBudget.Reset();

			_startupState.ResetStartupFailures();

			// The client ends a session that was marked unhealthy, which a start would end as well, and a ready one, which a
			// restart on request ends.

			// The caller's token ended only the wait for the lock: from here the stop and the start belong to the restart, so a
			// caller that is canceled midway leaves a started server and not a stopped one.
			await client.StopAsync(_disposal.Token).ConfigureAwait(false);

			_startupState.InvalidateStartupSucceeded();
			SetProviderState(LanguageServerFeatureProviderState.Unavailable, notifyCapabilitiesChanged: true);

			// The restart is created before the caller's cancellation is honored. It finds the client down, so it replays the tracked documents on
			// the new session, and it waits for the lock that the finally block releases.
			restart = StartOrJoinSharedRestartAsync(client);
		}
		catch (Exception exception) when (_disposal.IsDisposed && exception is OperationCanceledException or ObjectDisposedException)
		{
			return false;
		}
		finally
		{
			_startLock.Release();
		}

		return await WaitForSharedRestartAsync(restart, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Ensures the connection is running before an operation enters its per-document lane, containing the startup
	/// failure modes an operation cannot recover from.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns><see langword="true"/> when the connection is ready; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="OperationCanceledException">The caller's cancellation token was canceled.</exception>
	internal async Task<bool> TryEnsureStartedForOperationAsync(CancellationToken cancellationToken)
	{
		try
		{
			return await EnsureConnectionStartedAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException) when (_disposal.IsDisposed)
		{
			return false;
		}
		catch (OperationCanceledException)
		{
			// An unowned cancellation (neither the caller token nor disposal) is classified like the runner
			// classifies it: the documented fallback value instead of a leaked cancellation.
			return false;
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// A disposal race needs no unavailable transition, and TrySetState ignores one anyway.
			if (!_disposal.IsDisposed)
				MarkConnectionUnavailable();

			return false;
		}
	}

	/// <summary>
	/// Records a document locally while the client is down, unless a start or a pending replay owns
	/// the tracked records.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the commit ran; otherwise, <see langword="false"/> because a start holds
	/// the startup lock, the client is ready, the provider is starting, failed or closed, or a replay is pending.
	/// </returns>
	/// <remarks>
	/// The decision and the commit run under the startup lock, which a start holds from its replay
	/// snapshot to its completion, so a start can neither snapshot nor finish between them. The lock is only tried,
	/// because a start replays through the document lanes and an operation that waited on it would deadlock
	/// its own lane. A ready client is skipped because only a start that finds the client down takes a replay snapshot,
	/// so a commit made then would never be replayed and would leave the tracker claiming a copy that the live session
	/// never received.
	/// </remarks>
	internal bool TryCommitWhileUnavailable(Action commit)
	{
		// Observation seam (unset in production): fires between the caller's readiness read and its decision under the lock.
		_testHooks.LocalCommitObserver?.Invoke();

		if (!_startLock.Wait(0))
			return false;

		try
		{
			if (
				_disposal.IsDisposed
				|| _client is not { IsReady: false }
				|| State is LanguageServerFeatureProviderState.Starting or LanguageServerFeatureProviderState.Failed
				|| _pendingReopenDocuments is not null
			)
			{
				return false;
			}

			commit();

			return true;
		}
		finally
		{
			_startLock.Release();
		}
	}

	/// <summary>
	/// Attempts a provider-state transition and raises the capabilities-changed event when the state actually changed
	/// and the transition requested a notification.
	/// </summary>
	/// <param name="state">The requested provider state.</param>
	/// <param name="notifyCapabilitiesChanged">
	/// <see langword="true"/> to request a capabilities-changed notification when the state actually changed.
	/// </param>
	internal void SetProviderState(LanguageServerFeatureProviderState state, bool notifyCapabilitiesChanged = false)
	{
		if (_startupState.TrySetState(state, notifyCapabilitiesChanged))
			_events.RaiseCapabilitiesChanged();
	}

	/// <summary>
	/// Records that the connection became unavailable and moves the provider to the unavailable state.
	/// </summary>
	/// <remarks>
	/// The hard-failure latch is not downgraded: a connection fault observed after the provider reported a persistent
	/// startup failure must not report the provider as retrying again.
	/// </remarks>
	internal void MarkConnectionUnavailable()
	{
		_startupState.InvalidateStartupSucceeded();

		if (_startupState.State == LanguageServerFeatureProviderState.Failed)
			return;

		SetProviderState(LanguageServerFeatureProviderState.Unavailable, notifyCapabilitiesChanged: true);
	}

	/// <summary>
	/// Applies the client's connection-unavailable event, which carries the generation that went unavailable.
	/// </summary>
	/// <param name="connectionGeneration">The connection generation reported as unavailable.</param>
	/// <remarks>
	/// The client clears its current capability snapshot before it raises the event. The event is matched
	/// against the generation that most recently reached ready, not the reset snapshot.
	/// </remarks>
	internal void HandleClientConnectionUnavailable(long connectionGeneration)
	{
		if (_startupState.HandleClientConnectionUnavailable(connectionGeneration))
			SetProviderState(LanguageServerFeatureProviderState.Unavailable, notifyCapabilitiesChanged: true);
	}

	/// <summary>
	/// Marks one observed connection generation unhealthy, and moves the provider to the unavailable state
	/// when the client agrees.
	/// </summary>
	/// <param name="connectionGeneration">The connection generation whose forwarding failed.</param>
	/// <remarks>
	/// A fault the client raises while it is asked to mark the generation is logged and contained, because the caller
	/// is a workspace-watcher failure path that must not fail again.
	/// </remarks>
	internal void MarkConnectionUnhealthy(long connectionGeneration)
	{
		if (_client is null)
			return;

		try
		{
			if (_client.TryMarkConnectionUnhealthy(connectionGeneration))
				MarkConnectionUnavailable();
		}
		catch (Exception exception)
		{
			_logger.LogDebug(
				exception,
				"Failed to mark the {DisplayName} language server connection unhealthy after a workspace-watcher send failure.",
				_providerDisplayName
			);
		}
	}

	/// <summary>
	/// Reports a persistent startup failure when no language-server client was configured and enters the failed state.
	/// </summary>
	/// <remarks>
	/// Idempotent: the failure is logged and raised at most once.
	/// </remarks>
	internal void ReportClientUnavailableFailure()
	{
		if (_disposal.IsDisposed || _client is not null)
			return;

		SetProviderState(LanguageServerFeatureProviderState.Failed, notifyCapabilitiesChanged: true);

		_failureReporter.ReportClientUnavailableFailure();
	}

	/// <summary>
	/// Moves the provider to the failed state when the consecutive start failures reached
	/// <see cref="LanguageServerFeatureProviderOptions.MaxConsecutiveStartupFailures"/>.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the latch is set, so no start may run; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The failure count is the whole latch state: a failed start attempt
	/// raises it and only a successful start or <see cref="RestartServerAsync"/> resets it, so a provider that reached
	/// the threshold stays failed until one of them runs. A start reads the latch before it takes the startup lock,
	/// so a latched provider never queues, and again under the lock, because the start that a waiting caller queued
	/// behind may be the one that reached it.
	/// </remarks>
	private bool TryLatchHardFailure()
	{
		if (_startupState.ConsecutiveStartupFailures < _options.MaxConsecutiveStartupFailures && !HasEndedClient)
			return false;

		SetProviderState(LanguageServerFeatureProviderState.Failed);

		return true;
	}

	/// <summary>
	/// Determines whether the most recent start completed on the current connection generation and the client
	/// still holds that session.
	/// </summary>
	/// <remarks>
	/// This is the one statement of the readiness rule. The two flags are read one after the other and each changes
	/// on its own, so the answer is a snapshot that a concurrent transition can outdate whichever flag is read first;
	/// a caller that needs the answer to hold reads it under the startup lock.
	/// </remarks>
	private bool IsStartReady(ILanguageServerClient client) => _startupState.StartupSucceeded && client.IsReady;

	/// <summary>
	/// Restores workspace watching on a connection whose start already completed, and reports whether it did.
	/// </summary>
	/// <returns><see langword="true"/> when the connection was reused; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The fence is the provider's startup flag together with the client's readiness: a connection the provider
	/// invalidated is not reused although the client still reports ready, and a client that lost its session
	/// is not reused although the flag is set. Reuse takes no startup lock, changes no provider state and resets
	/// no timeout tracking, so a timeout recorded after the start still counts toward a restart.
	/// </remarks>
	private async Task<bool> TryReuseHealthyConnectionAsync(ILanguageServerClient client, CancellationToken cancellationToken)
	{
		if (!IsStartReady(client))
			return false;

		await WatchRestorer.RestoreWorkspaceWatchingAsync(cancellationToken).ConfigureAwait(false);

		return true;
	}

	/// <summary>
	/// Joins the start that completed while the caller waited for the startup lock, and reports whether it did.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the caller joined a completed start; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The caller chose to start before it queued, so it reads the state again under the lock.
	/// A start that completed in between is joined instead of repeated, because a repeat resets the timeout
	/// streak that requests recorded since. The join writes no provider state, because the completed start already left
	/// it ready and a caller writes the starting state only after this check.
	/// </remarks>
	private async Task<bool> TryJoinCompletedStartAsync(ILanguageServerClient client, CancellationToken cancellationToken)
	{
		if (!IsStartReady(client))
			return false;

		await WatchRestorer.RestoreWorkspaceWatchingAsync(cancellationToken).ConfigureAwait(false);

		return true;
	}

	/// <summary>
	/// Decides which tracked documents the start reopens and records them as pending, under the startup lock.
	/// </summary>
	/// <remarks>
	/// Only a start that finds the client down takes a restart snapshot here, which marks every tracked
	/// document closed locally; a start that finds the client ready reopens nothing its live session holds,
	/// until <see cref="RecaptureReopenList"/> takes a snapshot after the start replaced the session
	/// of a resumed list. The list is pending before the start runs, so a start interrupted after the client
	/// replaced the session leaves it for the next start. That start resumes it while the client is ready, as a partial
	/// list that holds only the documents the interrupted replay did not deliver. A pending list also makes
	/// <see cref="TryCommitWhileUnavailable"/> refuse a local commit.
	/// </remarks>
	private IReadOnlyList<MirroredDocumentSnapshot> PrepareReopen(ILanguageServerClient client, out bool isReplayListPartial)
	{
		IReadOnlyList<MirroredDocumentSnapshot> documentsToReopen = [];
		isReplayListPartial = false;

		if (!client.IsReady)
		{
			documentsToReopen = _documents.PrepareForRestart();

			// Track the replay so an interrupted reopen is resumed by a later start even when the client stayed
			// ready; the guarded reopen skips documents that were already reopened.
			_pendingReopenDocuments = documentsToReopen.Count > 0 ? documentsToReopen : null;

			if (_startupState.StartupSucceeded)
			{
				_logger.LogInformation(
					"{DisplayName} language server connection dropped for workspace '{Workspace}'; restarting and reopening {DocumentCount} tracked document(s).",
					_providerDisplayName,
					_workspaceRootFolderPathsDisplayText,
					documentsToReopen.Count
				);
			}
		}
		else if (_pendingReopenDocuments is { Count: > 0 } pendingReopenDocuments)
		{
			// The connection stayed ready after an interrupted restart replay (for example a replacement connection
			// that is already usable); resume the reopen instead of reporting a ready provider that silently
			// skipped tracked documents.
			documentsToReopen = pendingReopenDocuments;
			isReplayListPartial = true;

			_logger.LogInformation(
				"{DisplayName} language server connection for workspace '{Workspace}' is ready while {DocumentCount} tracked document(s) still need reopening; resuming the replay.",
				_providerDisplayName,
				_workspaceRootFolderPathsDisplayText,
				documentsToReopen.Count
			);
		}

		return documentsToReopen;
	}

	/// <summary>
	/// Ensures the client is started, and returns whether it is together with the connection generation of its session
	/// and the exception that ended a failed start.
	/// </summary>
	/// <remarks>
	/// A ready client returns at once on its current generation.
	/// The generation is read once, right after a successful call, and is zero otherwise. The settle fences
	/// against this value, so a session that is replaced after this read, during the replay for example,
	/// fails the start instead of being accepted. The exception is the one the client's result carries, or
	/// <see langword="null"/> for a start that succeeded or that disposal ended.
	/// </remarks>
	private static async Task<(bool Succeeded, long ConnectionGeneration, Exception? Exception)> EnsureClientStartedAsync(
		ILanguageServerClient client,
		CancellationToken cancellationToken
	)
	{
		LanguageServerStartupResult result = await client.EnsureStartedAsync(cancellationToken).ConfigureAwait(false);
		return (result.Succeeded, result.Succeeded ? client.ConnectionGeneration : 0, result.Exception);
	}

	/// <summary>
	/// Replaces a resumed partial list with a complete capture when the start replaced the session the list
	/// was captured for.
	/// </summary>
	/// <remarks>
	/// A partial list holds only the documents an interrupted replay did not deliver, because the session
	/// it was captured for holds the others. A concurrent invalidation between the readiness decision
	/// and the start can make the client replace that session, and replaying the partial list on the replacement
	/// would leave the delivered documents missing there, so the complete set is captured again. A complete list
	/// is never captured again, because its session is the one the start creates.
	/// </remarks>
	private IReadOnlyList<MirroredDocumentSnapshot> RecaptureReopenList(
		IReadOnlyList<MirroredDocumentSnapshot> documentsToReopen,
		bool isReplayListPartial,
		long observedConnectionGeneration,
		long startedConnectionGeneration
	)
	{
		if (!isReplayListPartial || startedConnectionGeneration == observedConnectionGeneration)
			return documentsToReopen;

		IReadOnlyList<MirroredDocumentSnapshot> completeDocuments = _documents.PrepareForRestart();
		_pendingReopenDocuments = completeDocuments.Count > 0 ? completeDocuments : null;

		_logger.LogInformation(
			"{DisplayName} language server connection for workspace '{Workspace}' was replaced while resuming a tracked-document replay; reopening {DocumentCount} tracked document(s) on the new session.",
			_providerDisplayName,
			_workspaceRootFolderPathsDisplayText,
			completeDocuments.Count
		);

		return completeDocuments;
	}

	/// <summary>
	/// Reopens the documents on the started session, records which of them remain pending,
	/// and reports whether none remain.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when no document remains to reopen; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// The pending list afterwards is exactly the unfinished remainder, or none when the replay finished
	/// or nothing was owed, so a later start resumes only the documents that still need a reopen. A replay that leaves
	/// documents fails the start, because the provider must not report ready while documents the server does not hold
	/// are still owed.
	/// </remarks>
	private async Task<bool> ReplayTrackedDocumentsAsync(
		IReadOnlyList<MirroredDocumentSnapshot> documentsToReopen,
		CancellationToken cancellationToken
	)
	{
		if (documentsToReopen.Count == 0)
		{
			_pendingReopenDocuments = null;
			return true;
		}

		IReadOnlyList<MirroredDocumentSnapshot>? unfinishedDocuments = await Reopener
			.ReopenTrackedDocumentsAsync(documentsToReopen, cancellationToken)
			.ConfigureAwait(false);

		_pendingReopenDocuments = unfinishedDocuments;

		if (unfinishedDocuments is null)
			return true;

		_logger.LogWarning(
			"Failed to replay {DocumentCount} tracked document(s) after {DisplayName} language server restart for workspace '{Workspace}'; the remaining documents are retried on the next start.",
			unfinishedDocuments.Count,
			_providerDisplayName,
			_workspaceRootFolderPathsDisplayText
		);

		return false;
	}

	/// <summary>
	/// Completes the start on the generation that the start returned, or counts the attempt as failed.
	/// </summary>
	/// <returns><see langword="true"/> when the start completed; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The completion fails when the client does not hold that generation or the generation
	/// was reported unavailable, so a session lost or replaced during the replay fails the start. A completed start
	/// resets the timeout tracking for its generation before it restores workspace watching. A failed start,
	/// including one whose replay left documents, counts toward
	/// <see cref="LanguageServerFeatureProviderOptions.MaxConsecutiveStartupFailures"/>.
	/// </remarks>
	private async Task<bool> SettleStartAsync(
		bool startupSucceeded,
		long startedConnectionGeneration,
		Exception? startupException,
		bool isRestart,
		CancellationToken cancellationToken
	)
	{
		startupSucceeded = startupSucceeded && TryCompleteSuccessfulStart(startedConnectionGeneration);

		if (startupSucceeded)
		{
			// A server that dies on its own spends the restart limit, and a start that replaces a session the provider ended
			// because its requests kept timing out spends the limit of the timeout restarts, so neither kind of restart can
			// repeat without end.

			// The request is taken at every completed start, so one that no restart consumed does not make a later crash count as
			// a timeout restart.
			bool endedByTimeouts = _timeouts.TryTakeRestartRequest();

			if (isRestart)
				(endedByTimeouts ? _timeoutRestartBudget : _restartBudget).RecordRestart();

			_timeouts.Reset(startedConnectionGeneration);
			await WatchRestorer.RestoreWorkspaceWatchingAsync(cancellationToken).ConfigureAwait(false);
		}
		else
		{
			// A failed tracked-document replay counts with the failed start attempts: the provider must not
			// report ready while documents the replay still owes are missing on the server. It carries no
			// exception, and a start that the client reported as failed carries the cause the client named.
			RegisterFailedStartupAttempt(startupException);
		}

		return startupSucceeded;
	}

	private bool TryCompleteSuccessfulStart(long connectionGeneration)
	{
		bool started = _startupState.TryCompleteSuccessfulStart(connectionGeneration, out LanguageServerFeatureProviderState previousState);

		if (started && previousState != LanguageServerFeatureProviderState.Ready && _startupState.State == LanguageServerFeatureProviderState.Ready)
			_events.RaiseCapabilitiesChanged();

		return started;
	}

	/// <summary>
	/// Enters the failed state because the server was restarted more often than the options allow, and reports it once.
	/// </summary>
	/// <param name="client">The client whose last session is ended.</param>
	/// <param name="restartsInWindow">The restarts inside the restart window.</param>
	/// <param name="endedByTimeouts">
	/// Whether the refused start would have replaced a session that the provider ended because its requests timed out.
	/// </param>
	/// <remarks>
	/// The refused start was the one that would have replaced the last session, which the client
	/// keeps until a start replaces it, so a server that hung would run on. The provider stops the client
	/// to end that session, and leaves the client usable for <see cref="RestartServerAsync"/>.
	/// </remarks>
	private async Task RegisterRestartLimitReachedAsync(ILanguageServerClient client, int restartsInWindow, bool endedByTimeouts)
	{
		SetProviderState(LanguageServerFeatureProviderState.Failed, notifyCapabilitiesChanged: true);

		// The refusal answers the request to end the session, so the restart on request that follows starts from a clean record.
		_timeouts.TryTakeRestartRequest();

		_failureReporter.ReportRestartLimitReached(restartsInWindow, endedByTimeouts);

		try
		{
			await client.StopAsync(_disposal.Token).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			_logger.LogWarning(
				exception,
				"Ending the last {DisplayName} language server session for workspace '{Workspace}' failed after the restart limit was reached.",
				_providerDisplayName,
				_workspaceRootFolderPathsDisplayText
			);
		}
	}

	/// <summary>
	/// Records one failed startup attempt: increments the consecutive-failure counter, transitions the provider state,
	/// and reports the failure.
	/// </summary>
	/// <remarks>
	/// The exception is the unexpected startup exception, or the cause that the client reported for a start that
	/// failed, or <see langword="null"/> when the start ended without one. A failed tracked-document replay is recorded
	/// here as well, without an exception, so a start that succeeds
	/// but cannot reopen the documents the replay still owes reaches the latch instead of reporting ready.
	/// Once the counter reaches <see cref="LanguageServerFeatureProviderOptions.MaxConsecutiveStartupFailures"/>,
	/// the provider enters <see cref="LanguageServerFeatureProviderState.Failed"/> and stops attempting to start
	/// until <see cref="RestartServerAsync"/> runs or it is recreated.
	/// </remarks>
	private void RegisterFailedStartupAttempt(Exception? exception = null)
	{
		int consecutiveStartupFailures = _startupState.RegisterStartupFailure();
		bool isPersistentFailure = consecutiveStartupFailures >= _options.MaxConsecutiveStartupFailures;

		SetProviderState(
			isPersistentFailure ? LanguageServerFeatureProviderState.Failed : LanguageServerFeatureProviderState.Unavailable,
			notifyCapabilitiesChanged: true
		);

		_failureReporter.ReportStartupFailure(exception, consecutiveStartupFailures, isPersistentFailure);
	}
}
