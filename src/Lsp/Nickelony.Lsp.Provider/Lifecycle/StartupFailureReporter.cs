namespace Nickelony.Lsp.Provider;

/// <summary>Reports startup failures to the host, once per persistence until the next successful start.</summary>
/// <remarks>
/// <para>
/// The first transient failure and the first persistent failure since the last successful start each reach the host,
/// through the claim of <see cref="StartupState"/>, and a successful start re-arms both.
/// </para>
/// <para>
/// Every report is raised, and the message of the profile only words it. The refusal after too many restarts has
/// a message of its own, which the profile can replace. Every failed attempt is also logged, a persistent failure
/// as an error and a transient one as a warning, whether or not the host hears of it again.
/// </para>
/// </remarks>
internal sealed class StartupFailureReporter
{
	private readonly StartupState _startupState;
	private readonly ProviderEvents _events;

	private readonly string _workspaceRootFolderPathsDisplayText;

	private readonly string _providerDisplayName;
	private readonly string _serverDisplayName;

	private readonly string _transientStartupFailureMessage;
	private readonly string _persistentStartupFailureMessage;
	private readonly string _clientUnavailableFailureMessage;
	private readonly string? _restartLimitReachedFailureMessage;

	private readonly LanguageServerFeatureProviderOptions _options;
	private readonly ILogger _logger;

	/// <param name="context">The collaborators and values the reporter is built from.</param>
	internal StartupFailureReporter(StartupFailureReporterContext context)
	{
		_startupState = context.StartupState;
		_events = context.Events;
		_workspaceRootFolderPathsDisplayText = context.WorkspaceRootFolderPathsDisplayText;
		_providerDisplayName = context.ProviderDisplayName;
		_serverDisplayName = context.ServerDisplayName;
		_transientStartupFailureMessage = context.TransientStartupFailureMessage;
		_persistentStartupFailureMessage = context.PersistentStartupFailureMessage;
		_clientUnavailableFailureMessage = context.ClientUnavailableFailureMessage;
		_restartLimitReachedFailureMessage = context.RestartLimitReachedFailureMessage;
		_options = context.Options;
		_logger = context.Logger;
	}

	/// <summary>
	/// Logs one failed startup attempt and reports it to the host unless that persistence was reported already.
	/// </summary>
	/// <param name="exception">
	/// The cause of the failed start: the exception the start raised, or the one the client reported for a start that failed,
	/// or <see langword="null"/> for a failure that came without one, such as a tracked-document replay that did not finish.
	/// </param>
	/// <param name="consecutiveStartupFailures">
	/// The number of consecutive failed startup attempts, this one included.
	/// </param>
	/// <param name="isPersistentFailure">Whether the failure is persistent for this provider instance.</param>
	internal void ReportStartupFailure(Exception? exception, int consecutiveStartupFailures, bool isPersistentFailure)
	{
		// Log a persistent failure as an error: the provider stops starting the server until it is restarted on request or recreated.
		if (isPersistentFailure)
		{
			_logger.LogError(
				exception,
				"{DisplayName} language server failed to start {Count} times consecutively for workspace '{Workspace}'; language features are now disabled until RestartServerAsync starts the server again or the provider is recreated.",
				_providerDisplayName,
				consecutiveStartupFailures,
				_workspaceRootFolderPathsDisplayText
			);
		}
		else
		{
			_logger.LogWarning(
				exception,
				"Failed to start the {DisplayName} language server for workspace '{Workspace}' (attempt {Attempt}/{Threshold}).",
				_providerDisplayName,
				_workspaceRootFolderPathsDisplayText,
				consecutiveStartupFailures,
				_options.MaxConsecutiveStartupFailures
			);
		}

		if (!_startupState.TryMarkStartupFailureReported(isPersistentFailure))
			return;

		string message = isPersistentFailure ? _persistentStartupFailureMessage : _transientStartupFailureMessage;

		_events.RaiseStartupFailed(
			new StartupFailure(code: ProviderFailureCodes.StartFailed, message, isPersistent: isPersistentFailure, exception)
			{
				ServerDisplayName = _serverDisplayName,
				LanguageDisplayName = _providerDisplayName,
				ConsecutiveFailures = consecutiveStartupFailures,
			}
		);
	}

	/// <summary>
	/// Logs the refusal to start a server that was restarted too often and reports it to the host once.
	/// </summary>
	/// <param name="restartsInWindow">The restarts inside the restart window.</param>
	/// <param name="becauseOfTimeouts">
	/// Whether the restarts were the provider's own, because the requests of the server kept timing out.
	/// </param>
	/// <remarks>
	/// The refusal is a persistent failure, so it shares the one persistent
	/// report with the failures of the start attempts. It reaches the host under its own failure code. Its message is the
	/// restart-limit message of the profile, or else the sentence of the provider, which names the restarts and the timeouts
	/// that caused them. The persistent message of the profile does not word it, because that message words a start
	/// that failed.
	/// </remarks>
	internal void ReportRestartLimitReached(int restartsInWindow, bool becauseOfTimeouts = false)
	{
		string cause = becauseOfTimeouts ? " because its requests timed out" : string.Empty;

		_logger.LogError(
			"{DisplayName} language server for workspace '{Workspace}' restarted {Count} times within {Window}{Cause}; the limit of {Limit} restarts is reached, so language features are disabled until the server is restarted with RestartServerAsync.",
			_providerDisplayName,
			_workspaceRootFolderPathsDisplayText,
			restartsInWindow,
			_options.ServerRestartWindow,
			cause,
			_options.MaxServerRestarts
		);

		if (!_startupState.TryMarkStartupFailureReported(isPersistentFailure: true))
			return;

		string message =
			_restartLimitReachedFailureMessage
			?? $"The {_providerDisplayName} language server was restarted{cause} more often than the limit of {_options.MaxServerRestarts} restarts within {_options.ServerRestartWindow} allows, so language features are disabled until the server is restarted.";

		_events.RaiseStartupFailed(
			new StartupFailure(ProviderFailureCodes.RestartLimitReached, message, isPersistent: true)
			{
				ServerDisplayName = _serverDisplayName,
				LanguageDisplayName = _providerDisplayName,
				ConsecutiveFailures = 0,
			}
		);
	}

	/// <summary>
	/// Logs the failure of a provider with no language-server client and reports it to the host once.
	/// </summary>
	/// <remarks>
	/// Idempotent: the failure is logged and raised at most once.
	/// </remarks>
	internal void ReportClientUnavailableFailure()
	{
		if (!_startupState.TryMarkStartupFailureReported(isPersistentFailure: true))
			return;

		_logger.LogError(
			"{DisplayName} language server is unavailable for workspace '{Workspace}'; language features are disabled until the provider is recreated.",
			_providerDisplayName,
			_workspaceRootFolderPathsDisplayText
		);

		_events.RaiseStartupFailed(
			new StartupFailure(ProviderFailureCodes.ClientUnavailable, _clientUnavailableFailureMessage, isPersistent: true)
			{
				ServerDisplayName = _serverDisplayName,
				LanguageDisplayName = _providerDisplayName,
			}
		);
	}
}
