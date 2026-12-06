using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using Nickelony.Lsp.Protocol;
using StreamJsonRpc;

namespace Nickelony.Lsp.Client;

/// <summary>Answers the requests and notifications that the language server sends over JSON-RPC.</summary>
/// <remarks>
/// A synchronous host hook runs through <see cref="CallbackContainment"/>. An asynchronous hook keeps
/// its own catch blocks, because each maps a cancellation or a fault of the hook to the answer the server expects,
/// which the synchronous containment cannot return. The token of an asynchronous hook ends with the server's
/// cancellation of the request, the disposal of the client, and the end of the session that sent it, so a hook
/// that waits on the user never outlives its connection.
/// </remarks>
internal sealed class ClientRpcTarget
{
	// The answer for a hook that is unset or that throws.
	private static readonly ApplyWorkspaceEditResponse s_noWorkspaceEditsApplied = new(Applied: false, "The client applies no workspace edits.");

	private static readonly ApplyWorkspaceEditResponse s_connectionEndedBeforeEdit = new(
		Applied: false,
		"The connection that sent the edit ended before the edit was applied."
	);

	private readonly Func<long, bool> _canAcceptServerMessagesForGeneration;
	private readonly ServerMessageRouter _serverMessageRouter;
	private readonly SettingsSnapshotCache _settingsSnapshotCache;
	private readonly ILogger _logger;
	private readonly WorkspaceRoots _roots;
	private readonly LanguageServerClientHooks _hooks;

	private readonly CancellationToken _lifetimeToken;
	private readonly CancellationToken _sessionEnded;

	private readonly int? _maxLoggedTextCharacters;
	private readonly long _connectionGeneration;
	private readonly SemaphoreSlim _applyWorkspaceEditGate;
	private readonly ConnectionState _state;
	private readonly bool _honorDynamicRegistration;

	// The set that reads every server message; a work-done report is one, so it is read with this set, built once on first use.
	private readonly Lazy<JsonSerializerOptions> _messageOptions;

	/// <param name="context">
	/// The shared connection-collaborator context (the generation predicate, logger, workspace folders,
	/// and host hooks).
	/// </param>
	/// <param name="serverMessageRouter">
	/// Queues semantic-token and diagnostic refresh requests and diagnostics payloads.
	/// </param>
	/// <param name="settingsSnapshotCache">
	/// The cached settings snapshot that answers the configuration requests.
	/// </param>
	/// <param name="connectionGeneration">The connection generation associated with the RPC target.</param>
	/// <param name="sessionEnded">
	/// A token that is canceled when the session of the connection ends, which cancels the host hooks the target
	/// waits on.
	/// </param>
	internal ClientRpcTarget(
		ConnectionCollaboratorContext context,
		ServerMessageRouter serverMessageRouter,
		SettingsSnapshotCache settingsSnapshotCache,
		long connectionGeneration,
		CancellationToken sessionEnded = default
	)
	{
		_canAcceptServerMessagesForGeneration = context.CanAcceptServerMessagesForGeneration;
		_serverMessageRouter = serverMessageRouter;
		_settingsSnapshotCache = settingsSnapshotCache;
		_logger = context.Logger;
		_roots = context.Roots;
		_hooks = context.Hooks;
		_lifetimeToken = context.Lifetime.Token;
		_sessionEnded = sessionEnded;
		_maxLoggedTextCharacters = context.ServerOutput.MaxLoggedTextCharacters;
		_connectionGeneration = connectionGeneration;
		_applyWorkspaceEditGate = context.ApplyWorkspaceEditGate;
		_state = context.State;
		_honorDynamicRegistration = context.HonorDynamicRegistration;
		_messageOptions = new Lazy<JsonSerializerOptions>(() => LspSerialization.ForMessages(context.Logger));
	}

	/// <summary>Supplies configuration sections requested by the language server.</summary>
	/// <param name="parameters">The requested configuration sections.</param>
	/// <returns>The requested configuration elements.</returns>
	/// <remarks>
	/// The response is positional: the <c>workspace/configuration</c> result array
	/// must hold one entry per requested item, in the request's order. When the RPC target's connection generation
	/// does not accept server messages, the method still returns an array of <see langword="null"/> entries sized
	/// to the request rather than an empty array, so the server's positional read stays aligned. The cached settings
	/// snapshot is not consulted for a stale generation.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.Configuration, UseSingleObjectParameterDeserialization = true)]
	public JsonElement?[] WorkspaceConfiguration(WorkspaceConfigurationParams parameters)
	{
		if (!_canAcceptServerMessagesForGeneration(_connectionGeneration))
			return new JsonElement?[(parameters.Items ?? []).Length];

		return ConfigurationResponseBuilder.Build(parameters, settings: _settingsSnapshotCache, logger: _logger, describeSection: DescribeLoggedText);
	}

	/// <summary>Returns the workspace folders advertised to the language server.</summary>
	/// <returns>
	/// The current workspace folder array, or <see langword="null"/> for a session without workspace folders,
	/// as <c>initialize</c> states it.
	/// </returns>
	[JsonRpcMethod(LspMethodNames.WorkspaceFolders)]
	public WorkspaceFolder[]? WorkspaceFolders()
	{
		if (!_canAcceptServerMessagesForGeneration(_connectionGeneration))
			return [];

		return _roots.Folders.Count > 0 ? [.. _roots.Folders] : null;
	}

	/// <summary>Acknowledges a semantic tokens refresh request and notifies the owner.</summary>
	/// <returns>A completed task that resolves to <see langword="null"/>.</returns>
	[JsonRpcMethod(LspMethodNames.SemanticTokensRefresh)]
	public Task<object?> RefreshSemanticTokensAsync() => AcknowledgeRefreshAsync(ServerRefreshKind.SemanticTokens);

	/// <summary>Acknowledges a pull-diagnostics refresh request and notifies the owner.</summary>
	/// <returns>A completed task that resolves to <see langword="null"/>.</returns>
	[JsonRpcMethod(LspMethodNames.DiagnosticRefresh)]
	public Task<object?> RefreshDiagnosticsAsync() => AcknowledgeRefreshAsync(ServerRefreshKind.Diagnostics);

	/// <summary>Acknowledges an inlay hint refresh request and notifies the owner.</summary>
	/// <returns>A completed task that resolves to <see langword="null"/>.</returns>
	[JsonRpcMethod(LspMethodNames.InlayHintRefresh)]
	public Task<object?> RefreshInlayHintsAsync() => AcknowledgeRefreshAsync(ServerRefreshKind.InlayHints);

	/// <summary>Acknowledges a code lens refresh request and notifies the owner.</summary>
	/// <returns>A completed task that resolves to <see langword="null"/>.</returns>
	[JsonRpcMethod(LspMethodNames.CodeLensRefresh)]
	public Task<object?> RefreshCodeLensesAsync() => AcknowledgeRefreshAsync(ServerRefreshKind.CodeLenses);

	/// <summary>Acknowledges an inline value refresh request and notifies the owner.</summary>
	/// <returns>A completed task that resolves to <see langword="null"/>.</returns>
	[JsonRpcMethod(LspMethodNames.InlineValueRefresh)]
	public Task<object?> RefreshInlineValuesAsync() => AcknowledgeRefreshAsync(ServerRefreshKind.InlineValues);

	/// <summary>
	/// Records the capabilities the server registers dynamically, or ignores them when the client
	/// does not honor registration.
	/// </summary>
	/// <param name="parameters">The capability registration payload.</param>
	/// <returns><see langword="null"/>.</returns>
	/// <remarks>
	/// A client that honors registration merges
	/// each registration of a method in <see cref="HonoredDynamicCapability.All"/> into the negotiated capabilities,
	/// and queues the refresh that makes a new diagnostic source or token provider take effect.
	/// A registration without an identifier or method, one for a method the client does not honor,
	/// and every registration of a client that does not honor registration are ignored and logged at debug level.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.RegisterCapability, UseSingleObjectParameterDeserialization = true)]
	public object? RegisterCapability(CapabilityRegistrationParams parameters)
	{
		if (parameters.Registrations is not { Count: > 0 } registrations)
			return null;

		if (!_honorDynamicRegistration || !_canAcceptServerMessagesForGeneration(_connectionGeneration))
		{
			return LogIgnoredUnsupportedDynamicCapability(
				LspMethodNames.RegisterCapability,
				registrations,
				DescribeCapabilityRegistrations
			);
		}

		var accepted = new List<DynamicCapabilityDescriptor>();
		var ignored = new List<CapabilityRegistrationPayload>();

		foreach (CapabilityRegistrationPayload registration in registrations)
		{
			if (
				string.IsNullOrWhiteSpace(registration.Id)
				|| string.IsNullOrWhiteSpace(registration.Method)
				|| DynamicCapabilityMerger.FindHonored(registration.Method) is null
			)
			{
				ignored.Add(registration);
				continue;
			}

			accepted.Add(new DynamicCapabilityDescriptor(registration.Id, registration.Method, registration.RegisterOptions));
		}

		if (accepted.Count > 0 && _state.TryRegisterCapabilities(_connectionGeneration, accepted))
		{
			foreach (DynamicCapabilityDescriptor registration in accepted)
				QueueRefreshFor(registration.Method);

			_serverMessageRouter.QueueNegotiatedCapabilitiesChanged();
		}

		if (ignored.Count > 0)
			LogIgnoredUnsupportedDynamicCapability(LspMethodNames.RegisterCapability, [.. ignored], DescribeCapabilityRegistrations);

		return null;
	}

	/// <summary>
	/// Removes the capabilities the server unregisters, or ignores them when the client does not honor registration.
	/// </summary>
	/// <param name="parameters">The capability unregistration payload.</param>
	/// <returns><see langword="null"/>.</returns>
	/// <remarks>
	/// An identifier that no registration carries is ignored, so the answer never fails a server
	/// that unregisters twice.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.UnregisterCapability, UseSingleObjectParameterDeserialization = true)]
	public object? UnregisterCapability(CapabilityUnregistrationParams parameters)
	{
		if (parameters.Unregistrations is not { Count: > 0 } unregistrations)
			return null;

		if (!_honorDynamicRegistration || !_canAcceptServerMessagesForGeneration(_connectionGeneration))
		{
			return LogIgnoredUnsupportedDynamicCapability(
				LspMethodNames.UnregisterCapability,
				unregistrations,
				DescribeCapabilityUnregistrations
			);
		}

		var ids = new List<string>(unregistrations.Count);

		foreach (CapabilityUnregistrationPayload unregistration in unregistrations)
		{
			if (!string.IsNullOrWhiteSpace(unregistration.Id))
				ids.Add(unregistration.Id);
		}

		if (ids.Count > 0 && _state.TryUnregisterCapabilities(_connectionGeneration, ids))
			_serverMessageRouter.QueueNegotiatedCapabilitiesChanged();

		return null;
	}

	/// <summary>Queues the refresh that makes a newly registered source take effect.</summary>
	/// <param name="method">The method of the registration.</param>
	private void QueueRefreshFor(string method)
	{
		if (method == LspMethodNames.DocumentDiagnostic)
			_serverMessageRouter.QueueServerRefreshRequested(ServerRefreshKind.Diagnostics);
		else if (method == LspMethodNames.SemanticTokens)
			_serverMessageRouter.QueueServerRefreshRequested(ServerRefreshKind.SemanticTokens);
		else if (method == LspMethodNames.InlayHint)
			_serverMessageRouter.QueueServerRefreshRequested(ServerRefreshKind.InlayHints);
		else if (method == LspMethodNames.CodeLens)
			_serverMessageRouter.QueueServerRefreshRequested(ServerRefreshKind.CodeLenses);
		else if (method == LspMethodNames.InlineValue)
			_serverMessageRouter.QueueServerRefreshRequested(ServerRefreshKind.InlineValues);
	}

	private Task<object?> AcknowledgeRefreshAsync(ServerRefreshKind kind)
	{
		if (_canAcceptServerMessagesForGeneration(_connectionGeneration))
			_serverMessageRouter.QueueServerRefreshRequested(kind);

		return Task.FromResult<object?>(null);
	}

	/// <summary>
	/// Logs at debug level and ignores a dynamic capability request that this client does not support.
	/// </summary>
	/// <returns><see langword="null"/>.</returns>
	/// <remarks>
	/// The requested capability names are formatted only when the matching message is enabled, so the diagnostic string
	/// is not built for a host that does not log it.
	/// </remarks>
	private object? LogIgnoredUnsupportedDynamicCapability<TPayload>(
		string method,
		IReadOnlyList<TPayload> payloads,
		Func<IReadOnlyList<TPayload>, string> describeCapabilities
	)
	{
		if (!_canAcceptServerMessagesForGeneration(_connectionGeneration))
		{
			if (_logger.IsEnabled(LogLevel.Debug))
			{
				_logger.LogDebug(
					"Ignoring unsupported dynamic capability request '{Method}' from stale language server connection generation {Generation}. Requested capabilities: {Capabilities}",
					method,
					_connectionGeneration,
					LoggedServerText.Cut(describeCapabilities(payloads), _maxLoggedTextCharacters)
				);
			}

			return null;
		}

		if (_logger.IsEnabled(LogLevel.Debug))
		{
			_logger.LogDebug(
				"Ignoring unsupported dynamic capability request '{Method}' on connection generation {Generation} because the client advertises dynamicRegistration = false. Requested capabilities: {Capabilities}",
				method,
				_connectionGeneration,
				LoggedServerText.Cut(describeCapabilities(payloads), _maxLoggedTextCharacters)
			);
		}

		return null;
	}

	/// <summary>Formats one capability-registration payload list for diagnostic logging.</summary>
	/// <param name="registrations">The capability registrations to describe.</param>
	/// <returns>The comma-separated method list.</returns>
	private static string DescribeCapabilityRegistrations(IReadOnlyList<CapabilityRegistrationPayload> registrations)
	{
		return string.Join(
			", ",
			registrations.Select(static registration => string.IsNullOrWhiteSpace(registration.Method) ? "<unknown>" : registration.Method)
		);
	}

	/// <summary>Formats one capability-unregistration payload list for diagnostic logging.</summary>
	/// <param name="unregistrations">The capability unregistrations to describe.</param>
	/// <returns>The comma-separated method list.</returns>
	private static string DescribeCapabilityUnregistrations(IReadOnlyList<CapabilityUnregistrationPayload> unregistrations)
	{
		return string.Join(
			", ",
			unregistrations.Select(static unregistration => string.IsNullOrWhiteSpace(unregistration.Method) ? "<unknown>" : unregistration.Method)
		);
	}

	/// <summary>Acknowledges a work-done progress creation request.</summary>
	/// <param name="parameters">
	/// The protocol payload, whose token the later <c>$/progress</c> notifications repeat.
	/// </param>
	/// <returns><see langword="null"/>.</returns>
	/// <remarks>
	/// The reports reach the progress hook as notifications, so the acknowledgment keeps no state.
	/// A client without the hook logs the request as ignored.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.WorkDoneProgressCreate, UseSingleObjectParameterDeserialization = true)]
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The JSON-RPC binder fills this parameter with the request payload, so the signature must stay."
	)]
	public object? CreateWorkDoneProgress(JsonElement parameters)
	{
		if (_hooks.Progress is null)
			LogIgnoredUnsupportedServerMessage(LspMethodNames.WorkDoneProgressCreate, "this client has no progress hook");

		return null;
	}

	/// <summary>Queues diagnostics published by the language server.</summary>
	/// <param name="parameters">The diagnostics notification payload.</param>
	/// <remarks>
	/// A <see langword="null"/> payload is a defensive guard, because the tolerant message handler drops
	/// a frame whose <c>params</c> is neither an array nor an object before dispatch. A <see langword="null"/> payload
	/// and a malformed payload (see <see cref="PublishDiagnosticsParams.IsMalformed"/>) are dropped with a log
	/// instead of being queued, because consumers treat an empty diagnostics list as "clear this document"
	/// and a malformed payload must not clear the diagnostics already stored for the document.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.PublishDiagnostics, UseSingleObjectParameterDeserialization = true)]
	public void PublishDiagnostics(PublishDiagnosticsParams parameters)
	{
		if (parameters is null)
		{
			_logger.LogDebug(
				"Dropping a textDocument/publishDiagnostics notification with a null payload on connection generation {Generation}; stored diagnostics are left unchanged.",
				_connectionGeneration
			);

			return;
		}

		if (!_canAcceptServerMessagesForGeneration(_connectionGeneration))
			return;

		if (parameters.IsMalformed)
		{
			_logger.LogWarning(
				"Dropping malformed textDocument/publishDiagnostics notification for URI '{Uri}' on connection generation {Generation}; stored diagnostics are left unchanged.",
				LoggedServerText.Cut(parameters.Uri, _maxLoggedTextCharacters) ?? "<none>",
				_connectionGeneration
			);

			return;
		}

		_serverMessageRouter.QueueDiagnosticsPublished(_connectionGeneration, parameters);
	}

	/// <summary>Logs a non-modal server message through the host logger.</summary>
	/// <param name="parameters">The window message payload.</param>
	[JsonRpcMethod(LspMethodNames.LogMessage, UseSingleObjectParameterDeserialization = true)]
	public void LogMessage(WindowMessageParams parameters) => LogServerMessage(LspMethodNames.LogMessage, parameters);

	/// <summary>
	/// Hands a server trace message to the log-trace hook, or logs it through the host logger at debug level
	/// when the host set none.
	/// </summary>
	/// <param name="parameters">The trace message and its optional details.</param>
	/// <remarks>
	/// A message from a connection generation that does not accept server messages is dropped.
	/// A hook that throws is logged, and the message is then logged as it is without a hook.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.LogTrace, UseSingleObjectParameterDeserialization = true)]
	public void LogTrace(LogTraceParams parameters)
	{
		if (_hooks.LogTrace is not { } hook)
		{
			LogServerTrace(parameters);
			return;
		}

		if (!CanAcceptMessage(LspMethodNames.LogTrace))
			return;

		CallbackContainment.TryRun(
			() => hook(parameters),

			exception =>
			{
				LogHookFailure(LspMethodNames.LogTrace, exception);
				LogServerTrace(parameters);
			}
		);
	}

	/// <summary>
	/// Hands a server message to the show-message hook, or logs it through the host logger when the host set none.
	/// </summary>
	/// <param name="parameters">The window message payload.</param>
	/// <remarks>
	/// A message without text is not surfaced, and a message from a connection generation that does not accept server
	/// messages is dropped. A hook that throws is logged, and the message is then logged as it is without a hook.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.ShowMessage, UseSingleObjectParameterDeserialization = true)]
	public void ShowMessage(WindowMessageParams parameters)
	{
		if (_hooks.ShowMessage is not { } hook)
		{
			LogServerMessage(LspMethodNames.ShowMessage, parameters);
			return;
		}

		if (string.IsNullOrWhiteSpace(parameters.Message) || !CanAcceptMessage(LspMethodNames.ShowMessage))
			return;

		CallbackContainment.TryRun(
			() => hook(parameters),

			exception =>
			{
				LogHookFailure(LspMethodNames.ShowMessage, exception);
				LogServerMessage(LspMethodNames.ShowMessage, parameters);
			}
		);
	}

	/// <summary>
	/// Asks the host to choose one of the actions of a server message, or logs the message and answers
	/// <see langword="null"/> when the host set no hook.
	/// </summary>
	/// <param name="parameters">The message and its actions.</param>
	/// <param name="cancellationToken">
	/// A token that the server's cancellation of the request and the end of the session cancel.
	/// </param>
	/// <returns>
	/// The action the hook chose, or <see langword="null"/> in these cases:
	/// <list type="bullet">
	/// <item><description>The user chose none.</description></item>
	/// <item><description>The request has no message text, so the hook never sees it.</description></item>
	/// <item><description>The hook chose an action that the server did not offer.</description></item>
	/// <item>
	/// <description>
	/// The hook is unset or failed. A failed hook is logged, and the message is then logged as it is.
	/// </description>
	/// </item>
	/// <item><description>The request was canceled.</description></item>
	/// </list>
	/// </returns>
	[JsonRpcMethod(LspMethodNames.ShowMessageRequest, UseSingleObjectParameterDeserialization = true)]
	public async Task<MessageActionItemPayload?> ShowMessageRequestAsync(ShowMessageRequestParams parameters, CancellationToken cancellationToken)
	{
		if (_hooks.ShowMessageRequestAsync is not { } hookAsync)
		{
			LogServerMessage(LspMethodNames.ShowMessageRequest, new WindowMessageParams(parameters.Type, parameters.Message));
			return null;
		}

		if (!CanAcceptMessage(LspMethodNames.ShowMessageRequest))
			return null;

		if (string.IsNullOrWhiteSpace(parameters.Message))
		{
			_logger.LogDebug(
				"Ignoring the '{Method}' request without message text on connection generation {Generation}; answering that the user chose none.",
				LspMethodNames.ShowMessageRequest,
				_connectionGeneration
			);

			return null;
		}

		using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken, _sessionEnded);

		try
		{
			MessageActionItemPayload? chosen = await hookAsync(parameters, linked.Token).ConfigureAwait(false);

			if (chosen is not { } answer)
				return null;

			// The server accepts only one of the actions it offered, so an answer that names none of them is no choice.
			if (parameters.Actions?.Any(action => string.Equals(action.Title, answer.Title, StringComparison.Ordinal)) == true)
				return answer;

			_logger.LogWarning(
				"The host hook for '{Method}' chose '{Title}', which the server did not offer; answering that the user chose none.",
				LspMethodNames.ShowMessageRequest,
				answer.Title
			);

			return null;
		}
		catch (OperationCanceledException) when (linked.IsCancellationRequested)
		{
			return null;
		}
		catch (Exception exception)
		{
			LogHookFailure(LspMethodNames.ShowMessageRequest, exception);
			LogServerMessage(LspMethodNames.ShowMessageRequest, new WindowMessageParams(parameters.Type, parameters.Message));

			return null;
		}
	}

	/// <summary>
	/// Asks the host to apply an edit that the server sent, or answers that the client did not apply it when the host
	/// set no hook.
	/// </summary>
	/// <param name="parameters">The edit and its label.</param>
	/// <param name="cancellationToken">
	/// A token that the server's cancellation of the request and the end of the session cancel.
	/// </param>
	/// <returns>
	/// The answer of the hook; an answer that did not apply the edit, with a fixed reason, when the hook is unset,
	/// failed or was canceled.
	/// </returns>
	/// <remarks>
	/// Requests run one at a time in the order they arrive, because two edits applied at once can interleave
	/// on one document. A request that waits for the one before it is canceled with its token, and it checks
	/// that its connection is still current once it holds the gate, because the connection can end while it waits.
	/// A hook that throws is logged and answered as an unset hook is.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.ApplyEdit, UseSingleObjectParameterDeserialization = true)]
	public async Task<ApplyWorkspaceEditResponse> ApplyWorkspaceEditAsync(ApplyWorkspaceEditParams parameters, CancellationToken cancellationToken)
	{
		if (_hooks.ApplyWorkspaceEditAsync is not { } hookAsync)
			return s_noWorkspaceEditsApplied;

		if (!CanAcceptMessage(LspMethodNames.ApplyEdit))
			return s_connectionEndedBeforeEdit;

		using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken, _sessionEnded);

		try
		{
			await _applyWorkspaceEditGate.WaitAsync(linked.Token).ConfigureAwait(false);

			try
			{
				if (!CanAcceptMessage(LspMethodNames.ApplyEdit))
					return s_connectionEndedBeforeEdit;

				return await hookAsync(parameters, linked.Token).ConfigureAwait(false);
			}
			finally
			{
				_applyWorkspaceEditGate.Release();
			}
		}
		catch (OperationCanceledException) when (linked.IsCancellationRequested)
		{
			return new ApplyWorkspaceEditResponse(Applied: false, "The edit was canceled before it was applied.");
		}
		catch (Exception exception)
		{
			// The reason goes to the server, so it names no detail of the host's fault; the log keeps the exception.
			LogHookFailure(LspMethodNames.ApplyEdit, exception);
			return s_noWorkspaceEditsApplied;
		}
	}

	/// <summary>
	/// Hands a telemetry event to the telemetry hook, and logs it at debug level when the host set none.
	/// </summary>
	/// <param name="parameters">The protocol payload, any JSON value.</param>
	/// <remarks>
	/// A hook that throws is logged. A notification from a connection generation that does not accept server messages
	/// is dropped.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.TelemetryEvent, UseSingleObjectParameterDeserialization = true)]
	public void TelemetryEvent(JsonElement parameters)
	{
		if (_hooks.TelemetryEvent is not { } hook)
		{
			LogIgnoredUnsupportedServerMessage(LspMethodNames.TelemetryEvent, "this client has no telemetry hook");
			return;
		}

		if (!CanAcceptMessage(LspMethodNames.TelemetryEvent))
			return;

		try
		{
			hook(parameters);
		}
		catch (Exception exception)
		{
			LogHookFailure(LspMethodNames.TelemetryEvent, exception);
		}
	}

	/// <summary>Asks the host to show a document and answers whether it did.</summary>
	/// <param name="parameters">The protocol payload.</param>
	/// <param name="cancellationToken">
	/// A token that the server's cancellation of the request and the end of the session cancel.
	/// </param>
	/// <returns>
	/// The result, which reports no success for a request the host did not show, a request without a URI, a hook that
	/// threw, or a connection that ended.
	/// </returns>
	/// <remarks>
	/// The request runs without a gate, so a host shows each document on its own. A client without the hook advertises
	/// no <c>window.showDocument</c> support and answers the request as a failure when a server sends it anyway.
	/// A request without a URI is answered as a failure before the hook runs, as <see cref="ShowMessage"/> drops
	/// a message without text.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.ShowDocument, UseSingleObjectParameterDeserialization = true)]
	public async Task<ShowDocumentResponse> ShowDocumentAsync(ShowDocumentParams parameters, CancellationToken cancellationToken)
	{
		if (_hooks.ShowDocumentAsync is not { } hookAsync || !CanAcceptMessage(LspMethodNames.ShowDocument))
			return new ShowDocumentResponse(Success: false);

		if (string.IsNullOrWhiteSpace(parameters.Uri))
		{
			_logger.LogDebug(
				"Ignoring the '{Method}' request without a URI on connection generation {Generation}; answering that the document was not shown.",
				LspMethodNames.ShowDocument,
				_connectionGeneration
			);

			return new ShowDocumentResponse(Success: false);
		}

		using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _lifetimeToken, _sessionEnded);

		try
		{
			return new ShowDocumentResponse(await hookAsync(parameters, linked.Token).ConfigureAwait(false));
		}
		catch (OperationCanceledException) when (linked.IsCancellationRequested)
		{
			return new ShowDocumentResponse(Success: false);
		}
		catch (Exception exception)
		{
			LogHookFailure(LspMethodNames.ShowDocument, exception);
			return new ShowDocumentResponse(Success: false);
		}
	}

	/// <summary>
	/// Hands a work-done progress report to the progress hook, and ignores any other progress notification.
	/// </summary>
	/// <param name="parameters">The progress parameters: a token and the value the notification carries.</param>
	/// <remarks>
	/// A notification of a token that a host subscribed to is a partial result, which the connection
	/// delivered to the subscriber when it read the frame, so this method does nothing for it. Any other notification
	/// whose value is not a <c>begin</c>, <c>report</c> or <c>end</c> report is logged at debug level and not surfaced.
	/// A hook that throws is logged.
	/// </remarks>
	[JsonRpcMethod(LspMethodNames.Progress, UseSingleObjectParameterDeserialization = true)]
	public void Progress(JsonElement parameters)
	{
		if (
			JsonElementReader.TryGetProperty(parameters, "token", out JsonElement tokenElement)
			&& TolerantSystemTextJsonFormatter.ReadProgressToken(tokenElement) is { } token
			&& _serverMessageRouter.PartialResults.IsSubscribed(token)
		)
		{
			return;
		}

		if (_hooks.Progress is not { } hook)
		{
			LogIgnoredUnsupportedServerMessage(LspMethodNames.Progress, "this client has no progress hook");
			return;
		}

		if (!CanAcceptMessage(LspMethodNames.Progress))
			return;

		if (ReadWorkDone(parameters) is not { } workDone)
		{
			LogIgnoredUnsupportedServerMessage(LspMethodNames.Progress, "the notification carries no work-done progress report");
			return;
		}

		CallbackContainment.TryRun(() => hook(workDone), exception => LogHookFailure(LspMethodNames.Progress, exception));
	}

	private ProgressParams? ReadWorkDone(JsonElement parameters)
	{
		if (parameters.ValueKind != JsonValueKind.Object)
			return null;

		try
		{
			return parameters.Deserialize<ProgressParams>(_messageOptions.Value);
		}
		catch (JsonException)
		{
			return null;
		}
	}

	/// <summary>Ignores nonstandard hello notifications that some language servers emit during startup.</summary>
	/// <param name="parameters">The protocol payload ignored by the host.</param>
	[JsonRpcMethod(LspMethodNames.Hello, UseSingleObjectParameterDeserialization = true)]
	[SuppressMessage(
		"Style",
		"IDE0060:Remove unused parameter",
		Justification = "The JSON-RPC binder fills this parameter with the request payload, so the signature must stay."
	)]
	public void Hello(JsonElement parameters) =>
		LogIgnoredUnsupportedServerMessage(LspMethodNames.Hello, "this client does not surface nonstandard startup notifications");

	/// <summary>
	/// Reports whether the connection generation of this target still accepts server messages, and logs a drop at debug
	/// level when it does not.
	/// </summary>
	/// <param name="method">The method name of the message.</param>
	private bool CanAcceptMessage(string method)
	{
		if (_canAcceptServerMessagesForGeneration(_connectionGeneration))
			return true;

		_logger.LogDebug(
			"Dropping server message '{Method}' from stale language server connection generation {Generation}.",
			method,
			_connectionGeneration
		);

		return false;
	}

	/// <summary>Logs a host hook that threw, so its fault never reaches the connection that called it.</summary>
	/// <param name="method">The method name of the message the hook handled.</param>
	/// <param name="exception">The fault of the hook.</param>
	private void LogHookFailure(string method, Exception exception) =>
		_logger.LogWarning(exception, "The host hook for '{Method}' threw on connection generation {Generation}.", method, _connectionGeneration);

	/// <summary>Logs one unsupported server message without surfacing it to the host.</summary>
	/// <param name="method">The method name of the message.</param>
	/// <param name="reason">Why the message is ignored.</param>
	private void LogIgnoredUnsupportedServerMessage(string method, string reason)
	{
		if (!_canAcceptServerMessagesForGeneration(_connectionGeneration))
		{
			_logger.LogDebug(
				"Ignoring unsupported server message '{Method}' from stale language server connection generation {Generation}. Reason: {Reason}",
				method,
				_connectionGeneration,
				reason
			);

			return;
		}

		_logger.LogDebug(
			"Ignoring unsupported server message '{Method}' on connection generation {Generation}. Reason: {Reason}",
			method,
			_connectionGeneration,
			reason
		);
	}

	/// <summary>Cuts a text the server supplied to the length that one log line carries.</summary>
	/// <param name="text">The text to log.</param>
	/// <returns>The text, or its cut form with a note of the cut.</returns>
	private string? DescribeLoggedText(string text) => LoggedServerText.Cut(text, _maxLoggedTextCharacters);

	/// <summary>
	/// Logs a trace notification from the language server at debug level, with its details at trace level.
	/// </summary>
	/// <param name="parameters">The trace payload.</param>
	private void LogServerTrace(LogTraceParams parameters)
	{
		if (string.IsNullOrWhiteSpace(parameters.Message) || !CanAcceptMessage(LspMethodNames.LogTrace))
			return;

		_logger.LogDebug("[LS {Method}] {Message}", LspMethodNames.LogTrace, LoggedServerText.Cut(parameters.Message, _maxLoggedTextCharacters));

		if (!string.IsNullOrWhiteSpace(parameters.Verbose))
			_logger.LogTrace("[LS {Method}] {Verbose}", LspMethodNames.LogTrace, LoggedServerText.Cut(parameters.Verbose, _maxLoggedTextCharacters));
	}

	/// <summary>Logs a window message or log message notification from the language server.</summary>
	/// <param name="method">The originating method name.</param>
	/// <param name="parameters">The message payload.</param>
	private void LogServerMessage(string method, WindowMessageParams parameters)
	{
		string? messageText = parameters.Message;

		if (string.IsNullOrWhiteSpace(messageText))
			return;

		messageText = LoggedServerText.Cut(messageText, _maxLoggedTextCharacters);

		// A missing severity is a log message; an unknown numeric value falls through to the same case.
		MessageType messageType = parameters.Type ?? MessageType.Log;

		switch (messageType)
		{
			case MessageType.Error:
				_logger.LogError("[LS {Method}] {Message}", method, messageText);
				break;

			case MessageType.Warning:
				_logger.LogWarning("[LS {Method}] {Message}", method, messageText);
				break;

			case MessageType.Info:
				_logger.LogInformation("[LS {Method}] {Message}", method, messageText);
				break;

			case MessageType.Debug:
				_logger.LogTrace("[LS {Method}] {Message}", method, messageText);
				break;

			default:
				_logger.LogDebug("[LS {Method}] {Message}", method, messageText);
				break;
		}
	}
}
