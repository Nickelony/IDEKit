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
	/// that raised it, and the version that <see cref="GetDiagnosticsSnapshot"/> describes.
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
	/// The diagnostics of the members that serve the document, in member order. The version is the oldest one that the members state,
	/// because a member that computed its set for older text makes the merged set describe that text too; it is <see langword="null"/> when a member
	/// that holds diagnostics states none. A member that holds no diagnostics and states no version says nothing about the text.
	/// </remarks>
	public DiagnosticsSnapshot GetDiagnosticsSnapshot(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		List<DiagnosticsSnapshot> snapshots = [.. _set.Targets(documentUri, offers: null).Select(member => member.GetDiagnosticsSnapshot(documentUri))];

		return new DiagnosticsSnapshot([.. snapshots.SelectMany(snapshot => snapshot.Diagnostics)], MergeVersions(snapshots));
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

		// The raising member sent its set with the event, and the others are read as they stand.
		var merged = new List<Diagnostic>();
		var snapshots = new List<DiagnosticsSnapshot>();

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			if (ReferenceEquals(member, sender))
			{
				merged.AddRange(eventArgs.Diagnostics);
				snapshots.Add(new DiagnosticsSnapshot(eventArgs.Diagnostics, eventArgs.Version));
			}
			else if (_set.Serves(member, eventArgs.DocumentUri))
			{
				DiagnosticsSnapshot snapshot = member.GetDiagnosticsSnapshot(eventArgs.DocumentUri);

				merged.AddRange(snapshot.Diagnostics);
				snapshots.Add(snapshot);
			}
		}

		handlers.Invoke(this, new DiagnosticsUpdatedEventArgs(eventArgs.DocumentUri, merged, MergeVersions(snapshots)));
	}

	private static long? MergeVersions(IEnumerable<DiagnosticsSnapshot> snapshots)
	{
		long? oldest = null;

		foreach (DiagnosticsSnapshot snapshot in snapshots)
		{
			if (snapshot.Version is not { } version)
			{
				// A member that holds diagnostics and states no version leaves the merged set unnumbered, and one that holds none says nothing.
				if (snapshot.Diagnostics.Count > 0)
					return null;

				continue;
			}

			oldest = oldest is { } known ? Math.Min(known, version) : version;
		}

		return oldest;
	}

	private void HandleSemanticTokensUpdated(object? sender, SemanticTokensUpdatedEventArgs eventArgs)
	{
		if (_set.IsClosed || SemanticTokensUpdated is not { } handlers)
			return;

		SemanticTokensSnapshot snapshot = GetSemanticTokens(eventArgs.DocumentUri);

		handlers.Invoke(this, new SemanticTokensUpdatedEventArgs(eventArgs.DocumentUri, snapshot.Tokens, snapshot.Version));
	}
}
