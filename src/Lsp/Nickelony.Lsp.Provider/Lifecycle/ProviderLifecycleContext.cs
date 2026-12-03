namespace Nickelony.Lsp.Provider;

/// <summary>The collaborators a <see cref="ProviderLifecycleCoordinator"/> is built from.</summary>
/// <remarks>
/// The provider member holds the client, the tracked documents whose restart
/// the coordinator replays, the disposal whose start ends its work, and the tunables, display name and logger
/// that every provider collaborator shares. The failure reporter logs a startup failure and raises it to the host
/// once per persistence until the next successful start, and a successful startup resets the request timeout tracking
/// for its connection generation. The time provider stamps the successful starts that the restart limit counts;
/// <see langword="null"/> means the system clock.
/// </remarks>
internal sealed record ProviderLifecycleContext(
	ProviderContext Provider,
	StartupState StartupState,
	ProviderEvents Events,
	StartupFailureReporter FailureReporter,
	LanguageServerFeatureProviderTestHooks TestHooks,
	string WorkspaceRootFolderPathsDisplayText,
	RequestTimeoutCounter Timeouts,
	TimeProvider? TimeProvider = null
);
