using System.Text.Json;
using System.Text.Json.Nodes;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>
/// Runs the handshake that follows the activation of one connection session and publishes the readiness
/// of its generation.
/// </summary>
/// <remarks>
/// The steps are the refresh of the settings snapshot, the initialize request,
/// the capture of the negotiated capabilities, the initialized notification, the host's session-start notifications,
/// the settings push, the readiness publication and the trace level that the host set meanwhile.
/// Each publication is fenced on the connection generation, so a session that was invalidated while the handshake ran
/// is not reported as ready.
/// </remarks>
internal sealed class HandshakeRunner
{
	private readonly ConnectionState _state;
	private readonly ILogger _logger;
	private readonly WorkspaceRoots _roots;
	private readonly ProtocolSender _protocolSender;
	private readonly SettingsSnapshotCache _settingsCache;
	private readonly InitializeParamsBuilder _initializeParamsBuilder;
	private readonly SessionStartNotificationBuilder _sessionStartNotificationBuilder;
	private readonly ClientTraceState _traceLevel;

	/// <param name="context">
	/// The shared connection-collaborator context (state, logger and workspace display text).
	/// </param>
	/// <param name="protocolSender">Sends the handshake requests and notifications.</param>
	/// <param name="settingsCache">Supplies the settings snapshot that the handshake pushes.</param>
	/// <param name="initializeParamsBuilder">Builds the parameters of the initialize request.</param>
	/// <param name="sessionStartNotificationBuilder">
	/// Builds the notifications sent right after the initialized notification.
	/// </param>
	/// <param name="traceLevel">The trace level that the host can change while the session starts.</param>
	internal HandshakeRunner(
		ConnectionCollaboratorContext context,
		ProtocolSender protocolSender,
		SettingsSnapshotCache settingsCache,
		InitializeParamsBuilder initializeParamsBuilder,
		SessionStartNotificationBuilder sessionStartNotificationBuilder,
		ClientTraceState traceLevel
	)
	{
		_state = context.State;
		_logger = context.Logger;
		_roots = context.Roots;
		_protocolSender = protocolSender;
		_settingsCache = settingsCache;
		_initializeParamsBuilder = initializeParamsBuilder;
		_sessionStartNotificationBuilder = sessionStartNotificationBuilder;
		_traceLevel = traceLevel;
	}

	/// <summary>
	/// Completes the post-activation handshake sequence: settings refresh, initialize request, capability capture,
	/// initialized notification, session-start notifications, settings push, and readiness publication.
	/// </summary>
	/// <param name="session">The activated connection session.</param>
	/// <param name="initializeCancellationToken">
	/// A token that can cancel the initialize request; it is canceled when the configured timeout elapses or startup
	/// is canceled.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the remaining handshake notifications.</param>
	/// <returns>
	/// <see langword="true"/> when the session is ready after the handshake; otherwise, <see langword="false"/>.
	/// </returns>
	internal async Task<bool> RunAsync(ConnectionSession session, CancellationToken initializeCancellationToken, CancellationToken cancellationToken)
	{
		// The roots can change while the handshake runs, so the server is told what the request carried and learns the rest afterwards.
		WorkspaceFoldersSnapshot advertisedRoots = _roots.Snapshot;
		InitializeParams initializeParameters = _initializeParamsBuilder.Build(advertisedRoots);
		TraceValue initializedTraceLevel = initializeParameters.Trace ?? TraceValue.Off;

		// A server may pull its configuration as soon as it reads the initialized notification, before the settings push below, so the cache
		// already holds the settings of this start, and a change the host made while the server was down is not answered from the last session.
		_ = _settingsCache.RefreshFromProvider();

		InitializeResponse? initializeResponse = await SendInitializeAsync(session, initializeParameters, initializeCancellationToken)
			.ConfigureAwait(false);

		_state.CaptureServerCapabilitiesForGeneration(session.ConnectionGeneration, initializeResponse);

		await _protocolSender
			.SendNotificationCoreAsync(
				session,
				method: LspMethodNames.Initialized,
				parameters: new InitializedParams(),
				disposedAccess: DisposedAccessPolicy.Enforce,
				cancellationToken
			)
			.ConfigureAwait(false);

		IReadOnlyList<(string Method, JsonNode? Parameters)> sessionStartNotifications = _sessionStartNotificationBuilder.Build(cancellationToken);

		for (int i = 0; i < sessionStartNotifications.Count; i++)
		{
			(string method, JsonNode? parameters) = sessionStartNotifications[i];

			await _protocolSender
				.SendNotificationCoreAsync(session, method, parameters, disposedAccess: DisposedAccessPolicy.Enforce, cancellationToken)
				.ConfigureAwait(false);
		}

		JsonElement settingsPayload = _settingsCache.RefreshFromProvider();

		await _protocolSender
			.SendNotificationCoreAsync(
				session,
				method: LspMethodNames.DidChangeConfiguration,
				parameters: new DidChangeConfigurationParams(settingsPayload),
				disposedAccess: DisposedAccessPolicy.Enforce,
				cancellationToken
			)
			.ConfigureAwait(false);

		await MarkReadyAsync(session, advertisedRoots, cancellationToken).ConfigureAwait(false);

		// A level that the host set after the request took its trace member was kept and sent nowhere, because the session was not
		// ready. The session is ready now, so a later change sends itself, and the check comes after the readiness, so that no change
		// falls between the two.

		// The send goes through the gate of the trace state and reads the level inside it, so a level that the host sets and sends
		// meanwhile is not followed by the older level this check read.
		await _traceLevel
			.SendCurrentAsync(
				sendAsync: level =>
					_protocolSender.SendNotificationCoreAsync(
						session,
						method: LspMethodNames.SetTrace,
						parameters: new SetTraceParams(level),
						disposedAccess: DisposedAccessPolicy.Enforce,
						cancellationToken
					),

				heldLevel: initializedTraceLevel,
				cancellationToken
			)
			.ConfigureAwait(false);

		if (!_state.CanAcceptRequestResultForSession(session))
		{
			_logger.LogWarning(
				"Language server connection generation {Generation} for workspace '{Workspace}' was invalidated while initialization was completing; tearing down the session and leaving the client not ready.",
				session.ConnectionGeneration,
				_roots.WorkspaceRootFolderPathsDisplayText
			);

			return false;
		}

		_logger.LogInformation(
			"Language server connection generation {Generation} completed initialization and is ready.",
			session.ConnectionGeneration
		);

		return true;
	}

	/// <summary>Sends the initialize request and reports an error answer of the server, a <c>RequestCancelled</c> one included, as a rejection.</summary>
	/// <param name="session">The activated connection session.</param>
	/// <param name="initializeParameters">The parameters of the request.</param>
	/// <param name="cancellationToken">A token that can cancel the request.</param>
	/// <returns>The answer of the server.</returns>
	/// <exception cref="LanguageServerResponseErrorException">The server answered the request with a JSON-RPC error.</exception>
	private async Task<InitializeResponse?> SendInitializeAsync(
		ConnectionSession session,
		InitializeParams initializeParameters,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await _protocolSender
				.SendRequestCoreAsync<InitializeResponse>(
					session,
					method: LspMethodNames.Initialize,
					parameters: initializeParameters,
					disposedAccess: DisposedAccessPolicy.Enforce,
					cancellationToken
				)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
		{
			// StreamJsonRpc completes a RequestCancelled answer as a canceled task, though the token of the request was not canceled. The
			// answer is the rejection of the server, and the cancellation of the caller or the initialize bound has its own result.
			throw ProtocolSender.TranslateCanceledAnswer(exception);
		}
		catch (Exception exception) when (ProtocolSender.TranslateErrorAnswer(exception) is { } rejection)
		{
			// The session is not ready yet, so the rejection is the answer of the server to this start and is never a superseded result.
			throw rejection;
		}
	}

	/// <summary>
	/// Publishes readiness and tells the server of the folders that joined or left since the initialize request.
	/// </summary>
	/// <param name="session">The session that completed the handshake.</param>
	/// <param name="advertisedRoots">The roots the initialize request carried.</param>
	/// <param name="cancellationToken">A token that can cancel the notification.</param>
	/// <remarks>
	/// A folder change made while the session was not ready sent nothing, so this step sends it. It holds the change
	/// gate while it compares and publishes readiness, so a change either applied before the comparison
	/// and is sent here, or applies after readiness and sends its own notification, and the server never hears
	/// of a change twice.
	/// </remarks>
	private async Task MarkReadyAsync(ConnectionSession session, WorkspaceFoldersSnapshot advertisedRoots, CancellationToken cancellationToken)
	{
		await _roots.ChangeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			WorkspaceFoldersSnapshot current = _roots.Snapshot;

			if (current.Version != advertisedRoots.Version && _state.Capabilities.SupportsWorkspaceFolderChanges)
			{
				(IReadOnlyList<WorkspaceFolder> added, IReadOnlyList<WorkspaceFolder> removed) = WorkspaceRoots.Difference(advertisedRoots, current);

				if (added.Count > 0 || removed.Count > 0)
				{
					await _protocolSender
						.SendNotificationCoreAsync(
							session,
							method: LspMethodNames.DidChangeWorkspaceFolders,
							parameters: new DidChangeWorkspaceFoldersParams(new WorkspaceFoldersChangeEventPayload(added, removed)),
							disposedAccess: DisposedAccessPolicy.Enforce,
							cancellationToken
						)
						.ConfigureAwait(false);
				}
			}

			_state.MarkCapabilityReadyForGeneration(session.ConnectionGeneration);
		}
		finally
		{
			_roots.ChangeGate.Release();
		}
	}
}
