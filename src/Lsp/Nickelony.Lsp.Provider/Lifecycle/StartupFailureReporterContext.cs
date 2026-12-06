namespace Nickelony.Lsp.Provider;

/// <summary>The collaborators and values a <see cref="StartupFailureReporter"/> is built from.</summary>
internal sealed record StartupFailureReporterContext(
	StartupState StartupState,
	ProviderEvents Events,
	string WorkspaceRootFolderPathsDisplayText,
	string ProviderDisplayName,
	string ServerDisplayName,
	string TransientStartupFailureMessage,
	string PersistentStartupFailureMessage,
	string ClientUnavailableFailureMessage,
	LanguageServerFeatureProviderOptions Options,
	ILogger Logger,
	string? RestartLimitReachedFailureMessage = null
);
