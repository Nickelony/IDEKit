namespace Nickelony.Lsp.Provider;

/// <summary>The collaborators and values a <see cref="StartupFailureReporter"/> is built from.</summary>
internal sealed record StartupFailureReporterContext(
	StartupState StartupState,
	ProviderEvents Events,
	string WorkspaceRootsDisplayText,
	string ProviderDisplayName,
	string ServerDisplayName,
	string? TransientStartupFailureMessage,
	string? PersistentStartupFailureMessage,
	string? MissingClientFailureMessage,
	LanguageServerFeatureProviderOptions Options,
	ILogger Logger
);
