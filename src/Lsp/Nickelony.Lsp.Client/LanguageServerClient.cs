using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Client;

/// <summary>Connects a host to the language-server session of one workspace.</summary>
/// <remarks>
/// The thread-safety, event, restart, and disposal contracts are defined by <see cref="ILanguageServerClient"/>.
/// </remarks>
public sealed partial class LanguageServerClient : ILanguageServerClient
{
	private readonly ILogger _logger;

	/// <summary>The collaborators of this client.</summary>
	internal ClientComposition Composition { get; }

	/// <inheritdoc/>
	public bool IsReady => Composition.State.IsReady;

	/// <inheritdoc/>
	public long ConnectionGeneration => Composition.State.ConnectionGeneration;

	/// <inheritdoc/>
	public NegotiatedServerCapabilities NegotiatedCapabilities => Composition.State.Capabilities;

	/// <inheritdoc/>
	public WorkspaceFoldersSnapshot WorkspaceFolders => Composition.Roots.Snapshot;

	/// <inheritdoc/>
	public event EventHandler<ConnectionUnavailableEventArgs>? ConnectionUnavailable;

	/// <inheritdoc/>
	public event EventHandler<WorkspaceFoldersChangedEventArgs>? WorkspaceFoldersChanged;

	/// <inheritdoc/>
	public event EventHandler<DiagnosticsPublishedEventArgs>? DiagnosticsPublished
	{
		add => Composition.Subscribers.AddDiagnosticsSubscriber(value);
		remove => Composition.Subscribers.RemoveDiagnosticsSubscriber(value);
	}

	/// <inheritdoc/>
	public event EventHandler? SemanticTokensRefreshRequested
	{
		add => Composition.Subscribers.AddSemanticTokensRefreshSubscriber(value);
		remove => Composition.Subscribers.RemoveSemanticTokensRefreshSubscriber(value);
	}

	/// <inheritdoc/>
	public event EventHandler? DiagnosticRefreshRequested
	{
		add => Composition.Subscribers.AddDiagnosticRefreshSubscriber(value);
		remove => Composition.Subscribers.RemoveDiagnosticRefreshSubscriber(value);
	}

	/// <inheritdoc/>
	public event EventHandler<ServerRefreshRequestedEventArgs>? ServerRefreshRequested
	{
		add => Composition.Subscribers.AddServerRefreshSubscriber(value);
		remove => Composition.Subscribers.RemoveServerRefreshSubscriber(value);
	}

	/// <inheritdoc/>
	public event EventHandler? NegotiatedCapabilitiesChanged
	{
		add => Composition.Subscribers.AddNegotiatedCapabilitiesChangedSubscriber(value);
		remove => Composition.Subscribers.RemoveNegotiatedCapabilitiesChangedSubscriber(value);
	}

	/// <inheritdoc/>
	public Task<LanguageServerStartupResult> EnsureStartedAsync(CancellationToken cancellationToken) =>
		Composition.Startup.EnsureStartedAsync(cancellationToken);

	/// <inheritdoc/>
	public Task StopAsync(CancellationToken cancellationToken) => Composition.Startup.StopAsync(cancellationToken);

	/// <summary>Marks one specific connection generation unhealthy only when it is still the active generation.</summary>
	/// <param name="connectionGeneration">
	/// The observed connection generation to invalidate, as reported by <see cref="ConnectionGeneration"/>.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the observed generation was still active and was marked unhealthy; otherwise, <see langword="false"/>.
	/// Connection generations start at <c>1</c>, so the pre-start generation <c>0</c> is never marked unhealthy.
	/// </returns>
	public bool TryMarkConnectionUnhealthy(long connectionGeneration)
	{
		// Generation 0 means that no connection exists yet, so there is nothing to invalidate.
		if (Composition.Lifetime.IsDisposed || connectionGeneration <= 0)
			return false;

		if (!Composition.State.TryMarkConnectionUnhealthy(connectionGeneration, out bool wasReady))
			return false;

		if (wasReady)
		{
			_logger.LogWarning(
				"Marked language server connection generation {Generation} unhealthy; the host will restart it before the next public request.",
				connectionGeneration
			);

			RaiseConnectionUnavailable(connectionGeneration);
		}
		else
		{
			_logger.LogDebug(
				"Marked language server connection generation {Generation} unhealthy before it published readiness; the generation stays invalidated so a late startup completion cannot republish it as ready.",
				connectionGeneration
			);
		}

		return true;
	}

	/// <inheritdoc/>
	public bool TryMarkConnectionUnresponsive(long connectionGeneration)
	{
		// The flag goes on first, so a restart that detaches the session right after the mark already finds it.
		if (Composition.State.ActiveSession is { } session && session.ConnectionGeneration == connectionGeneration)
		{
			session.MarkServerUnresponsive();

			// The restart that follows ends the session long before the wait bound of the report can pass, so the requests that wait are reported now.
			session.WireTraffic?.ReportWaitingRequests("the session was marked unresponsive");
		}

		return TryMarkConnectionUnhealthy(connectionGeneration);
	}

	/// <inheritdoc/>
	public Task<bool> AddWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken) =>
		ChangeWorkspaceFoldersAsync(directoryPath, static (roots, path) => roots.Add(path), cancellationToken);

	/// <inheritdoc/>
	public Task<bool> RemoveWorkspaceFolderAsync(string directoryPath, CancellationToken cancellationToken) =>
		ChangeWorkspaceFoldersAsync(directoryPath, static (roots, path) => roots.Remove(path), cancellationToken);

	/// <inheritdoc/>
	public async Task SetTraceAsync(TraceValue value, CancellationToken cancellationToken)
	{
		Composition.Lifetime.ThrowIfDisposed(DisposedAccessPolicy.Enforce);
		Composition.TraceLevel.Value = value;

		// The level is sent through the gate of the trace state, so the handshake of a session that starts meanwhile cannot send an older level after it.
		if (IsReady)
		{
			await Composition
				.TraceLevel.SendCurrentAsync(
					send: level => Composition.Sender.SendNotificationAsync(LspMethodNames.SetTrace, new SetTraceParams(level), cancellationToken),
					heldLevel: null,
					cancellationToken
				)
				.ConfigureAwait(false);
		}
	}

	/// <inheritdoc/>
	public async Task SendNotificationAsync(string method, object? parameters, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(method);
		await Composition.Sender.SendNotificationAsync(method, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public Task PushSettingsAsync(CancellationToken cancellationToken) => Composition.Sender.PushSettingsAsync(cancellationToken);

	/// <inheritdoc/>
	public async Task<TResult> SendRequestAsync<TResult>(string method, object parameters, CancellationToken cancellationToken)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(method);
		ArgumentNullException.ThrowIfNull(parameters);

		return await Composition.Sender.SendRequestAsync<TResult>(method, parameters, cancellationToken).ConfigureAwait(false);
	}

	/// <inheritdoc/>
	public IDisposable SubscribePartialResults<TResult>(string token, Action<TResult> handler)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(token);
		ArgumentNullException.ThrowIfNull(handler);

		Composition.Lifetime.ThrowIfDisposed(DisposedAccessPolicy.Enforce);

		return Composition.Subscribers.PartialResults.Subscribe(token, handler);
	}

	/// <summary>Applies one change of the workspace folders, raises the event for it and tells the server.</summary>
	/// <param name="directoryPath">The directory the change names.</param>
	/// <param name="apply">Applies the change to the roots and returns it, or <see langword="null"/> when it changes nothing.</param>
	/// <param name="cancellationToken">A token that can cancel the change.</param>
	/// <returns><see langword="true"/> when the roots changed; otherwise, <see langword="false"/>.</returns>
	private async Task<bool> ChangeWorkspaceFoldersAsync(
		string directoryPath,
		Func<WorkspaceRoots, string, WorkspaceFoldersChangedEventArgs?> apply,
		CancellationToken cancellationToken
	)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(directoryPath);

		Composition.Lifetime.ThrowIfDisposed(DisposedAccessPolicy.Enforce);

		WorkspaceRoots roots = Composition.Roots;

		await roots.ChangeGate.WaitAsync(cancellationToken).ConfigureAwait(false);

		try
		{
			if (apply(roots, directoryPath) is not { } change)
				return false;

			RaiseWorkspaceFoldersChanged(change);
			await NotifyWorkspaceFoldersChangedAsync(change, cancellationToken).ConfigureAwait(false);

			return true;
		}
		finally
		{
			roots.ChangeGate.Release();
		}
	}

	/// <summary>Sends <c>workspace/didChangeWorkspaceFolders</c> to a ready connection whose server asked for it.</summary>
	/// <param name="change">The change that applied.</param>
	/// <param name="cancellationToken">A token that can cancel waiting for local dispatch.</param>
	private async Task NotifyWorkspaceFoldersChangedAsync(WorkspaceFoldersChangedEventArgs change, CancellationToken cancellationToken)
	{
		if (!IsReady || !NegotiatedCapabilities.SupportsWorkspaceFolderChanges)
			return;

		(IReadOnlyList<WorkspaceFolder> added, IReadOnlyList<WorkspaceFolder> removed) = WorkspaceRoots.Difference(change.Previous, change.Snapshot);

		try
		{
			await Composition
				.Sender.SendNotificationAsync(
					LspMethodNames.DidChangeWorkspaceFolders,
					new DidChangeWorkspaceFoldersParams(new WorkspaceFoldersChangeEventPayload(added, removed)),
					cancellationToken
				)
				.ConfigureAwait(false);
		}
		catch (LanguageServerConnectionUnavailableException exception)
		{
			// The folders already changed, and the session that replaces this one is told them in its initialize request.
			_logger.LogDebug(exception, "The workspace folder change was not sent because the connection is unavailable; the next session carries it.");
		}
	}

	/// <summary>Notifies subscribers that the workspace folders changed.</summary>
	/// <param name="change">The change that applied.</param>
	private void RaiseWorkspaceFoldersChanged(WorkspaceFoldersChangedEventArgs change)
	{
		EventHandler<WorkspaceFoldersChangedEventArgs>? handlers = WorkspaceFoldersChanged;

		if (handlers is null)
			return;

		foreach (EventHandler<WorkspaceFoldersChangedEventArgs> handler in handlers.GetInvocationList().Cast<EventHandler<WorkspaceFoldersChangedEventArgs>>())
		{
			try
			{
				handler(this, change);
			}
			catch (Exception exception)
			{
				_logger.LogWarning(exception, "Language server workspace-folders subscriber threw; later subscribers will still be notified.");
			}
		}
	}

	/// <summary>Notifies subscribers that one active ready connection was lost.</summary>
	/// <param name="connectionGeneration">The generation that was lost.</param>
	private void RaiseConnectionUnavailable(long connectionGeneration)
	{
		if (Composition.Lifetime.IsDisposed)
			return;

		EventHandler<ConnectionUnavailableEventArgs>? handlers = ConnectionUnavailable;

		if (handlers is null)
			return;

		var eventArgs = new ConnectionUnavailableEventArgs(connectionGeneration);

		foreach (
			EventHandler<ConnectionUnavailableEventArgs> handler in handlers.GetInvocationList().Cast<EventHandler<ConnectionUnavailableEventArgs>>()
		)
		{
			if (Composition.Lifetime.IsDisposed)
				return;

			try
			{
				handler(this, eventArgs);
			}
			catch (Exception exception)
			{
				_logger.LogWarning(exception, "Language server connection-unavailable subscriber threw; later subscribers will still be notified.");
			}
		}
	}

	/// <param name="workspaceRootDirectoryPaths">
	/// The workspace root directories to host, or an empty list for a folderless session. The first entry is the primary
	/// root published as the initialize <c>rootUri</c>; every entry is advertised as a workspace folder in the caller's order. Entries may be nested;
	/// duplicates are rejected by comparing normalized paths under <see cref="LanguageServerClientOptions.DocumentIdentity"/>, which applies the case
	/// rule of the volume of each root.
	/// </param>
	/// <param name="transport">
	/// The transport that opens each connection, for example a <see cref="StdioLanguageServerTransport"/> that launches the server executable.
	/// </param>
	/// <param name="hooks">
	/// The delegates that receive the server messages the client does not surface by itself, or <see langword="null"/> for none.
	/// </param>
	/// <param name="options">The client configuration, or <see langword="null"/> for <see cref="LanguageServerClientOptions.Default"/>.</param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="workspaceRootDirectoryPaths"/> contains a <see langword="null"/>, empty, whitespace-only, relative, or duplicate entry.
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="workspaceRootDirectoryPaths"/> or <paramref name="transport"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="NotSupportedException">A workspace root directory path uses a path form the host cannot normalize.</exception>
	/// <exception cref="PathTooLongException">A workspace root directory path exceeds the host path-length limit.</exception>
	public LanguageServerClient(
		IReadOnlyList<string> workspaceRootDirectoryPaths,
		ILanguageServerTransport transport,
		LanguageServerClientHooks? hooks = null,
		LanguageServerClientOptions? options = null,
		ILogger? logger = null
	)
		: this(workspaceRootDirectoryPaths, transport, hooks, options, logger, testHooks: null, serverMessageGate: null) { }

	/// <inheritdoc cref="LanguageServerClient(IReadOnlyList{string}, ILanguageServerTransport, LanguageServerClientHooks?, LanguageServerClientOptions?, ILogger?)"/>
	internal LanguageServerClient(
		IReadOnlyList<string> workspaceRootDirectoryPaths,
		ILanguageServerTransport transport,
		LanguageServerClientHooks? hooks,
		LanguageServerClientOptions? options,
		ILogger? logger,
		LanguageServerClientTestHooks? testHooks = null,
		Func<long, bool>? serverMessageGate = null
	)
	{
		ArgumentNullException.ThrowIfNull(workspaceRootDirectoryPaths);
		ArgumentNullException.ThrowIfNull(transport);

		_logger = logger ?? NullLogger.Instance;

		LanguageServerClientOptions clientOptions = options ?? LanguageServerClientOptions.Default;

		Composition = new ClientComposition(
			owner: this,
			hooks: hooks ?? new LanguageServerClientHooks(),
			options: clientOptions,
			workspaceRoots: WorkspaceRoots.Create(workspaceRootDirectoryPaths, clientOptions.DocumentIdentity, clientOptions.WorkspaceFolderName),
			transport,
			testHooks: testHooks ?? LanguageServerClientTestHooks.None,
			serverMessageGate,
			TryMarkConnectionUnhealthy,
			RaiseConnectionUnavailable,
			logger: _logger
		);
	}
}
