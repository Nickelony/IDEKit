namespace Nickelony.Lsp.Provider;

/// <summary>The inputs a <see cref="WorkspaceChangeForwarder"/> is built from.</summary>
/// <param name="CanForwardAccessor">Reports whether forwarding attempts are currently allowed.</param>
/// <param name="Disposal">The disposal of the owner, whose start stops forwarding.</param>
/// <param name="EnsureConnectionStartedAsync">Ensures the connection is running before forwarding.</param>
/// <param name="LogForwardingFailure">Logs forwarding failures together with batch context.</param>
/// <param name="ReportOverflow">
/// Receives the buffered changes when the buffer passes its path limit, or <see langword="null"/> to buffer without a limit.
/// </param>
/// <param name="Options">
/// The provider options whose path comparison decides which paths coalesce into one change, or <see langword="null"/> for the defaults.
/// </param>
/// <param name="MaxBufferedPaths">The number of distinct buffered paths past which the buffer collapses into the overflow hook.</param>
internal sealed record WorkspaceChangeForwarderContext(
	Func<bool> CanForwardAccessor,
	ProviderLifetime Disposal,
	Func<CancellationToken, Task<bool>> EnsureConnectionStartedAsync,
	Action<WorkspaceChangeForwardingFailure>? LogForwardingFailure = null,
	Action<IReadOnlyList<FileChange>>? ReportOverflow = null,
	LanguageServerFeatureProviderOptions? Options = null,
	int MaxBufferedPaths = WorkspaceChangeForwarder.DefaultMaxBufferedPaths
);
