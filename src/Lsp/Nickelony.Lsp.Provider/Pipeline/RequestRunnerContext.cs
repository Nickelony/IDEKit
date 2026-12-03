namespace Nickelony.Lsp.Provider;

/// <summary>The collaborators and values a <see cref="RequestRunner"/> is built from.</summary>
/// <param name="WorkspaceRootFolderPathsDisplayText">
/// The comma-joined normalized workspace root paths used in log text.
/// </param>
/// <param name="Client">
/// The client that carries the requests, or <see langword="null"/> when none is configured.
/// </param>
/// <param name="Options">The provider options, which supply the request timeout and the restart threshold.</param>
/// <param name="Disposal">The disposal of the owning provider.</param>
/// <param name="EnsureConnectionStartedAsync">Starts the connection when a request meets a connection boundary.</param>
/// <param name="Timeouts">The tracker of the consecutive request timeouts.</param>
/// <param name="Logger">The logger instance.</param>
/// <param name="TimeProvider">
/// The clock that drives the request timeout, or <see langword="null"/> for the system clock.
/// </param>
internal sealed record RequestRunnerContext(
	string WorkspaceRootFolderPathsDisplayText,
	ILanguageServerClient? Client,
	LanguageServerFeatureProviderOptions Options,
	ProviderLifetime Disposal,
	Func<CancellationToken, Task<bool>> EnsureConnectionStartedAsync,
	RequestTimeoutCounter Timeouts,
	ILogger Logger,
	TimeProvider? TimeProvider = null
);
