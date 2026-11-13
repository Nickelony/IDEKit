using Nickelony.CodeKit.LanguageFeatures.Diagnostics;

namespace Nickelony.Lsp.Provider;

public sealed partial class CompositeLanguageServerFeatureProvider
{
	/// <inheritdoc/>
	public event EventHandler<StartupFailedEventArgs>? StartupFailed;

	/// <inheritdoc/>
	public event EventHandler<WorkspaceFileWatchFailedEventArgs>? WorkspaceFileWatchFailed;

	/// <inheritdoc/>
	public event EventHandler? CapabilitiesChanged;

	/// <inheritdoc/>
	/// <remarks>
	/// The event carries the diagnostics that every member that serves the document holds, in member order, not only those of the member
	/// that raised it.
	/// </remarks>
	public event EventHandler<DiagnosticsUpdatedEventArgs>? DiagnosticsUpdated;

	/// <inheritdoc/>
	/// <remarks>
	/// The event carries the tokens that <see cref="GetSemanticTokens"/> holds for the document after the change of the member that raised it.
	/// </remarks>
	public event EventHandler<SemanticTokensUpdatedEventArgs>? SemanticTokensUpdated;

	/// <inheritdoc/>
	/// <remarks>
	/// The snapshot merges the snapshots of the members: a flag is set when a member sets it, and a list of characters joins the lists of the members
	/// without a repeat.
	/// </remarks>
	public LanguageServerFeatureProviderCapabilities Capabilities => CapabilitiesMerger.Merge(HeldCapabilities());

	/// <inheritdoc/>
	/// <remarks>
	/// The diagnostics of the members that serve the document, in member order.
	/// </remarks>
	public IReadOnlyList<Diagnostic> GetDiagnostics(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);
		return [.. _set.Targets(documentUri, offers: null).SelectMany(member => member.GetDiagnostics(documentUri))];
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The tokens of the first member that serves the document and holds some for it, which keep the legend of that member, because two legends
	/// do not merge.
	/// </remarks>
	public SemanticTokensSnapshot GetSemanticTokens(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri, offers: null))
		{
			SemanticTokensSnapshot snapshot = member.GetSemanticTokens(documentUri);

			if (snapshot.Tokens.Count > 0)
				return snapshot;
		}

		return SemanticTokensSnapshot.Empty;
	}

	/// <inheritdoc/>
	public async Task RequestSemanticTokensForRangeAsync(DocumentUri documentUri, int startOffset, int endOffset, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		await _set.CollectAsync(
				documentUri,
				offers: static capabilities => capabilities.SupportsSemanticTokensRange,

				ask: async member =>
				{
					await member.RequestSemanticTokensForRangeAsync(documentUri, startOffset, endOffset, cancellationToken).ConfigureAwait(false);
					return true;
				},

				fallback: false,
				cancellationToken
			)
			.ConfigureAwait(false);
	}

	private IReadOnlyList<LanguageServerFeatureProviderCapabilities> HeldCapabilities() =>
		[.. _set.Members.Select(static member => member.Capabilities)];

	private void Subscribe(ILanguageServerFeatureProvider member)
	{
		member.StartupFailed += HandleStartupFailed;
		member.WorkspaceFileWatchFailed += HandleWorkspaceFileWatchFailed;
		member.CapabilitiesChanged += HandleCapabilitiesChanged;
		member.DiagnosticsUpdated += HandleDiagnosticsUpdated;
		member.SemanticTokensUpdated += HandleSemanticTokensUpdated;
	}

	private void Unsubscribe(ILanguageServerFeatureProvider member)
	{
		member.StartupFailed -= HandleStartupFailed;
		member.WorkspaceFileWatchFailed -= HandleWorkspaceFileWatchFailed;
		member.CapabilitiesChanged -= HandleCapabilitiesChanged;
		member.DiagnosticsUpdated -= HandleDiagnosticsUpdated;
		member.SemanticTokensUpdated -= HandleSemanticTokensUpdated;
	}

	private void HandleStartupFailed(object? sender, StartupFailedEventArgs eventArgs) => StartupFailed?.Invoke(this, eventArgs);

	private void HandleWorkspaceFileWatchFailed(object? sender, WorkspaceFileWatchFailedEventArgs eventArgs) =>
		WorkspaceFileWatchFailed?.Invoke(this, eventArgs);

	private void HandleCapabilitiesChanged(object? sender, EventArgs eventArgs) => CapabilitiesChanged?.Invoke(this, eventArgs);

	private void HandleDiagnosticsUpdated(object? sender, DiagnosticsUpdatedEventArgs eventArgs)
	{
		if (_set.IsClosed || DiagnosticsUpdated is not { } handlers)
			return;

		// The raising member sent its list with the event, and the others are read as they stand.
		var merged = new List<Diagnostic>();

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			if (ReferenceEquals(member, sender))
				merged.AddRange(eventArgs.Diagnostics);
			else if (_set.Serves(member, eventArgs.DocumentUri))
				merged.AddRange(member.GetDiagnostics(eventArgs.DocumentUri));
		}

		handlers.Invoke(this, new DiagnosticsUpdatedEventArgs(eventArgs.DocumentUri, merged));
	}

	private void HandleSemanticTokensUpdated(object? sender, SemanticTokensUpdatedEventArgs eventArgs)
	{
		if (_set.IsClosed || SemanticTokensUpdated is not { } handlers)
			return;

		SemanticTokensSnapshot snapshot = GetSemanticTokens(eventArgs.DocumentUri);

		handlers.Invoke(this, new SemanticTokensUpdatedEventArgs(eventArgs.DocumentUri, snapshot.Tokens, snapshot.Version));
	}
}
