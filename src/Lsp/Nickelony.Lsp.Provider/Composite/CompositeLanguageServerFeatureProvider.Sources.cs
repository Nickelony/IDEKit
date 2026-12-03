using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.CodeKit.LanguageFeatures.Refresh;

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
	/// The event carries the diagnostics that every member that serves the document holds, in member order,
	/// not only those of the member that raised it, and the version that <see cref="GetDiagnostics"/> describes.
	/// </remarks>
	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged;

	/// <inheritdoc/>
	/// <remarks>
	/// The event carries the tokens that <see cref="GetSemanticTokens"/> holds for the document after the change
	/// of the member that raised it.
	/// </remarks>
	public event EventHandler<SemanticTokensChangedEventArgs>? SemanticTokensChanged;

	/// <inheritdoc/>
	/// <remarks>
	/// The event carries the diagnostics that every member that serves the document holds for it, in member order,
	/// not only those of the member that raised it.
	/// </remarks>
	public event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged;

	/// <inheritdoc/>
	/// <remarks>
	/// The event is raised with the composite as sender when a member asks for a refresh, with the feature it names.
	/// </remarks>
	public event EventHandler<FeatureRefreshRequestedEventArgs>? FeatureRefreshRequested;

	/// <inheritdoc/>
	/// <remarks>
	/// The snapshot merges the snapshots of the members: a flag is set when a member sets it, and a list of characters
	/// joins the lists of the members without a repeat.
	/// </remarks>
	public LanguageServerFeatureProviderCapabilities Capabilities => CapabilitiesMerger.Merge(HeldCapabilities());

	/// <inheritdoc/>
	/// <remarks>
	/// The diagnostics of the members that serve the document, in member order.
	/// The version is the oldest one that the members state, because a member that computed its set for older
	/// text makes the merged set describe that text too; it is <see langword="null"/> when a member that holds
	/// diagnostics states none. A member that holds no diagnostics and states no version says nothing about the text.
	/// </remarks>
	public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		List<DiagnosticsSnapshot> snapshots = [.. _set.Targets(documentUri, offers: null).Select(member => member.GetDiagnostics(documentUri))];

		return new DiagnosticsSnapshot([.. snapshots.SelectMany(snapshot => snapshot.Diagnostics)], MergeVersions(snapshots));
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The diagnostics of the members, in member order, under each document that a member that serves it lists.
	/// A document that no member holds diagnostics for is not listed.
	/// </remarks>
	public IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics()
	{
		var merged = new Dictionary<DocumentUri, List<WorkspaceDiagnostic>>();

		foreach (ILanguageServerFeatureProvider member in _set.Targets(documentUri: null, offers: null))
		{
			foreach ((DocumentUri documentUri, IReadOnlyList<WorkspaceDiagnostic> diagnostics) in member.GetWorkspaceDiagnostics())
			{
				if (diagnostics.Count == 0 || !_set.Serves(member, documentUri))
					continue;

				if (!merged.TryGetValue(documentUri, out List<WorkspaceDiagnostic>? list))
					merged[documentUri] = list = [];

				list.AddRange(diagnostics);
			}
		}

		return merged.ToDictionary(static pair => pair.Key, static pair => (IReadOnlyList<WorkspaceDiagnostic>)pair.Value.AsReadOnly());
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The tokens of the first member that serves the document and holds some for it, which keep the legend
	/// of that member, because two legends do not merge.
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
	public async Task RequestSemanticTokensForRangeAsync(
		DocumentUri documentUri,
		int startOffset,
		int endOffset,
		CancellationToken cancellationToken = default
	)
	{
		ArgumentNullException.ThrowIfNull(documentUri);

		await _set.CollectAsync(
				documentUri,
				offers: static capabilities => capabilities.SupportsSemanticTokensRange,

				askAsync: async member =>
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
		member.DiagnosticsChanged += HandleDiagnosticsChanged;
		member.SemanticTokensChanged += HandleSemanticTokensChanged;
		member.WorkspaceDiagnosticsChanged += HandleWorkspaceDiagnosticsChanged;
		member.FeatureRefreshRequested += HandleFeatureRefreshRequested;
	}

	private void Unsubscribe(ILanguageServerFeatureProvider member)
	{
		member.StartupFailed -= HandleStartupFailed;
		member.WorkspaceFileWatchFailed -= HandleWorkspaceFileWatchFailed;
		member.CapabilitiesChanged -= HandleCapabilitiesChanged;
		member.DiagnosticsChanged -= HandleDiagnosticsChanged;
		member.SemanticTokensChanged -= HandleSemanticTokensChanged;
		member.WorkspaceDiagnosticsChanged -= HandleWorkspaceDiagnosticsChanged;
		member.FeatureRefreshRequested -= HandleFeatureRefreshRequested;
	}

	private void HandleStartupFailed(object? sender, StartupFailedEventArgs eventArgs) => StartupFailed?.Invoke(this, eventArgs);

	private void HandleWorkspaceFileWatchFailed(object? sender, WorkspaceFileWatchFailedEventArgs eventArgs) =>
		WorkspaceFileWatchFailed?.Invoke(this, eventArgs);

	private void HandleCapabilitiesChanged(object? sender, EventArgs eventArgs) => CapabilitiesChanged?.Invoke(this, eventArgs);

	private void HandleFeatureRefreshRequested(object? sender, FeatureRefreshRequestedEventArgs eventArgs)
	{
		if (!_set.IsClosed)
			FeatureRefreshRequested?.Invoke(this, eventArgs);
	}

	private void HandleWorkspaceDiagnosticsChanged(object? sender, WorkspaceDiagnosticsChangedEventArgs eventArgs)
	{
		if (_set.IsClosed || WorkspaceDiagnosticsChanged is not { } handlers)
			return;

		// The raising member sent its list with the event, and the others are read as they stand.
		var merged = new List<WorkspaceDiagnostic>();

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			if (!_set.Serves(member, eventArgs.DocumentUri))
				continue;

			if (ReferenceEquals(member, sender))
				merged.AddRange(eventArgs.Diagnostics);
			else if (member.GetWorkspaceDiagnostics().TryGetValue(eventArgs.DocumentUri, out IReadOnlyList<WorkspaceDiagnostic>? held))
				merged.AddRange(held);
		}

		handlers.Invoke(this, new WorkspaceDiagnosticsChangedEventArgs(eventArgs.DocumentUri, merged));
	}

	private void HandleDiagnosticsChanged(object? sender, DiagnosticsChangedEventArgs eventArgs)
	{
		if (_set.IsClosed || DiagnosticsChanged is not { } handlers)
			return;

		// The raising member sent its set with the event, and the others are read as they stand.
		var merged = new List<Diagnostic>();
		var snapshots = new List<DiagnosticsSnapshot>();

		foreach (ILanguageServerFeatureProvider member in _set.Members)
		{
			if (!_set.Serves(member, eventArgs.DocumentUri))
				continue;

			if (ReferenceEquals(member, sender))
			{
				merged.AddRange(eventArgs.Diagnostics);
				snapshots.Add(new DiagnosticsSnapshot(eventArgs.Diagnostics, eventArgs.Version));
			}
			else
			{
				DiagnosticsSnapshot snapshot = member.GetDiagnostics(eventArgs.DocumentUri);

				merged.AddRange(snapshot.Diagnostics);
				snapshots.Add(snapshot);
			}
		}

		handlers.Invoke(this, new DiagnosticsChangedEventArgs(eventArgs.DocumentUri, merged, MergeVersions(snapshots)));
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

	private void HandleSemanticTokensChanged(object? sender, SemanticTokensChangedEventArgs eventArgs)
	{
		if (_set.IsClosed || SemanticTokensChanged is not { } handlers)
			return;

		SemanticTokensSnapshot snapshot = GetSemanticTokens(eventArgs.DocumentUri);

		handlers.Invoke(this, new SemanticTokensChangedEventArgs(eventArgs.DocumentUri, snapshot.Tokens, snapshot.Version));
	}
}
