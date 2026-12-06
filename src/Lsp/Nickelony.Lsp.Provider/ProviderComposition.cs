namespace Nickelony.Lsp.Provider;

/// <summary>Builds the collaborators of one language-server session and wires them to each other.</summary>
/// <remarks>
/// <para>
/// The provider creates one composition from the values
/// its constructor validated, and reaches every collaborator through it. The lifecycle coordinator reaches
/// the synchronizer's replay and the workspace restore through two contracts that are attached once the composition
/// has built them, because the lifecycle is built before its participants.
/// </para>
/// <para>
/// A feature reads no field of the provider: it receives the <see cref="Context"/>, so the same wiring serves
/// a collaborator test that builds the context by hand. A feature provider takes the request pipeline, then the context
/// when it reads the options, the logger or the tracked documents, then the runner when it sends a request of its own.
/// </para>
/// </remarks>
internal sealed class ProviderComposition
{
	internal ProviderComposition(
		object owner,
		ILanguageServerClient? client,
		IReadOnlyList<string> workspaceRootFolderPaths,
		LanguageServerProfile profile,
		LanguageServerFeatureProviderOptions options,
		LanguageServerFeatureProviderTestHooks testHooks,
		FileWatcherFactory? workspaceFileWatcherFactory,
		FileSnapshotTrackerFactory? workspaceSnapshotTrackerFactory,
		ILogger logger,
		TimeProvider? timeProvider = null
	)
	{
		string providerDisplayName = profile.LanguageDisplayName;
		IReadOnlyList<FileWatchSpecification> watchSpecifications = profile.WatchSpecifications;

		Disposal = new ProviderLifetime(logger);
		Events = new ProviderEvents(owner, Disposal, logger);
		Scheduler = new DocumentOperationScheduler(options);
		Documents = new MirroredDocumentTracker(options.IdentityPolicy, profile.ServerLineTerminators, options.InitialDocumentVersion);

		Context = new ProviderContext(
			client,
			Documents,
			Disposal,
			providerDisplayName,
			options,
			logger,
			timeProvider,
			documentSchemes: profile.DocumentSchemes,
			lineTerminators: profile.ServerLineTerminators
		);

		// An empty root list models a folderless provider, matching the folderless client session the shared path helper also
		// supports; the workspace change dispatcher then creates no watch supervisor, so no external change is discovered
		// unless the host bridges file events itself.

		// Log text uses a folderless label so the workspace-root display string stays non-empty for the logger and the request
		// runner.
		string workspaceRootFolderPathsDisplayText =
			workspaceRootFolderPaths.Count == 0 ? "<folderless>" : string.Join(", ", workspaceRootFolderPaths);

		var startupState = new StartupState(client, Disposal);

		var failureReporter = new StartupFailureReporter(
			new StartupFailureReporterContext(
				startupState,
				Events,
				workspaceRootFolderPathsDisplayText,
				providerDisplayName,
				ServerDisplayName: profile.ServerDisplayName,
				TransientStartupFailureMessage: profile.TransientStartupFailureMessage,
				PersistentStartupFailureMessage: profile.PersistentStartupFailureMessage,
				ClientUnavailableFailureMessage: profile.ClientUnavailableFailureMessage,
				options,
				logger,
				RestartLimitReachedFailureMessage: profile.RestartLimitReachedFailureMessage
			)
		);

		var timeouts = new RequestTimeoutCounter(options.RequestTimeoutRestartThreshold);

		Lifecycle = new ProviderLifecycleCoordinator(
			new ProviderLifecycleContext(
				Provider: Context,
				startupState,
				Events,
				failureReporter,
				testHooks,
				workspaceRootFolderPathsDisplayText,
				timeouts,
				timeProvider
			)
		);

		// The provider validates the option values before it composes, so the runner itself does not re-validate them.
		RequestRunner = new RequestRunner(
			new RequestRunnerContext(
				workspaceRootFolderPathsDisplayText,
				client,
				options,
				Disposal,
				EnsureConnectionStartedAsync: Lifecycle.EnsureConnectionStartedAsync,
				timeouts,
				logger,
				timeProvider
			)
		);

		DiagnosticsSource = new DiagnosticsSource(
			Context,
			RequestRunner,
			diagnosticMappingPolicy: profile.DiagnosticMappingPolicy,
			Scheduler,
			Events
		);

		SemanticTokensSource = new SemanticTokensSource(Context, RequestRunner, Scheduler, Events);

		// A synchronized document refreshes its semantic tokens before it pulls its diagnostics, an invalidated document cancels both in that
		// order, and a renamed document announces its diagnostics before its tokens.
		IServerPayloadRefresher[] refreshOrder = [SemanticTokensSource, DiagnosticsSource];
		IServerPayloadRefresher[] announceOrder = [DiagnosticsSource, SemanticTokensSource];

		// One debouncer serves both features, so a burst of changes holds one timer per document, and the refresh that it releases keeps the order.
		Refreshes = new DocumentRefreshDebouncer(
			Context,

			startRefresh: document =>
			{
				foreach (IServerPayloadRefresher source in refreshOrder)
					source.Trigger(document);
			}
		);

		var signals = new DocumentSignals(
			Synchronized: (document, kind) =>
			{
				Refreshes.Refresh(document, kind);
				testHooks.DocumentSynchronizedObserver?.Invoke(document);
			},

			Invalidated: documentUri =>
			{
				Refreshes.Cancel(documentUri);

				foreach (IServerPayloadRefresher source in refreshOrder)
					source.Cancel(documentUri);

				testHooks.DocumentInvalidatedObserver?.Invoke(documentUri);
			},

			Renamed: documentUri =>
			{
				foreach (IServerPayloadRefresher source in announceOrder)
					source.RaiseChangedForRename(documentUri);

				testHooks.DocumentRenamedObserver?.Invoke(documentUri);
			},

			DiagnosticsDropped: DiagnosticsSource.RaiseDropped
		);

		var pendingCloses = new PendingCloseTracker(options);
		var notificationSender = new DocumentNotificationSender(Context, getLanguageId: profile.GetLanguageId);

		Closer = new DocumentCloser(Context, Scheduler, pendingCloses, notificationSender, signals);

		var renamer = new DocumentRenameCoordinator(Context, Scheduler, pendingCloses, Lifecycle, notificationSender, signals);
		var replay = new DocumentRestartReplayRunner(Context, Scheduler, notificationSender, signals);

		Synchronizer = new MirroredDocumentSynchronizer(
			new MirroredDocumentSynchronizerContext(
				Provider: Context,
				Scheduler,
				pendingCloses,
				Lifecycle,
				notificationSender,
				Closer,
				signals,
				renamer,
				testHooks
			)
		);

		var releaseRunner = new DocumentRequestReleaseRunner(Context, Scheduler, pendingCloses, Closer, testHooks);

		RequestPipeline = new DocumentRequestPipeline(Context, RequestRunner, Lifecycle, Synchronizer, releaseRunner);

		Completion = new CompletionProvider(
			RequestPipeline,
			new CompletionItemResolver(Context, RequestRunner, profile.Hooks.ClientCompletionEditFactory)
		);

		Hover = new HoverProvider(RequestPipeline);
		Definition = new DefinitionProvider(RequestPipeline, Context);
		RelatedDefinitions = new RelatedDefinitionProvider(RequestPipeline, Context);
		References = new ReferenceProvider(RequestPipeline, Context);
		DocumentHighlights = new DocumentHighlightProvider(RequestPipeline);
		SelectionRanges = new SelectionRangeProvider(RequestPipeline);
		DocumentLinks = new DocumentLinkProvider(RequestPipeline, Context, RequestRunner);
		InlayHints = new InlayHintProvider(RequestPipeline, Context, RequestRunner);
		InlineCompletions = new InlineCompletionProvider(RequestPipeline);
		CodeLenses = new CodeLensProvider(RequestPipeline, Context, RequestRunner);
		DocumentColors = new DocumentColorProvider(RequestPipeline);
		LinkedEditing = new LinkedEditingProvider(RequestPipeline);
		InlineValues = new InlineValueProvider(RequestPipeline);
		Hierarchy = new HierarchyProvider(RequestPipeline, Context, RequestRunner);
		Rename = new RenameProvider(RequestPipeline, Context);
		Formatting = new FormattingProvider(RequestPipeline);
		WillSave = new WillSaveProvider(RequestPipeline, Context);
		FileOperations = new FileOperationProvider(Context, RequestRunner, Lifecycle);
		SignatureHelp = new SignatureHelpProvider(RequestPipeline);
		DocumentSymbols = new DocumentSymbolProvider(RequestPipeline, Context);
		FoldingRanges = new FoldingRangeProvider(RequestPipeline);
		WorkspaceSymbols = new WorkspaceSymbolProvider(Context, RequestRunner, Lifecycle);

		CodeActions = new CodeActionProvider(
			pipeline: RequestPipeline,
			Context,
			RequestRunner,
			clientCodeActionsFactory: profile.Hooks.ClientCodeActionsFactory
		);

		var workspaceFactory = new WorkspaceWatchingFactory(
			options,
			watchSpecifications,
			workspaceFileWatcherFactory,
			workspaceSnapshotTrackerFactory,
			logger
		);

		var workspaceOwner = new WorkspaceChangeOwnerContext(
			client,
			Disposal,
			EnsureConnectionStartedAsync: Lifecycle.EnsureConnectionStartedAsync,
			MarkConnectionUnhealthy: Lifecycle.MarkConnectionUnhealthy,
			RaiseWorkspaceFileWatchFailed: Events.RaiseWorkspaceFileWatchFailed
		);

		var sender = new WorkspaceChangeSender(
			owner: workspaceOwner,

			isConfigurationPath: ConfigurationPathRule.Create(
				profile.ConfigurationFileNames,
				profile.Hooks.IsConfigurationPath,
				options.IdentityPolicy.DefaultPathComparison
			),

			providerDisplayName,
			logger,
			getWorkspaceFolders: () => client?.WorkspaceFolders ?? new WorkspaceFoldersSnapshot(Version: 0, [], []),
			identityPolicy: options.IdentityPolicy
		);

		WorkspaceChanges = new WorkspaceChangeDispatcher(
			new WorkspaceChangeDispatcherContext(
				workspaceRootFolderPaths,
				workspaceRootFolderPathsDisplayText,
				providerDisplayName,
				ServerDisplayName: profile.ServerDisplayName,
				watchSpecifications,
				FileWatcherFactory: workspaceFactory.CreateFileWatcher,
				RegisteredFileWatcherFactory: workspaceFactory.CreateFileWatcher,
				FileSnapshotTrackerFactory: workspaceFactory.CreateSnapshotTracker,
				sender,
				Owner: workspaceOwner,
				ObserveBackgroundTask: Context.ObserveBackgroundTask,
				options,
				TimeProvider: Context.TimeProvider,
				logger
			)
		);

		Lifecycle.Attach(replay, WorkspaceChanges);
	}

	/// <summary>The disposal handshake and the disposed flag every collaborator observes.</summary>
	internal ProviderLifetime Disposal { get; }

	/// <summary>The events the host subscribes to, which disposal drops.</summary>
	internal ProviderEvents Events { get; }

	/// <summary>The tracker of the documents the provider mirrors, with the payloads cached for them.</summary>
	internal MirroredDocumentTracker Documents { get; }

	/// <summary>The scheduler that serializes the operations of one document.</summary>
	internal DocumentOperationScheduler Scheduler { get; }

	/// <summary>The coordinator of startup and restart replay.</summary>
	internal ProviderLifecycleCoordinator Lifecycle { get; }

	/// <summary>The runner that applies the timeout and restart policy to every request.</summary>
	internal RequestRunner RequestRunner { get; }

	/// <summary>What the features and collaborators share.</summary>
	internal ProviderContext Context { get; }

	internal DiagnosticsSource DiagnosticsSource { get; }

	internal SemanticTokensSource SemanticTokensSource { get; }

	/// <summary>The debouncer that holds the refresh of a changed document until its edits settle.</summary>
	internal DocumentRefreshDebouncer Refreshes { get; }

	/// <summary>The synchronizer that mirrors documents to the server.</summary>
	internal MirroredDocumentSynchronizer Synchronizer { get; }

	/// <summary>The closer that closes the server copy of a document once no lease keeps it open.</summary>
	internal DocumentCloser Closer { get; }

	/// <summary>The pipeline that sends a document-scoped request.</summary>
	internal DocumentRequestPipeline RequestPipeline { get; }

	internal CompletionProvider Completion { get; }

	internal HoverProvider Hover { get; }

	internal DefinitionProvider Definition { get; }

	/// <summary>The provider of the type definition, declaration and implementation requests.</summary>
	internal RelatedDefinitionProvider RelatedDefinitions { get; }

	internal ReferenceProvider References { get; }

	/// <summary>The provider of the document highlight requests.</summary>
	internal DocumentHighlightProvider DocumentHighlights { get; }

	/// <summary>The provider of the selection range requests.</summary>
	internal SelectionRangeProvider SelectionRanges { get; }

	/// <summary>The provider of the document link requests.</summary>
	internal DocumentLinkProvider DocumentLinks { get; }

	/// <summary>The provider of the inlay hint requests.</summary>
	internal InlayHintProvider InlayHints { get; }

	/// <summary>The provider of the inline completion requests.</summary>
	internal InlineCompletionProvider InlineCompletions { get; }

	/// <summary>The provider of the code lens requests.</summary>
	internal CodeLensProvider CodeLenses { get; }

	/// <summary>The provider of the document color and color presentation requests.</summary>
	internal DocumentColorProvider DocumentColors { get; }

	/// <summary>The provider of the linked editing range requests.</summary>
	internal LinkedEditingProvider LinkedEditing { get; }

	/// <summary>The provider of the inline value requests.</summary>
	internal InlineValueProvider InlineValues { get; }

	/// <summary>The provider of the call-hierarchy and type-hierarchy requests.</summary>
	internal HierarchyProvider Hierarchy { get; }

	internal RenameProvider Rename { get; }

	internal FormattingProvider Formatting { get; }

	internal WillSaveProvider WillSave { get; }

	internal FileOperationProvider FileOperations { get; }

	internal SignatureHelpProvider SignatureHelp { get; }

	internal DocumentSymbolProvider DocumentSymbols { get; }

	internal FoldingRangeProvider FoldingRanges { get; }

	internal WorkspaceSymbolProvider WorkspaceSymbols { get; }

	internal CodeActionProvider CodeActions { get; }

	/// <summary>The dispatcher that watches the workspace roots and forwards their changes to the server.</summary>
	internal WorkspaceChangeDispatcher WorkspaceChanges { get; }
}
