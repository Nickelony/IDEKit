namespace Nickelony.Lsp.Provider;

/// <summary>Composes one language-server session's collaborators behind the aggregate provider contract.</summary>
/// <remarks>
/// <para>
/// A <see cref="LanguageServerProfile"/> carries what differs between languages, so one sealed class serves
/// every language.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// The provider creates and owns the <see cref="ILanguageServerClient"/> and disposes
/// it with itself; <see cref="Create"/> adopts a client that the host built.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see langword="null"/> or blank executable path means the language server is unavailable, and every request
/// returns its documented fallback value after the provider reports a persistent startup failure.
/// </description>
/// </item>
/// <item>
/// <description>
/// When the profile reports a changed file as a configuration file, the provider asks the client to push the settings.
/// </description>
/// </item>
/// <item>
/// <description>
/// A profile that supplies a diagnostic-mapping policy exposes diagnostics, and a profile without one exposes none.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="DiagnosticsChanged"/>
/// or <see cref="SemanticTokensChanged"/> event names its document by the URI the host
/// last opened or renamed it with, matched under <see cref="LanguageServerFeatureProviderOptions.IdentityPolicy"/>.
/// A document tracked only for a request or an update keeps the URI that call carried, so a host that compares URIs
/// finds its own document however the server spells the URI.
/// </description>
/// </item>
/// <item>
/// <description>
/// No profile delegate runs during construction; each runs lazily on the thread that triggers it, including connection,
/// watcher and scheduler threads.
/// </description>
/// </item>
/// <item>
/// <description>
/// Events are raised synchronously on the thread that reports the change, which can hold the framework's
/// internal startup lock, so subscribers return promptly and never wait synchronously on provider operations
/// from a handler.
/// </description>
/// </item>
/// <item>
/// <description>
/// Disposal is idempotent and closes callback admission before releasing provider-owned resources. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ConsumerIntegration.md">consumer integration guide</see>
/// describes the lifecycle, threading and disposal contract.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed partial class LanguageServerFeatureProvider : ILanguageServerFeatureProvider
{
	private readonly ILanguageServerClient? _client;

	/// <summary>
	/// Creates a provider that builds its own language-server client from the profile and the executable path.
	/// </summary>
	/// <param name="profile">The data and rules of the language this provider serves.</param>
	/// <param name="workspaceRootFolderPaths">
	/// The root folders of the current workspace, each watched for external changes; the first is the primary root.
	/// An empty list models a folderless provider: no root is watched, so the host discovers external changes itself.
	/// </param>
	/// <param name="serverExecutablePath">
	/// The language server executable path. A <see langword="null"/> or whitespace-only path leaves the language
	/// features unavailable.
	/// </param>
	/// <param name="hooks">
	/// The delegates that receive the messages the server sends besides the answers to requests,
	/// or <see langword="null"/> for none; they apply to the client that this constructor creates.
	/// </param>
	/// <param name="options">
	/// The provider tunables, or <see langword="null"/> for <see cref="LanguageServerFeatureProviderOptions.Default"/>.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <exception cref="ArgumentException">
	/// <paramref name="workspaceRootFolderPaths"/> contains a <see langword="null"/>, empty, whitespace-only, relative,
	/// or duplicate entry; or a watch specification of <paramref name="profile"/>
	/// has an invalid filter (<see langword="null"/>, empty, whitespace-only, <c>.</c> or <c>..</c>, rooted,
	/// or containing a directory separator).
	/// </exception>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="profile"/> or <paramref name="workspaceRootFolderPaths"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="PathTooLongException">
	/// A workspace root folder path exceeds the platform-specific maximum length.
	/// </exception>
	/// <exception cref="NotSupportedException">
	/// A workspace root folder path contains a colon that is not part of a volume identifier.
	/// </exception>
	/// <remarks>
	/// Entries may be nested, but a duplicate is rejected
	/// when <see cref="LanguageServerFeatureProviderOptions.IdentityPolicy"/> treats two normalized entries
	/// as one folder, by the case rule of the volume that holds them. Every entry must be a fully qualified local
	/// folder path.
	/// </remarks>
	public LanguageServerFeatureProvider(
		LanguageServerProfile profile,
		IReadOnlyList<string> workspaceRootFolderPaths,
		string? serverExecutablePath,
		LanguageServerFeatureProviderHooks? hooks = null,
		LanguageServerFeatureProviderOptions? options = null,
		ILogger? logger = null
	)
		: this(
			profile,
			workspaceRootFolderPaths,
			created: CreateClient(profile, workspaceRootFolderPaths, serverExecutablePath, hooks, providerOptions: options, logger),
			options,
			logger
		) { }

	/// <param name="profile">The data and rules of the language this provider serves.</param>
	/// <param name="workspaceRootFolderPaths">
	/// The workspace roots, in caller order; see the public constructor for the accepted entries.
	/// </param>
	/// <param name="created">
	/// The client that <see cref="CreateClient"/> built, with the specification and the hooks it was built
	/// from and the probe the hooks ask about tracked documents.
	/// </param>
	/// <param name="options">
	/// The provider tunables, or <see langword="null"/> for <see cref="LanguageServerFeatureProviderOptions.Default"/>.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	private LanguageServerFeatureProvider(
		LanguageServerProfile profile,
		IReadOnlyList<string> workspaceRootFolderPaths,
		CreatedClient created,
		LanguageServerFeatureProviderOptions? options,
		ILogger? logger
	)
		: this(profile, workspaceRootFolderPaths, client: created.Client, options, logger)
	{
		ClientSpecification = created.Specification;
		ClientHooks = created.Hooks;
		WorkDone = created.Progress ?? WorkDone;

		created.TrackedDocuments?.Attach(Composition.Documents);
	}

	/// <param name="profile">The data and rules of the language this provider serves.</param>
	/// <param name="workspaceRootFolderPaths">
	/// The workspace roots, in caller order; see the public constructor for the accepted entries.
	/// </param>
	/// <param name="client">
	/// The language-server client owned by this provider, or <see langword="null"/> when the language server
	/// is unavailable.
	/// </param>
	/// <param name="options">
	/// The provider tunables, or <see langword="null"/> for <see cref="LanguageServerFeatureProviderOptions.Default"/>.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <param name="workspaceFileWatcherFactory">
	/// The factory that replaces the workspace file watcher of every root, or <see langword="null"/> for the default.
	/// </param>
	/// <param name="workspaceSnapshotTrackerFactory">
	/// The factory that replaces the snapshot tracker of every root, or <see langword="null"/> for the default.
	/// </param>
	/// <param name="testHooks">The observers of the interleaving points, or <see langword="null"/> for none.</param>
	/// <param name="timeProvider">
	/// The time provider of the refresh debounce timers and the request retry waits,
	/// or <see langword="null"/> for the system provider.
	/// </param>
	/// <remarks>
	/// Ownership of <paramref name="client"/> transfers to the provider as the constructor's first action,
	/// so any construction failure - including argument validation - disposes the client as it unwinds and a failed
	/// construction never leaks or strands it.
	/// </remarks>
	internal LanguageServerFeatureProvider(
		LanguageServerProfile profile,
		IReadOnlyList<string> workspaceRootFolderPaths,
		ILanguageServerClient? client,
		LanguageServerFeatureProviderOptions? options = null,
		ILogger? logger = null,
		FileWatcherFactory? workspaceFileWatcherFactory = null,
		FileSnapshotTrackerFactory? workspaceSnapshotTrackerFactory = null,
		LanguageServerFeatureProviderTestHooks? testHooks = null,
		TimeProvider? timeProvider = null
	)
	{
		// Take ownership of the client before any validation runs: the caller handed the client to this
		// provider, so every failure below must dispose it rather than strand it (disposal is idempotent).
		_client = client;

		try
		{
			ArgumentNullException.ThrowIfNull(profile);

			ProviderDisplayName = profile.LanguageDisplayName;
			Logger = logger ?? NullLogger.Instance;
			TestHooks = testHooks ?? new LanguageServerFeatureProviderTestHooks();

			LanguageServerFeatureProviderOptions providerOptions = options ?? LanguageServerFeatureProviderOptions.Default;

			IReadOnlyList<string> normalizedWorkspaceRootFolderPaths = LocalPath.NormalizeRoots(
				workspaceRootFolderPaths,
				providerOptions.IdentityPolicy
			);

			// Validate the specification content here, not only in the tracker: the tracker is created lazily, so a
			// constructor argument contract must be enforced by the constructor that documents it.
			for (int i = 0; i < profile.WatchSpecifications.Count; i++)
				FileWatchSpecification.Validate(profile.WatchSpecifications[i], nameof(profile));

			Composition = new ProviderComposition(
				owner: this,
				client: _client,
				workspaceRootFolderPaths: normalizedWorkspaceRootFolderPaths,
				profile,
				options: providerOptions,
				TestHooks,
				workspaceFileWatcherFactory,
				workspaceSnapshotTrackerFactory,
				Logger,
				timeProvider
			);

			if (_client is not null)
			{
				_client.DiagnosticsPublished += Composition.DiagnosticsSource.HandlePublished;
				_client.NegotiatedCapabilitiesChanged += HandleNegotiatedCapabilitiesChanged;
				Composition.Events.CapabilitiesChanged += Composition.DiagnosticsSource.HandleCapabilitiesChanged;
				_client.ServerRefreshRequested += HandleServerRefreshRequested;
				_client.ConnectionUnavailable += HandleConnectionUnavailable;
			}
		}
		catch
		{
			// Ownership of the client passed to the provider when it was taken above; dispose it so a
			// construction failure cannot leak it (disposal is idempotent).
			_client?.Dispose();
			throw;
		}
	}

	/// <summary>Creates a provider that drives a client the host built itself instead of launching a server.</summary>
	/// <param name="profile">The data and rules of the language this provider serves.</param>
	/// <param name="workspaceRootFolderPaths">
	/// The workspace roots, in caller order; see the public constructor for the accepted entries.
	/// </param>
	/// <param name="client">The client the provider drives; ownership transfers to the provider.</param>
	/// <param name="options">
	/// The provider tunables, or <see langword="null"/> for <see cref="LanguageServerFeatureProviderOptions.Default"/>.
	/// </param>
	/// <param name="logger">The logger instance, or <see langword="null"/> for a no-op logger.</param>
	/// <returns>The provider.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="profile"/>, <paramref name="workspaceRootFolderPaths"/> or <paramref name="client"/>
	/// is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// The provider uses <paramref name="client"/> as supplied, so the launch settings,
	/// client capabilities and payload builders of <paramref name="profile"/> apply only to a client
	/// that the provider creates itself. The client is disposed with this provider, and with the constructor
	/// when construction fails after the transfer.
	/// The same holds for the <paramref name="options"/> that configure the client:
	/// <see cref="LanguageServerFeatureProviderOptions.Trace"/>, <see cref="LanguageServerFeatureProviderOptions.Locale"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.ClientInfo"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.GetWorkspaceFolderName"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.HonorDynamicRegistration"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.HangReport"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.InitializeRequestTimeout"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.ShutdownRequestTimeout"/>,
	/// <see cref="LanguageServerFeatureProviderOptions.DisposeWaitTimeout"/>
	/// and <see cref="LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits"/>
	/// reach only a client that the provider creates, and so do the document identity and the output bounds of the client,
	/// which a client that the host built itself takes from its own <see cref="LanguageServerClientOptions"/>. Every other
	/// member reaches the provider itself and applies to any client it drives, such as the request timeouts, the restart limits,
	/// the file watching, <see cref="LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics"/>
	/// and <see cref="LanguageServerFeatureProviderOptions.FileUriAuthority"/>.
	/// <see cref="LanguageServerFeatureProviderOptions.ApplyResourceOperations"/> decides how the provider plans an edit for any
	/// client, and advertises the file operations only to a client that the provider creates.
	/// </remarks>
	public static LanguageServerFeatureProvider Create(
		LanguageServerProfile profile,
		IReadOnlyList<string> workspaceRootFolderPaths,
		ILanguageServerClient client,
		LanguageServerFeatureProviderOptions? options = null,
		ILogger? logger = null
	)
	{
		ArgumentNullException.ThrowIfNull(client);
		return new(profile, workspaceRootFolderPaths, client, options, logger);
	}

	/// <inheritdoc/>
	public bool IsAvailable => Composition.Lifecycle.State == LanguageServerFeatureProviderState.Ready && Composition.Lifecycle.IsConnectionReady;

	/// <summary>The provider's lifecycle state.</summary>
	/// <remarks>
	/// <see cref="IsAvailable"/> is the readiness decision a host takes; a test reads the state to observe
	/// the provider's own transitions.
	/// </remarks>
	internal LanguageServerFeatureProviderState State => Composition.Lifecycle.State;

	/// <inheritdoc/>
	/// <remarks>
	/// The snapshot is <see cref="LanguageServerFeatureProviderCapabilities.None"/> while the provider
	/// is not available. The read goes through <see cref="IsAvailable"/>, which takes the startup-state lock,
	/// rather than a cached snapshot, because a cache would widen the window in which the startup-succeeded
	/// flag is invalidated before the provider-state transition runs and serve a stale advertisement.
	/// The client's negotiated capabilities are one atomic read, so the flags of one snapshot never mix two
	/// connection generations.
	/// </remarks>
	public LanguageServerFeatureProviderCapabilities Capabilities
	{
		get
		{
			if (!IsAvailable || _client is not { } client)
				return LanguageServerFeatureProviderCapabilities.None;

			NegotiatedServerCapabilities negotiated = client.NegotiatedCapabilities;

			return new LanguageServerFeatureProviderCapabilities
			{
				SupportsHover = negotiated.SupportsHover,
				SupportsDefinition = negotiated.SupportsDefinition,
				SupportsTypeDefinition = negotiated.SupportsTypeDefinition,
				SupportsDeclaration = negotiated.SupportsDeclaration,
				SupportsImplementation = negotiated.SupportsImplementation,
				SupportsSignatureHelp = negotiated.SupportsSignatureHelp,
				SupportsReferences = negotiated.SupportsReferences,
				SupportsDocumentHighlights = negotiated.SupportsDocumentHighlights,
				SupportsSelectionRanges = negotiated.SupportsSelectionRanges,
				SupportsDocumentLinks = negotiated.SupportsDocumentLinks,
				SupportsInlayHints = negotiated.SupportsInlayHints,
				SupportsInlineCompletions = negotiated.SupportsInlineCompletions,
				SupportsCodeLenses = negotiated.SupportsCodeLenses,
				SupportsDocumentColors = negotiated.SupportsDocumentColors,
				SupportsLinkedEditing = negotiated.SupportsLinkedEditing,
				SupportsInlineValues = negotiated.SupportsInlineValues,
				SupportsCallHierarchy = negotiated.SupportsCallHierarchy,
				SupportsTypeHierarchy = negotiated.SupportsTypeHierarchy,
				SupportsRename = negotiated.SupportsRename,
				SupportsPrepareRename = negotiated.SupportsPrepareRename,
				SupportsCompletion = negotiated.SupportsCompletion,
				SupportsCodeActions = negotiated.SupportsCodeActions,
				SupportsDocumentSymbols = negotiated.SupportsDocumentSymbols,
				SupportsWorkspaceSymbols = negotiated.SupportsWorkspaceSymbols,
				SupportsFormatting = negotiated.SupportsFormatting,
				SupportsRangeFormatting = negotiated.SupportsRangeFormatting,
				SupportsOnTypeFormatting = negotiated.SupportsOnTypeFormatting,
				SupportsFoldingRanges = negotiated.SupportsFoldingRanges,
				SupportsSemanticTokensFull = negotiated.SupportsSemanticTokensFull,
				SupportsSemanticTokensRange = negotiated.SupportsSemanticTokensRange,
				CompletionTriggerCharacters = negotiated.CompletionTriggerCharacters,
				OnTypeFormattingTriggerCharacters = negotiated.OnTypeFormattingTriggerCharacters,
				SignatureHelpTriggerCharacters = negotiated.SignatureHelpTriggerCharacters,
				SignatureHelpRetriggerCharacters = negotiated.SignatureHelpRetriggerCharacters,
			};
		}
	}

	/// <inheritdoc/>
	public event EventHandler? CapabilitiesChanged
	{
		add => Composition.Events.CapabilitiesChanged += value;
		remove => Composition.Events.CapabilitiesChanged -= value;
	}

	/// <inheritdoc/>
	public event EventHandler<StartupFailedEventArgs>? StartupFailed
	{
		add => Composition.Events.StartupFailed += value;
		remove => Composition.Events.StartupFailed -= value;
	}

	/// <inheritdoc/>
	public event EventHandler<WorkspaceFileWatchFailedEventArgs>? WorkspaceFileWatchFailed
	{
		add => Composition.Events.WorkspaceFileWatchFailed += value;
		remove => Composition.Events.WorkspaceFileWatchFailed -= value;
	}

	/// <summary>
	/// Changes the trace level of the language server, which reports its trace messages
	/// to <see cref="LanguageServerFeatureProviderHooks.LogTrace"/>.
	/// </summary>
	/// <param name="level">The level the server reports at.</param>
	/// <param name="cancellationToken">A token that can cancel the trace level change.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="level"/> is not a defined <see cref="ServerTraceMode"/>.
	/// </exception>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	/// <remarks>
	/// A server that is not running keeps the level for its next start, which sends it in <c>initialize</c>,
	/// and a restart starts its new session with the level set last. A provider that has no server, or was disposed,
	/// ignores the call, and so does one whose connection fails under the call, because the client keeps the level
	/// for the next session, or whose session the provider ended after the restart limit.
	/// </remarks>
	public Task SetTraceAsync(ServerTraceMode level, CancellationToken cancellationToken = default)
	{
		Protocol.TraceValue value = ServerTraceModeConversion.ToProtocol(level);
		return IsClientEnded || _client is not { } client ? Task.CompletedTask : SetTraceCoreAsync(client, value, cancellationToken);
	}

	/// <summary>
	/// Restarts the language server on request, also when the provider stopped starting it after repeated failures.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that can end the wait for the restart, though not the restart itself once the session has ended.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the server is ready afterwards; otherwise, <see langword="false"/>.
	/// </returns>
	/// <exception cref="OperationCanceledException">
	/// <paramref name="cancellationToken"/> is canceled before the call completes.
	/// </exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The call ends the running session, clears the restart budget and the count of failed starts that had put
	/// the provider in its <see cref="LanguageServerFeatureProviderState.Failed"/> state, and starts the server again.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The documents the provider tracks are opened on the new session, and a failure of the new start is reported
	/// to <see cref="StartupFailed"/> again.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A host offers this as a restart command after it learned of a persistent <see cref="StartupFailure"/>
	/// from the server, without recreating the provider.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The call takes its turn with the other starts. A canceled token ends the wait for that turn
	/// before the session ends.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// After that, neither the stop nor the start takes the token: the restart is shared work that replays the tracked
	/// documents for every caller, so a canceled token makes the call throw while the restart goes on and leaves
	/// a started server.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A call that races disposal returns <see langword="false"/>. Requests in flight on the ended session fail
	/// like those of a server that exited.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A provider that has no server, because its executable path was blank,
	/// or that was disposed returns <see langword="false"/>, and only a new provider with a valid path recovers
	/// the first one.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public Task<bool> RestartServerAsync(CancellationToken cancellationToken = default) =>
		Composition.Lifecycle.RestartServerAsync(cancellationToken);

	private async Task SetTraceCoreAsync(ILanguageServerClient client, Protocol.TraceValue value, CancellationToken cancellationToken)
	{
		try
		{
			await client.SetTraceAsync(value, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is LanguageServerConnectionUnavailableException or ObjectDisposedException)
		{
			Logger.LogDebug(
				exception,
				"{DisplayName} did not send the trace level to the language server because its connection is gone; the client keeps the level for the next session.",
				ProviderDisplayName
			);
		}
	}

	/// <summary>
	/// The observers of the interleaving points in the provider's startup path and the signals it announces.
	/// </summary>
	internal LanguageServerFeatureProviderTestHooks TestHooks { get; }

	/// <summary>
	/// The collaborators of this session, for tests that read tracked state or drive one collaborator directly.
	/// </summary>
	internal ProviderComposition Composition { get; }

	/// <summary>
	/// The specification of the client that the public constructor created,
	/// or <see langword="null"/> when it created none.
	/// </summary>
	/// <remarks>
	/// A test reads what the constructor handed the client; the provider never reads it.
	/// </remarks>
	internal ClientSpecification? ClientSpecification { get; }

	/// <summary>
	/// The hooks of the client that the public constructor created, or <see langword="null"/> when it created none.
	/// </summary>
	/// <remarks>
	/// A test calls a hook as the client does when the server sends the message; the provider never reads it.
	/// </remarks>
	internal LanguageServerClientHooks? ClientHooks { get; }

	/// <summary>
	/// The units of work the server reports and has not ended, which a workspace search waits
	/// on while the server loads.
	/// </summary>
	/// <remarks>
	/// The tracker sees the reports of the client that the public constructor created. A provider over a client
	/// that was handed in sees none, so it is never loading.
	/// </remarks>
	internal WorkDoneProgressTracker WorkDone { get; private set; } = new();

	/// <summary>The language display name of the profile, for log and diagnostic text.</summary>
	private string ProviderDisplayName { get; }

	/// <summary>The logger instance supplied to the constructor, or a no-op logger when none was supplied.</summary>
	private ILogger Logger { get; }

	private bool IsDisposed => Composition.Disposal.IsDisposed;

	/// <summary>
	/// Whether the provider gave up on the client, because it was disposed or ended the session
	/// after the restart limit.
	/// </summary>
	/// <remarks>
	/// A member that calls the client directly returns its fallback when this is set, since the client refuses a call
	/// after its disposal and has no session after the limit. A restart on request clears the limit.
	/// </remarks>
	private bool IsClientEnded => IsDisposed || Composition.Lifecycle.HasEndedClient;

	/// <inheritdoc/>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// Each call acquires one open lease, so repeated opens need as many <see cref="CloseDocument"/>
	/// calls and the document stays tracked until its last open lease is closed. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md#document-lease-semantics">document lease semantics</see>
	/// own the ordering rules.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An open whose synchronization would land while the connection is starting
	/// or a restart replay owns the tracked records is deferred: the provider waits for that flow to settle and applies
	/// the open again, for a bounded number of attempts. When startup ultimately fails, the open stays unapplied
	/// like every other failed-startup operation.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The provider remembers the version a host states for each recent text
	/// of a document. A rename or code action edit for a version the server computed it for carries the host's version
	/// of that text as <see cref="TextDocumentEdit.Version"/>, and the semantic tokens the server computed for it state
	/// that version in <see cref="SemanticTokensSnapshot.Version"/>. A text that a request synchronized, such as typing
	/// the host has not published yet, has no host version until an update states one for the same text, so an edit
	/// for it states a version that no document text holds and an applier that checks versions refuses it.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public void OpenDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		ThrowIfReservedDocumentVersion(documentVersion);

		if (IsDisposed)
			return;

		if (!Composition.Context.AcceptsDocument(documentUri, "Document open"))
			return;

		Composition.Synchronizer.Open(documentUri, content: documentText, hostVersion: documentVersion);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The change is coalesced with other pending updates for the document and synchronized
	/// as the next document change. An update for a document that is not tracked yet creates an idle tracked record
	/// that is closed again once it is trimmed or explicitly closed with <see cref="CloseDocument"/>, because an update
	/// acquires no open lease.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// An update after a close or a move
	/// is serialized against the affected document and can reopen or update the resulting tracked document. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md#document-lease-semantics">document lease semantics</see>
	/// own the ordering rules: the update applies after every earlier call on the document,
	/// also while one of them waits for the connection to start, and a later close or open of the document ends
	/// an update that still waits.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// While the connection is starting or a restart replay owns the tracked records, an update is skipped:
	/// the tracked content is not committed and nothing is sent, so the next operation that supplies document content
	/// (every request does) re-establishes the change.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public void UpdateDocument(DocumentUri documentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		ThrowIfReservedDocumentVersion(documentVersion);

		if (IsDisposed)
			return;

		if (!Composition.Context.AcceptsDocument(documentUri, "Document update"))
			return;

		Composition.Synchronizer.Update(documentUri, content: documentText, hostVersion: documentVersion);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// Each call releases one open lease. The server copy is closed when the last lease is released,
	/// or when the temporary request lease that deferred the close is released. A call once the document is untracked
	/// is a no-op.
	/// </para>
	/// <para>
	/// A close never starts the connection: the server copy is closed only while a session is ready.
	/// The startup-succeeded flag is deliberately not consulted, so a close that lands during a restart replay
	/// still closes a document the replay already reopened instead of leaving a phantom server-open copy behind. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md#document-lease-semantics">document lease semantics</see>
	/// own the ordering rules.
	/// </para>
	/// </remarks>
	public void CloseDocument(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (IsDisposed || _client is null)
			return;

		if (!Composition.Context.AcceptsDocument(documentUri, "Document close"))
			return;

		Composition.Synchronizer.Close(documentUri);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <para>
	/// The save reaches the server after every change the host
	/// made before it. It sends <c>textDocument/didSave</c> only when the server asked for it through the <c>save</c>
	/// option of <c>textDocumentSync</c>, with the tracked text when the option asks for it, and only for a document
	/// the server holds open. A save of an untracked document, of one not yet open on the server, or while no session
	/// is ready sends nothing. A save never starts the connection and does not refresh semantic tokens or diagnostics,
	/// because it changes no text.
	/// </para>
	/// </remarks>
	public void MarkDocumentSaved(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		if (IsDisposed || _client is null)
			return;

		if (!Composition.Context.AcceptsDocument(documentUri, "Document save"))
			return;

		Composition.Synchronizer.Save(documentUri);
	}

	/// <inheritdoc/>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A case-only rename refers to the same document under this provider's document
	/// identity when the volume that holds the file is case-insensitive, which is the default on Windows and macOS.
	/// It sends nothing to the server and keeps the tracked text, and only the events of the document
	/// carry the new spelling from then on, so a folder rename that only changes casing cannot be expressed
	/// through this member there. On a volume that the identity declares case-sensitive, a case-only rename is a rename
	/// like any other.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The specification has no rename of an open document. A rename between two served schemes
	/// therefore reaches the server as <c>textDocument/didClose</c> of the old URI and then <c>textDocument/didOpen</c>
	/// of the new one, with the full text, never as a change under a new URI.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A rename from a scheme that <see cref="LanguageServerProfile.DocumentSchemes"/>
	/// does not name into one it names is an open of the new document, which takes one open
	/// lease as <see cref="OpenDocument"/> does. A rename out of the named schemes closes the old document and releases
	/// every open lease it holds, because the host's later closes name the new URI, which the provider ignores.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The rename is evaluated asynchronously against the tracked state that its exclusive operation observes.
	/// A rename whose source is not tracked is a no-op that leaves every pending update in place. Only a completed
	/// rename cancels a stale update queued for the vacated old URI, and updates for the destination URI stay queued,
	/// because they were requested after this call and carry newer content.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A completed rename keeps the open leases and the supplied content, and it keeps cached results valid
	/// for unchanged content. A content change invalidates them.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A destination the provider already tracks does not refuse the rename. A destination that no host holds
	/// open is closed on the server and replaced. A destination that a host holds open keeps its record, takes the open
	/// leases of the old document, and the host closes it once per open it made.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The rename applies
	/// after every earlier call on either document, also while one of them waits for the connection to start. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/ProviderAuthoring.md#document-lease-semantics">document lease semantics</see>
	/// own these ordering rules.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	public void RenameDocument(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string documentText, long? documentVersion = null)
	{
		ArgumentNullException.ThrowIfNull(oldDocumentUri);
		ArgumentNullException.ThrowIfNull(newDocumentUri);
		ArgumentNullException.ThrowIfNull(documentText);

		ThrowIfReservedDocumentVersion(documentVersion);

		if (IsDisposed)
			return;

		// The specification has no rename of an open document, so a rename that crosses the served schemes is an open of the new document or a
		// close of the old one. The entry points apply their own scheme check, which the crossing documents pass.
		bool servesOld = Composition.Context.ServesScheme(oldDocumentUri);
		bool servesNew = Composition.Context.ServesScheme(newDocumentUri);

		if (!servesOld && servesNew)
		{
			OpenDocument(newDocumentUri, documentText, documentVersion);
			return;
		}

		if (servesOld && !servesNew)
		{
			// The host's later closes name the unserved URI, which the provider ignores, so every open lease of the document goes with the rename.
			if (_client is not null)
				Composition.Synchronizer.Close(oldDocumentUri, releaseAllOpenLeases: true);

			return;
		}

		if (!Composition.Context.AcceptsDocument(oldDocumentUri, "Document rename"))
			return;

		Composition.Synchronizer.Rename(oldDocumentUri, newDocumentUri, content: documentText, hostVersion: documentVersion);
	}

	// The lowest long stands for a text without a host version in an edit, so a host cannot number a text with it.
	private static void ThrowIfReservedDocumentVersion(long? documentVersion)
	{
		if (documentVersion == TrackedDocumentState.UnmappedHostVersion)
		{
			throw new ArgumentOutOfRangeException(
				nameof(documentVersion),
				documentVersion,
				"The version is reserved for a text that has no host version."
			);
		}
	}

	/// <summary>
	/// Creates the client of a provider that launches its server, or <see langword="null"/> when no executable
	/// is configured.
	/// </summary>
	/// <param name="profile">The profile whose launch settings, capabilities and builders configure the client.</param>
	/// <param name="workspaceRootFolderPaths">
	/// The workspace roots, normalized before any client exists, so an invalid list fails first.
	/// </param>
	/// <param name="serverExecutablePath">The language server executable path. A blank path yields no client.</param>
	/// <param name="hooks">
	/// The host hooks that the client's server-message hooks hand
	/// their messages to, or <see langword="null"/> for none.
	/// </param>
	/// <param name="providerOptions">
	/// The provider tunables, or <see langword="null"/> for the defaults; a duplicate root fails here under the file
	/// case rule of their document identity.
	/// </param>
	/// <param name="logger">
	/// The logger for the client's connection and server-message diagnostics, or <see langword="null"/> for none.
	/// </param>
	/// <returns>
	/// The unstarted client with its specification, its hooks and the probe
	/// the hooks use; every member is <see langword="null"/> when the executable path is blank, and the hooks
	/// are <see langword="null"/> when the host supplied none.
	/// </returns>
	/// <remarks>
	/// The constructor calls this in its chained argument list, so the client exists before the constructor takes
	/// ownership of it. The probe reports no tracked document until the constructor attaches the tracker it composes.
	/// </remarks>
	private static CreatedClient CreateClient(
		LanguageServerProfile profile,
		IReadOnlyList<string> workspaceRootFolderPaths,
		string? serverExecutablePath,
		LanguageServerFeatureProviderHooks? hooks,
		LanguageServerFeatureProviderOptions? providerOptions,
		ILogger? logger
	)
	{
		ArgumentNullException.ThrowIfNull(profile);
		ArgumentNullException.ThrowIfNull(workspaceRootFolderPaths);

		// The provider constructor validates the roots only after the client factory has run, so normalize them here
		// first: an invalid root list must fail before a client exists. An empty list is valid and models a
		// folderless provider, matching a folderless client session.
		IReadOnlyList<string> normalizedRootFolderPaths = LocalPath.NormalizeRoots(
			workspaceRootFolderPaths,
			LanguageServerFeatureProviderOptions.GetIdentityPolicy(providerOptions)
		);

		if (string.IsNullOrWhiteSpace(serverExecutablePath))
			return new CreatedClient(Client: null, Specification: null, Hooks: null, TrackedDocuments: null, Progress: null);

		var specification = ClientSpecification.From(profile, providerOptions);
		var trackedDocuments = new TrackedDocumentProbe();

		var progress = new WorkDoneProgressTracker();

		// The progress observer installs the progress hook even without a host hook, because a server reports the work it runs only to a client
		// that advertises work-done progress, and a search waits on that work.
		LanguageServerClientHooks clientHooks = ClientHooksFactory.Create(
			hooks: hooks ?? new LanguageServerFeatureProviderHooks(),
			identityPolicy: LanguageServerFeatureProviderOptions.GetIdentityPolicy(providerOptions),
			logger: logger ?? NullLogger.Instance,
			authority: (providerOptions ?? LanguageServerFeatureProviderOptions.Default).FileUriAuthority,
			maxLoggedTextCharacters: (providerOptions ?? LanguageServerFeatureProviderOptions.Default).ServerOutput.MaxLoggedTextCharacters,
			isTracked: trackedDocuments.IsTracked,

			positions: profile.ServerLineTerminators == Nickelony.Toolkit.TextFiles.LineTerminatorMode.Standard
				? null
				: new ServerPositionMapper(profile.ServerLineTerminators, trackedDocuments.TextOf),

			observeProgress: progress.Observe,
			allowsResourceOperations: (providerOptions ?? LanguageServerFeatureProviderOptions.Default).ApplyResourceOperations
		);

		var client = new LanguageServerClient(
			workspaceRootFolderPaths: normalizedRootFolderPaths,
			transport: new StdioLanguageServerTransport(serverExecutablePath, specification.Launch),
			hooks: clientHooks,
			options: specification.Options,
			logger
		);

		return new CreatedClient(client, specification, Hooks: clientHooks, trackedDocuments, progress);
	}

	private void HandleServerRefreshRequested(object? sender, ServerRefreshRequestedEventArgs eventArgs)
	{
		if (eventArgs.Kind == ServerRefreshKind.SemanticTokens)
			Composition.SemanticTokensSource.HandleRefreshRequested(sender, EventArgs.Empty);
		else if (eventArgs.Kind == ServerRefreshKind.Diagnostics)
			Composition.DiagnosticsSource.HandleRefreshRequested(sender, EventArgs.Empty);
		else
			Composition.Events.RaiseFeatureRefreshRequested(ServerRefreshKindConversion.ToFeatureRefreshKind(eventArgs.Kind));
	}

	// A dynamic registration changes the capabilities the provider advertises, so it reaches the host and the diagnostics source through
	// the one event that every other change of the capabilities raises.
	private void HandleNegotiatedCapabilitiesChanged(object? sender, EventArgs eventArgs) => Composition.Events.RaiseCapabilitiesChanged();

	private void HandleConnectionUnavailable(object? sender, ConnectionUnavailableEventArgs eventArgs)
	{
		// The work of a connection that is gone never ends, so a search must not wait for it.
		WorkDone.Reset();
		Composition.Lifecycle.HandleClientConnectionUnavailable(eventArgs.ConnectionGeneration);
	}

	/// <summary>What <see cref="CreateClient"/> builds for the constructor to adopt.</summary>
	/// <param name="Client">
	/// The unstarted client, or <see langword="null"/> when no executable path is configured.
	/// </param>
	/// <param name="Specification">
	/// The specification the client was built from, or <see langword="null"/> when there is no client.
	/// </param>
	/// <param name="Hooks">The hooks of the client, or <see langword="null"/> when there is no client.</param>
	/// <param name="TrackedDocuments">
	/// The probe the hooks ask about tracked documents, or <see langword="null"/> when there is no client.
	/// </param>
	/// <param name="Progress">
	/// The tracker of the work the hooks see the server report, or <see langword="null"/> when there is no client.
	/// </param>
	private sealed record CreatedClient(
		LanguageServerClient? Client,
		ClientSpecification? Specification,
		LanguageServerClientHooks? Hooks,
		TrackedDocumentProbe? TrackedDocuments,
		WorkDoneProgressTracker? Progress
	);
}
