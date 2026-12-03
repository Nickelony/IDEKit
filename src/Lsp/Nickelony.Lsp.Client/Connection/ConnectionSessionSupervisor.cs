using StreamJsonRpc;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Detaches the connection session of <see cref="ILanguageServerClient"/> that fails and hands
/// it to the failed-session disposal.
/// </summary>
/// <remarks>
/// Exactly one session is active at a time:
/// the supervisor handles process exits and JSON-RPC disconnects, detaches the affected session, and queues its cleanup
/// so connection threads are never blocked by teardown. The session lifecycle and its rationale live
/// in the <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ClientInternals.md">client internals guide</see>.
/// </remarks>
internal sealed class ConnectionSessionSupervisor
{
	private readonly ConnectionState _connectionState;
	private readonly SessionTeardown _sessionTeardown;
	private readonly StandardErrorReader _standardErrorReader;
	private readonly FailedSessionDisposer _failedSessionDisposer;
	private readonly ILogger _logger;
	private readonly WorkspaceRoots _roots;
	private readonly ClientLifetime _lifetime;
	private readonly Action<long> _raiseConnectionUnavailable;

	/// <param name="context">The shared connection-collaborator context.</param>
	/// <param name="sessionTeardown">Disposes the active session.</param>
	/// <param name="standardErrorReader">Reports the recent standard error of a session that fails.</param>
	/// <param name="failedSessionDisposer">Disposes a detached failed session in the background.</param>
	internal ConnectionSessionSupervisor(
		ConnectionCollaboratorContext context,
		SessionTeardown sessionTeardown,
		StandardErrorReader standardErrorReader,
		FailedSessionDisposer failedSessionDisposer
	)
	{
		_connectionState = context.State;
		_sessionTeardown = sessionTeardown;
		_standardErrorReader = standardErrorReader;
		_failedSessionDisposer = failedSessionDisposer;
		_logger = context.Logger;
		_roots = context.Roots;
		_lifetime = context.Lifetime;
		_raiseConnectionUnavailable = context.RaiseConnectionUnavailable;
	}

	/// <summary>Detaches the active connection session, if any, and disposes it.</summary>
	/// <returns>A task that completes when the session is disposed.</returns>
	internal async Task DisposeActiveSessionAsync()
	{
		ConnectionSession? session = _connectionState.DetachActiveSession();

		if (session is not null)
			await _sessionTeardown.DisposeSessionAsync(session).ConfigureAwait(false);
	}

	/// <summary>
	/// Detaches the active connection session, announces its loss when it was ready, and disposes it.
	/// </summary>
	/// <returns>
	/// A task that completes when the session is disposed; a client without an active session completes at once.
	/// </returns>
	/// <remarks>
	/// The announcement comes before the teardown, as it does for a session that failed, so a host learns of the loss
	/// without waiting for the graceful shutdown.
	/// </remarks>
	internal async Task StopActiveSessionAsync()
	{
		if (_connectionState.ActiveSession is not { } session || !_connectionState.TryDetachSpecificActiveSession(session, out bool wasReady))
			return;

		if (wasReady)
			_raiseConnectionUnavailable(session.ConnectionGeneration);

		await _sessionTeardown.DisposeSessionAsync(session).ConfigureAwait(false);
	}

	/// <summary>Handles unexpected server process exit for one connection session.</summary>
	/// <param name="session">The session whose process exited.</param>
	internal void HandleProcessExited(ConnectionSession session)
	{
		// Read the exit code before the detached-session cleanup can dispose the process, and before the
		// session detach decides whether this exit belongs to the active connection.
		int? exitCode = session.ProcessExitCode;

		if (!_connectionState.TryDetachSpecificActiveSession(session, out bool wasReady))
		{
			// The session is not the active one: either it never became active, or a concurrent disconnect,
			// restart, or disposal already detached it. The startup path reports startup failures with standard-error
			// context, so keep this at debug level but preserve the exit code evidence.
			if (exitCode is not null && !_lifetime.IsDisposed)
			{
				_logger.LogDebug(
					"Language server process for connection generation {Generation} in workspace '{Workspace}' exited with code {ExitCode} while its connection session was not the active one (it never became active or was already detached).",
					session.ConnectionGeneration,
					_roots.WorkspaceRootFolderPathsDisplayText,
					exitCode.Value
				);
			}

			return;
		}

		if (wasReady)
			_raiseConnectionUnavailable(session.ConnectionGeneration);

		_failedSessionDisposer.DisposeInBackground(session, "process exit");

		if (!_lifetime.IsDisposed)
		{
			_logger.LogWarning(
				"Language server process for connection generation {Generation} in workspace '{Workspace}' exited unexpectedly{ExitCodeSuffix}; the host will recreate the session on the next startup attempt.",
				session.ConnectionGeneration,
				_roots.WorkspaceRootFolderPathsDisplayText,
				exitCode is not null ? $" with code {exitCode.Value}" : string.Empty
			);

			_standardErrorReader.LogRecentContext(session, "Unexpected process exit");
		}
	}

	/// <summary>Ends the session of a server whose standard error outgrew its line bound.</summary>
	/// <param name="session">The session whose standard-error line exceeded the bound.</param>
	/// <param name="exception">The failure, whose message names the bound.</param>
	internal void HandleServerOutputLimit(ConnectionSession session, ServerOutputLimitException exception)
	{
		session.RecordServerOutputFailure(exception);

		if (!_connectionState.TryDetachSpecificActiveSession(session, out bool wasReady))
		{
			_logger.LogDebug(
				exception,
				"Ignoring the output bound failure of stale language server connection generation {Generation}.",
				session.ConnectionGeneration
			);

			return;
		}

		if (wasReady)
			_raiseConnectionUnavailable(session.ConnectionGeneration);

		_failedSessionDisposer.DisposeInBackground(session, "output bound");

		if (!_lifetime.IsDisposed)
			LogServerOutputLimit(session, exception);
	}

	/// <summary>Handles the disconnection of the active session's JSON-RPC instance.</summary>
	/// <param name="session">The disconnected session.</param>
	/// <param name="eventArgs">The disconnect event arguments.</param>
	internal void HandleJsonRpcDisconnected(ConnectionSession session, JsonRpcDisconnectedEventArgs eventArgs)
	{
		if (!_connectionState.TryDetachSpecificActiveSession(session, out bool wasReady))
		{
			_logger.LogDebug(
				"Ignoring disconnect from stale language server connection generation {Generation}: {Description}",
				session.ConnectionGeneration,
				eventArgs.Description
			);

			return;
		}

		_failedSessionDisposer.DisposeInBackground(session, "JSON-RPC disconnect");

		if (_lifetime.IsDisposed)
		{
			_logger.LogDebug(
				"The JSON-RPC instance of language server connection generation {Generation} for workspace '{Workspace}' disconnected during client disposal: {Description}",
				session.ConnectionGeneration,
				_roots.WorkspaceRootFolderPathsDisplayText,
				eventArgs.Description
			);

			return;
		}

		// Local disposal of a still-active session is only reachable through the handler contract (every production
		// dispose path detaches first), but it is a deliberate state: report it as expected instead of as a loss.
		if (eventArgs.Reason == DisconnectedReason.LocallyDisposed)
		{
			_logger.LogInformation(
				"The JSON-RPC instance of language server connection generation {Generation} for workspace '{Workspace}' disconnected during expected local shutdown: {Description}",
				session.ConnectionGeneration,
				_roots.WorkspaceRootFolderPathsDisplayText,
				eventArgs.Description
			);

			return;
		}

		if (wasReady)
			_raiseConnectionUnavailable(session.ConnectionGeneration);

		Exception? exception = eventArgs.Exception;

		if (exception is ServerOutputLimitException limitException)
		{
			LogServerOutputLimit(session, limitException);
			return;
		}

		if (exception is not null)
		{
			_logger.LogWarning(
				exception,
				"The JSON-RPC instance of language server connection generation {Generation} for workspace '{Workspace}' disconnected unexpectedly (reason={Reason}); the host will recreate the session on the next startup attempt: {Description}",
				session.ConnectionGeneration,
				_roots.WorkspaceRootFolderPathsDisplayText,
				eventArgs.Reason,
				eventArgs.Description
			);

			_standardErrorReader.LogRecentContext(session, "Unexpected JSON-RPC disconnect");

			return;
		}

		_logger.LogWarning(
			"The JSON-RPC instance of language server connection generation {Generation} for workspace '{Workspace}' disconnected unexpectedly (reason={Reason}); the host will recreate the session on the next startup attempt: {Description}",
			session.ConnectionGeneration,
			_roots.WorkspaceRootFolderPathsDisplayText,
			eventArgs.Reason,
			eventArgs.Description
		);

		_standardErrorReader.LogRecentContext(session, "Unexpected JSON-RPC disconnect");
	}

	/// <summary>
	/// Logs the end of a session whose server exceeded a bound, with the message that names the bound.
	/// </summary>
	/// <param name="session">The ended session.</param>
	/// <param name="exception">The failure.</param>
	private void LogServerOutputLimit(ConnectionSession session, ServerOutputLimitException exception)
	{
		_logger.LogError(
			exception,
			"Language server connection generation {Generation} for workspace '{Workspace}' ended: {Failure} The host will recreate the session on the next startup attempt.",
			session.ConnectionGeneration,
			_roots.WorkspaceRootFolderPathsDisplayText,
			exception.Message
		);

		_standardErrorReader.LogRecentContext(session, "Server output bound");
	}
}
