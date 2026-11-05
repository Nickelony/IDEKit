namespace Nickelony.Lsp.Provider;

/// <summary>The collaborators and values a <see cref="RequestRunner"/> is built from.</summary>
internal sealed record RequestRunnerContext(
	string WorkspaceRootsDisplayText,
	ILanguageServerClient? Client,
	LanguageServerFeatureProviderOptions Options,
	ProviderLifetime Disposal,
	Func<CancellationToken, Task<bool>> EnsureConnectionStartedAsync,
	RequestTimeoutCounter Timeouts,
	ILogger Logger
);
