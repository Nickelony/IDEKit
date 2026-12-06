namespace Nickelony.Lsp.Client;

/// <summary>
/// Sequences each startup attempt of one client from the transport's connect call to a ready session.
/// </summary>
/// <remarks>
/// <para>
/// The start gate serializes the attempts, and an attempt that finds the client ready returns
/// without touching the transport. An attempt that is canceled, interrupted by disposal, times out or fails disposes
/// the session it created and leaves the client not ready.
/// </para>
/// <para>
/// A caller that waits at the gate has no attempt, so cancellation or disposal ends its wait and leaves the session
/// to the attempt that holds the gate.
/// </para>
/// <para>
/// Each call returns the result of its own attempt: a caller that waited behind a start that succeeded gets
/// a ready result, a caller that waited behind a failed start makes its own attempt, and the failure a result carries
/// is never the failure of another caller's attempt.
/// </para>
/// </remarks>
internal sealed class StartupCoordinator
{
	// A lost connection closes a moment before its process reports the exit, so a startup that met one waits this long for the exit code.
	private static readonly TimeSpan s_exitCodeGracePeriod = TimeSpan.FromMilliseconds(500);

	private readonly ConnectionState _state;
	private readonly ILogger _logger;
	private readonly ClientLifetime _lifetime;
	private readonly WorkspaceRoots _roots;
	private readonly LanguageServerClientOptions _options;
	private readonly TimeProvider _timeProvider;
	private readonly ILanguageServerTransport _transport;
	private readonly SemaphoreSlim _startLock;
	private readonly LanguageServerClientTestHooks _testHooks;
	private readonly ServerMessageRouter _serverMessageRouter;
	private readonly ConnectionSessionFactory _sessionFactory;
	private readonly ConnectionSessionSupervisor _sessionSupervisor;
	private readonly SessionTeardown _sessionTeardown;
	private readonly StandardErrorReader _standardErrorReader;
	private readonly HandshakeRunner _handshake;

	/// <param name="context">
	/// The shared connection-collaborator context (state, logger, lifetime and workspace display text).
	/// </param>
	/// <param name="options">The client options, which supply the initialize timeout.</param>
	/// <param name="transport">The transport that opens the connection of each attempt.</param>
	/// <param name="startLock">The gate that serializes the startup attempts.</param>
	/// <param name="testHooks">The observers of the points after activation and before the initialize request.</param>
	/// <param name="serverMessageRouter">The router whose loops the first attempt starts.</param>
	/// <param name="sessionFactory">Creates, configures and starts the session.</param>
	/// <param name="sessionSupervisor">
	/// Handles the exit of a process that exited early, and disposes the active session.
	/// </param>
	/// <param name="sessionTeardown">Disposes a session that never became active.</param>
	/// <param name="standardErrorReader">Reports the recent standard error of a session that failed to start.</param>
	/// <param name="handshake">Completes the handshake of the activated session.</param>
	internal StartupCoordinator(
		ConnectionCollaboratorContext context,
		LanguageServerClientOptions options,
		ILanguageServerTransport transport,
		SemaphoreSlim startLock,
		LanguageServerClientTestHooks testHooks,
		ServerMessageRouter serverMessageRouter,
		ConnectionSessionFactory sessionFactory,
		ConnectionSessionSupervisor sessionSupervisor,
		SessionTeardown sessionTeardown,
		StandardErrorReader standardErrorReader,
		HandshakeRunner handshake
	)
	{
		_state = context.State;
		_logger = context.Logger;
		_lifetime = context.Lifetime;
		_roots = context.Roots;
		_options = options;
		_timeProvider = context.TimeProvider;
		_transport = transport;
		_startLock = startLock;
		_testHooks = testHooks;
		_serverMessageRouter = serverMessageRouter;
		_sessionFactory = sessionFactory;
		_sessionSupervisor = sessionSupervisor;
		_sessionTeardown = sessionTeardown;
		_standardErrorReader = standardErrorReader;
		_handshake = handshake;
	}

	/// <summary>
	/// Starts the connection session when the client is not ready, and reports whether the client is ready afterwards.
	/// </summary>
	/// <param name="cancellationToken">A token that can cancel the startup attempt.</param>
	/// <returns>The result of this call: ready, or not ready with the failure of the attempt this call ran.</returns>
	internal async Task<LanguageServerStartupResult> EnsureStartedAsync(CancellationToken cancellationToken)
	{
		_lifetime.ThrowIfDisposed(DisposedAccessPolicy.Enforce);

		if (_state.IsReady)
			return LanguageServerStartupResult.Ready;

		// Start the server-message dispatcher with the first startup attempt instead of from the constructor, so merely
		// constructing a client does not leave a background loop running until disposal.
		_serverMessageRouter.EnsureServerMessageDispatcherRunning();

		using var disposeAwareStartupCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);

		CancellationToken effectiveCancellationToken = disposeAwareStartupCts.Token;

		// A caller that waits here owns no attempt, so an interrupted wait leaves the active session to the attempt that
		// holds the gate. Disposal returns a result that is not ready because the teardown owns every session by then.
		try
		{
			await _startLock.WaitAsync(effectiveCancellationToken).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (_lifetime.Token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return LanguageServerStartupResult.NotReady;
		}
		catch (ObjectDisposedException) when (_lifetime.Token.IsCancellationRequested)
		{
			return LanguageServerStartupResult.NotReady;
		}

		// Everything from here on runs with the gate held, so the finally block releases it exactly once.
		ConnectionSession? startedSession = null;
		bool sessionActivated = false;
		CancellationTokenSource? initializeTimeout = null;

		try
		{
			// A disposal that began while this call waited for the gate leaves nothing to start, and the teardown owns every session
			// by then, so the call is not ready and reports no failure, as the waiter above does.
			if (_lifetime.IsDisposed)
				return LanguageServerStartupResult.NotReady;

			// A caller that waited behind a start that succeeded reports that session instead of replacing it.
			if (_state.IsReady)
				return LanguageServerStartupResult.Ready;

			ConnectionSession? previousSession = _state.DetachActiveSession();

			if (previousSession is not null)
			{
				_logger.LogInformation(
					"Restarting the language server connection by replacing generation {Generation}.",
					previousSession.ConnectionGeneration
				);

				await _sessionTeardown.DisposeSessionAsync(previousSession).ConfigureAwait(false);
			}

			ILanguageServerConnection connection =
				await _transport.ConnectAsync(new LanguageServerConnectRequest { Logger = _logger }, effectiveCancellationToken).ConfigureAwait(false)
				?? throw new InvalidOperationException("The language-server transport returned no connection for the startup attempt.");

			ConnectionSession session;

			try
			{
				session = _sessionFactory.Create(connection);
			}
			catch
			{
				// The session owns the connection; if it cannot be created, the opened connection has no owner and must
				// be disposed here or it leaks the process and the streams ConnectAsync opened.
				await connection.DisposeAsync().ConfigureAwait(false);
				throw;
			}

			startedSession = session;

			// Disposal can win the race after the entry checks and the startup gate wait and before the session is
			// activated. Without this re-check the session would become active after DisposeAsync returned and its
			// process would only be torn down once the canceled lifetime token aborted the handshake.
			if (_lifetime.IsDisposed || _lifetime.Token.IsCancellationRequested)
			{
				await _sessionTeardown.DisposeSessionAsync(session).ConfigureAwait(false);
				return LanguageServerStartupResult.NotReady;
			}

			_sessionFactory.AttachJsonRpc(session);
			_state.SetActiveSession(session);
			sessionActivated = true;

			// The transport started the process before this session subscribed to its exit event, so an exit during
			// startup can be missed. Surface it now that the session is active instead of leaving a dead server ready.
			if (session.HasProcessExited)
			{
				int? exitCode = session.ProcessExitCode;

				_sessionSupervisor.HandleProcessExited(session);
				await _sessionSupervisor.DisposeActiveSessionAsync().ConfigureAwait(false);

				return LanguageServerStartupResult.Failed(CreateStartupLoss(exitCode, cause: null));
			}

			_sessionFactory.StartListening(session);

			_logger.LogInformation(
				"Activated language server connection generation {Generation} for workspace '{Workspace}'; completing initialization handshake.",
				session.ConnectionGeneration,
				_roots.WorkspaceRootFolderPathsDisplayText
			);

			if (_testHooks.SessionActivated is not null)
				await _testHooks.SessionActivated(effectiveCancellationToken).ConfigureAwait(false);

			_serverMessageRouter.EnsureServerMessageAndDiagnosticsLoopsRunning();

			// The deadline source runs on the client's clock, and the linked source ends with it or with the caller's token.
			using var initializeDeadline = new CancellationTokenSource(_options.InitializeRequestTimeout, _timeProvider);

			var initializeTimeoutSource = CancellationTokenSource.CreateLinkedTokenSource(effectiveCancellationToken, initializeDeadline.Token);
			initializeTimeout = initializeTimeoutSource;

			if (_testHooks.BeforeInitializeRequest is not null)
				await _testHooks.BeforeInitializeRequest(initializeTimeoutSource.Token).ConfigureAwait(false);

			if (!await _handshake.RunAsync(session, initializeTimeoutSource.Token, effectiveCancellationToken).ConfigureAwait(false))
				return await FailInvalidatedHandshakeAsync(session).ConfigureAwait(false);

			return LanguageServerStartupResult.Ready;
		}
		catch (OperationCanceledException exception)
			when (sessionActivated && initializeTimeout is { IsCancellationRequested: true } && !effectiveCancellationToken.IsCancellationRequested)
		{
			_logger.LogWarning(
				"Language server connection generation {Generation} did not complete initialization within {TimeoutMs} ms for workspace '{Workspace}'; tearing down the session and leaving the client not ready.",
				startedSession?.ConnectionGeneration ?? 0,
				(int)_options.InitializeRequestTimeout.TotalMilliseconds,
				_roots.WorkspaceRootFolderPathsDisplayText
			);

			_standardErrorReader.LogRecentContext(startedSession, "Initialization timeout");

			await _sessionSupervisor.DisposeActiveSessionAsync().ConfigureAwait(false);

			return LanguageServerStartupResult.Failed(
				new TimeoutException($"The language server did not answer initialize within {_options.InitializeRequestTimeout}.", exception)
			);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			if (!sessionActivated && startedSession is not null)
				await _sessionTeardown.DisposeSessionAsync(startedSession).ConfigureAwait(false);

			await _sessionSupervisor.DisposeActiveSessionAsync().ConfigureAwait(false);
			throw;
		}
		catch (OperationCanceledException) when (_lifetime.IsDisposed)
		{
			if (!sessionActivated && startedSession is not null)
				await _sessionTeardown.DisposeSessionAsync(startedSession).ConfigureAwait(false);

			await _sessionSupervisor.DisposeActiveSessionAsync().ConfigureAwait(false);
			return LanguageServerStartupResult.NotReady;
		}
		catch (Exception exception)
		{
			_logger.LogWarning(
				exception,
				"Failed to start the language server (transport={Transport}, workspace='{Workspace}', generation={Generation}, stage='{Stage}').",
				_transport,
				_roots.WorkspaceRootFolderPathsDisplayText,
				startedSession?.ConnectionGeneration ?? 0,
				sessionActivated ? "initialization" : "startup"
			);

			_standardErrorReader.LogRecentContext(startedSession, sessionActivated ? "Initialization failure" : "Startup failure");

			return await FailStartupAsync(exception, startedSession, sessionActivated).ConfigureAwait(false);
		}
		finally
		{
			initializeTimeout?.Dispose();
			_startLock.Release();
		}
	}

	/// <summary>Ends the active session, taking its turn with the starts.</summary>
	/// <param name="cancellationToken">A token that can cancel the wait for the start gate.</param>
	/// <returns>A task that completes when the session is released.</returns>
	internal async Task StopAsync(CancellationToken cancellationToken)
	{
		_lifetime.ThrowIfDisposed(DisposedAccessPolicy.Enforce);

		using var disposeAwareCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetime.Token);

		// The gate keeps the call from ending the session of a start that is running. Disposal owns every session by then, so it ends the wait.
		try
		{
			await _startLock.WaitAsync(disposeAwareCts.Token).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (_lifetime.Token.IsCancellationRequested && !cancellationToken.IsCancellationRequested)
		{
			return;
		}
		catch (ObjectDisposedException) when (_lifetime.Token.IsCancellationRequested)
		{
			return;
		}

		try
		{
			await _sessionSupervisor.StopActiveSessionAsync().ConfigureAwait(false);
		}
		finally
		{
			_startLock.Release();
		}
	}

	// The session was invalidated while the handshake completed, which is a disposal, a bound the server exceeded, a lost connection or an
	// exited server. Only a lost connection waits for the exit code, and never under a disposal.
	private async Task<LanguageServerStartupResult> FailInvalidatedHandshakeAsync(ConnectionSession session)
	{
		ServerOutputLimitException? serverOutputFailure = session.ServerOutputFailure;
		bool disposalEnded = _lifetime.IsDisposed;

		int? exitCode =
			serverOutputFailure is null && !disposalEnded
				? await session.WaitForProcessExitCodeAsync(s_exitCodeGracePeriod).ConfigureAwait(false)
				: null;

		await _sessionSupervisor.DisposeActiveSessionAsync().ConfigureAwait(false);

		return disposalEnded
			? LanguageServerStartupResult.NotReady
			: LanguageServerStartupResult.Failed((Exception?)serverOutputFailure ?? CreateStartupLoss(exitCode, cause: null));
	}

	private async Task<LanguageServerStartupResult> FailStartupAsync(Exception exception, ConnectionSession? startedSession, bool sessionActivated)
	{
		// The exit code is read before the teardown disposes the process. A lost connection closes a moment before its process reports the
		// exit, so that case waits a short grace for the code, unless a bound the server exceeded or a disposal already explains the loss.
		bool connectionLost = startedSession is not null && ProtocolSender.IsConnectionOperationFailure(exception);
		bool disposalEnded = connectionLost && _lifetime.IsDisposed;

		int? exitCode = startedSession?.ProcessExitCode;

		if (startedSession is { ServerOutputFailure: null } && connectionLost && !disposalEnded && exitCode is null)
			exitCode = await startedSession.WaitForProcessExitCodeAsync(s_exitCodeGracePeriod).ConfigureAwait(false);

		if (!sessionActivated && startedSession is not null)
			await _sessionTeardown.DisposeSessionAsync(startedSession).ConfigureAwait(false);

		await _sessionSupervisor.DisposeActiveSessionAsync().ConfigureAwait(false);

		if (disposalEnded)
			return LanguageServerStartupResult.NotReady;

		// A server that exceeded a bound ended its own session, so the loss the handshake met is the symptom and the bound is the cause.
		// A connection that was lost reports the loss whether it came before or after the initialize request. A server's error answer
		// stays that answer even when the process exits afterwards.
		return LanguageServerStartupResult.Failed(
			startedSession?.ServerOutputFailure ?? (connectionLost ? CreateStartupLoss(exitCode, cause: exception) : exception)
		);
	}

	private static LanguageServerConnectionUnavailableException CreateStartupLoss(int? exitCode, Exception? cause)
	{
		string message = exitCode is { } code
			? $"The language server process exited with code {code} before startup completed."
			: "The language server connection was lost before startup completed.";

		return new LanguageServerConnectionUnavailableException(message, cause);
	}
}
