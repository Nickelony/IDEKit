using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Nickelony.Lsp.Provider.Tests;

/// <summary>
/// Wires a <see cref="MirroredDocumentSynchronizer"/> over a fake client without a provider, and records the signals
/// it raises.
/// </summary>
internal sealed class SynchronizerTestHost : IDisposable
{
	private readonly object _syncRoot = new();
	private readonly List<string> _signals = [];
	private readonly List<DocumentSynchronizationKind> _synchronizedKinds = [];

	internal SynchronizerTestHost(
		FakeLanguageServerClient? client = null,
		LanguageServerFeatureProviderOptions? providerOptions = null,
		ILogger? logger = null,
		IReadOnlyList<string>? documentSchemes = null
	)
	{
		Client = client ?? new FakeLanguageServerClient { IsReady = false };

		LanguageServerFeatureProviderOptions options = providerOptions ?? LanguageServerFeatureProviderOptions.Default;

		// Every collaborator that compares paths reads the same options, as the provider composition builds them.
		Documents = new MirroredDocumentTracker(options.IdentityPolicy);
		Scheduler = new DocumentOperationScheduler(options);
		PendingCloses = new PendingCloseTracker(options);

		Events = new ProviderEvents(new object(), Disposal, NullLogger.Instance);

		var startupState = new StartupState(Client, Disposal);

		var failureReporter = new StartupFailureReporter(
			new StartupFailureReporterContext(
				startupState,
				Events,
				WorkspaceRootFolderPathsDisplayText: "workspace",
				ProviderDisplayName: "Test",
				ServerDisplayName: "test language server",
				TransientStartupFailureMessage: "start failed",
				PersistentStartupFailureMessage: "start failed",
				ClientUnavailableFailureMessage: "no client",
				options,
				Logger: NullLogger.Instance
			)
		);

		var timeouts = new RequestTimeoutCounter(options.RequestTimeoutRestartThreshold);

		// The lifecycle writes to a no-op logger, so the log a test inspects holds only what the collaborator under test wrote.
		var lifecycleProvider = new ProviderContext(Client, Documents, Disposal, providerDisplayName: "Test", options, logger: NullLogger.Instance);

		Lifecycle = new ProviderLifecycleCoordinator(
			new ProviderLifecycleContext(
				Provider: lifecycleProvider,
				startupState,
				Events,
				failureReporter,
				TestHooks,
				WorkspaceRootFolderPathsDisplayText: "workspace",
				timeouts
			)
		);

		Runner = new RequestRunner(
			new RequestRunnerContext(
				WorkspaceRootFolderPathsDisplayText: "workspace",
				Client,
				options,
				Disposal,
				EnsureConnectionStartedAsync: Lifecycle.EnsureConnectionStartedAsync,
				timeouts,
				Logger: NullLogger.Instance
			)
		);

		Context = new ProviderContext(
			Client,
			Documents,
			Disposal,
			providerDisplayName: "Test",
			options,
			logger: logger ?? NullLogger.Instance,
			documentSchemes: documentSchemes
		);

		var signals = new DocumentSignals(
			Synchronized: (document, kind) =>
			{
				Record($"synchronized:{Path.GetFileName(document.DocumentUri.LocalPath)}:v{document.Version}");

				lock (_syncRoot)
					_synchronizedKinds.Add(kind);
			},

			Invalidated: documentUri => Record($"invalidated:{Path.GetFileName(documentUri.LocalPath)}"),
			Renamed: documentUri => Record($"moved:{Path.GetFileName(documentUri.LocalPath)}"),
			DiagnosticsDropped: documentUri => Record($"diagnostics-dropped:{Path.GetFileName(documentUri.LocalPath)}")
		);

		var notificationSender = new DocumentNotificationSender(Context, getLanguageId: static _ => "test");

		Closer = new DocumentCloser(Context, Scheduler, PendingCloses, notificationSender, signals);
		ReleaseRunner = new DocumentRequestReleaseRunner(Context, Scheduler, PendingCloses, Closer, TestHooks);

		Replay = new DocumentRestartReplayRunner(Context, Scheduler, notificationSender, signals);
		Renamer = new DocumentRenameCoordinator(Context, Scheduler, PendingCloses, Lifecycle, notificationSender, signals);

		Synchronizer = new MirroredDocumentSynchronizer(
			new MirroredDocumentSynchronizerContext(
				Provider: Context,
				Scheduler,
				PendingCloses,
				Lifecycle,
				notificationSender,
				Closer,
				signals,
				Renamer,
				TestHooks
			)
		);

		Lifecycle.Attach(Replay, new StubWorkspaceWatchRestorer());
	}

	internal FakeLanguageServerClient Client { get; }

	internal ProviderLifetime Disposal { get; } = new();

	internal ProviderEvents Events { get; }

	internal MirroredDocumentTracker Documents { get; }

	internal LanguageServerFeatureProviderTestHooks TestHooks { get; } = new();

	internal ProviderLifecycleCoordinator Lifecycle { get; }

	internal ProviderContext Context { get; }

	internal RequestRunner Runner { get; }

	internal DocumentOperationScheduler Scheduler { get; }

	internal PendingCloseTracker PendingCloses { get; }

	internal DocumentCloser Closer { get; }

	internal DocumentRequestReleaseRunner ReleaseRunner { get; }

	internal MirroredDocumentSynchronizer Synchronizer { get; }

	internal DocumentRestartReplayRunner Replay { get; }

	internal DocumentRenameCoordinator Renamer { get; }

	/// <summary>
	/// The signals raised so far, in order, as <c>kind:file</c> entries; a synchronization also names the version.
	/// </summary>
	internal IReadOnlyList<string> Signals
	{
		get
		{
			lock (_syncRoot)
				return [.. _signals];
		}
	}

	/// <summary>The kind each synchronized signal carried, in the order the signals were raised.</summary>
	internal IReadOnlyList<DocumentSynchronizationKind> SynchronizedKinds
	{
		get
		{
			lock (_syncRoot)
				return [.. _synchronizedKinds];
		}
	}

	private void Record(string signal)
	{
		lock (_syncRoot)
			_signals.Add(signal);
	}

	public void Dispose() => Client.Dispose();

	private sealed class StubWorkspaceWatchRestorer : IWorkspaceWatchRestorer
	{
		public Task RestoreWorkspaceWatchingAsync(CancellationToken cancellationToken) => Task.CompletedTask;
	}
}
