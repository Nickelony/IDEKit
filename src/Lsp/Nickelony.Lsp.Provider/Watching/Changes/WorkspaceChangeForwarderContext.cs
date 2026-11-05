namespace Nickelony.Lsp.Provider;

/// <summary>The inputs a <see cref="WorkspaceChangeForwarder"/> is built from.</summary>
internal sealed record WorkspaceChangeForwarderContext(
	Func<bool> CanForwardAccessor,
	ProviderLifetime Disposal,
	Func<CancellationToken, Task<bool>> EnsureConnectionStartedAsync,
	Action<WorkspaceChangeForwardingFailure>? LogForwardingFailure = null,
	Action<IReadOnlyList<FileChange>>? ReportOverflow = null,
	LanguageServerFeatureProviderOptions? Options = null,
	int MaxBufferedPaths = WorkspaceChangeForwarder.DefaultMaxBufferedPaths
);
