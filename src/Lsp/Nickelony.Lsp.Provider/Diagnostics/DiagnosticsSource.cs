using System.Collections.ObjectModel;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Produces a language-server session's diagnostics from the payloads the server publishes and from the pull requests
/// the provider sends.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A published payload and a pulled report share one mapping and caching path, so both reach
/// <see cref="DiagnosticsChanged"/> through the mapping policy the provider supplies.
/// </description>
/// </item>
/// <item>
/// <description>
/// The pull side is a <see cref="DiagnosticsPullCoordinator"/>, which runs only against a server that advertises
/// pull diagnostics.
/// </description>
/// </item>
/// <item>
/// <description>
/// A payload for a document that nothing tracks is dropped,
/// unless <see cref="LanguageServerFeatureProviderOptions.ReportWorkspaceDiagnostics"/> asks for it: it then reaches
/// <see cref="WorkspaceDiagnosticsChanged"/> through a <see cref="WorkspaceDiagnosticsStore"/>, with the positions
/// the server gave.
/// </description>
/// </item>
/// <item>
/// <description>
/// A <see cref="WorkspaceDiagnosticsRunner"/> feeds the same store from a server
/// that answers <c>workspace/diagnostic</c>.
/// </description>
/// </item>
/// <item>
/// <description>
/// The store also keeps the result id of each pulled report, so a document that the provider starts to track
/// loses its diagnostics and its result id in one step, and the next pull after the host closes it asks the server
/// for a full report.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class DiagnosticsSource : IDiagnosticsSource, IWorkspaceDiagnosticsSource, IServerPayloadRefresher
{
	private readonly ProviderContext _context;
	private readonly ProviderEvents _events;
	private readonly RelatedInformationContext _relatedInformation;
	private readonly DiagnosticMappingPolicy? _diagnosticMappingPolicy;
	private readonly WorkspaceDiagnosticsStore _workspaceDiagnostics;
	private readonly WorkspaceDiagnosticsRunner _workspaceRunner;

	/// <param name="context">The client, the tracked documents and the logger the provider shares.</param>
	/// <param name="requestRunner">
	/// The runner that sends each pull request under the timeout and restart policy.
	/// </param>
	/// <param name="diagnosticMappingPolicy">
	/// The language-specific mapping rules, or <see langword="null"/> when the profile supplies none and every payload
	/// is dropped.
	/// </param>
	/// <param name="scheduler">The scheduler whose active context a detached pull must not inherit.</param>
	/// <param name="events">The events that raise <see cref="DiagnosticsChanged"/>.</param>
	internal DiagnosticsSource(
		ProviderContext context,
		RequestRunner requestRunner,
		DiagnosticMappingPolicy? diagnosticMappingPolicy,
		DocumentOperationScheduler scheduler,
		ProviderEvents events
	)
	{
		_context = context;
		_events = events;

		_relatedInformation = new RelatedInformationContext(
			context.Options.FileUriAuthority,
			context.PositionMapper,
			context.Options.IdentityPolicy.Comparer
		);

		_diagnosticMappingPolicy = diagnosticMappingPolicy;
		_workspaceDiagnostics = new WorkspaceDiagnosticsStore(context.Options.IdentityPolicy.Comparer);

		_workspaceRunner = new WorkspaceDiagnosticsRunner(
			context,
			requestRunner,
			isEnabled: context.Options.ReportWorkspaceDiagnostics && diagnosticMappingPolicy is not null,
			getPreviousResultIds: () => _workspaceDiagnostics.ResultIds(ConnectionGeneration),
			applyItem: ApplyWorkspaceReport
		);

		Pulls = new DiagnosticsPullCoordinator(
			context,
			requestRunner,
			scheduler,
			mapAndStore: HandlePayload,
			raiseChanged: events.RaiseDiagnosticsChanged,
			ReportUntracked
		);
	}

	/// <summary>The coordinator of the pull side, for tests that apply a report to it directly.</summary>
	internal DiagnosticsPullCoordinator Pulls { get; }

	/// <inheritdoc/>
	public event EventHandler<DiagnosticsChangedEventArgs>? DiagnosticsChanged
	{
		add => _events.DiagnosticsChanged += value;
		remove => _events.DiagnosticsChanged -= value;
	}

	/// <inheritdoc/>
	public event EventHandler<WorkspaceDiagnosticsChangedEventArgs>? WorkspaceDiagnosticsChanged
	{
		add => _events.WorkspaceDiagnosticsChanged += value;
		remove => _events.WorkspaceDiagnosticsChanged -= value;
	}

	/// <inheritdoc/>
	public IReadOnlyDictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>> GetWorkspaceDiagnostics()
	{
		if (_context.Disposal.IsDisposed)
			return new Dictionary<DocumentUri, IReadOnlyList<WorkspaceDiagnostic>>();

		return _workspaceDiagnostics.Snapshot();
	}

	/// <inheritdoc/>
	public DiagnosticsSnapshot GetDiagnostics(DocumentUri documentUri)
	{
		if (_context.Disposal.IsDisposed)
			return DiagnosticsSnapshot.Empty;

		if (!_context.AcceptsDocument(documentUri, "Diagnostics read"))
			return DiagnosticsSnapshot.Empty;

		return _context.Documents.GetDiagnostics(documentUri);
	}

	/// <summary>Queues a pull-diagnostics request for a document that was synchronized or reopened.</summary>
	/// <param name="document">The synchronized tracked document snapshot.</param>
	public void Trigger(MirroredDocumentSnapshot document)
	{
		ForgetWorkspaceDiagnostics(document.HostDocumentUri);

		// Without a policy every answer is dropped, so a pull would cost the server a request for nothing.
		if (_diagnosticMappingPolicy is not null)
			Pulls.Trigger(document);
	}

	/// <summary>
	/// Pulls the diagnostics of every open document after a pull-only server asks the client to re-pull.
	/// </summary>
	/// <param name="sender">The client that raised the event.</param>
	/// <param name="e">The event arguments.</param>
	public void HandleRefreshRequested(object? sender, EventArgs e)
	{
		if (_diagnosticMappingPolicy is not null)
			Pulls.RequestRefresh();

		_workspaceRunner.Restart();
	}

	/// <summary>
	/// Drops the workspace diagnostics of the connections that ended, and starts the pull of the workspace diagnostics
	/// when the server supports it and none runs on the current connection.
	/// </summary>
	/// <param name="sender">The provider that raised the event.</param>
	/// <param name="e">The event arguments.</param>
	/// <remarks>
	/// A restarted server reports afresh and says nothing of a file it does not analyze now, so what the connection
	/// before it reported is announced as the empty set. The store compares each entry with the connection
	/// that stored it, so what the new connection already reported stays.
	/// </remarks>
	internal void HandleCapabilitiesChanged(object? sender, EventArgs e)
	{
		foreach (DocumentUri ended in _workspaceDiagnostics.RemoveEndedSessions(ConnectionGeneration))
			_events.RaiseWorkspaceDiagnosticsChanged(ended, []);

		_workspaceRunner.EnsureStarted();
	}

	private long ConnectionGeneration => _context.Client?.ConnectionGeneration ?? 0;

	/// <summary>
	/// Raises <see cref="DiagnosticsChanged"/> with the diagnostics cached for a document that is renamed to a new URI.
	/// </summary>
	/// <param name="documentUri">The URI the document is renamed to.</param>
	public void RaiseChangedForRename(DocumentUri documentUri)
	{
		DiagnosticsSnapshot cached = _context.Documents.GetDiagnostics(documentUri);
		_events.RaiseDiagnosticsChanged(_context.Documents.GetHostDocumentUri(documentUri), cached.Diagnostics, cached.Version);
	}

	/// <summary>
	/// Raises <see cref="DiagnosticsChanged"/> with no diagnostics for a document whose record closed.
	/// </summary>
	/// <param name="documentUri">The URI the host used for the document.</param>
	internal void RaiseDropped(DocumentUri documentUri) => _events.RaiseDiagnosticsChanged(documentUri, [], version: null);

	/// <summary>Cancels the in-flight pull for one document and drops the result id threaded for it.</summary>
	/// <param name="documentUri">The document.</param>
	public void Cancel(DocumentUri documentUri) => Pulls.Cancel(documentUri);

	/// <summary>Cancels every in-flight pull and drops every threaded result id.</summary>
	public void CancelAll()
	{
		Pulls.CancelAll();
		_workspaceRunner.Cancel();
	}

	/// <summary>
	/// Maps and stores the diagnostics a server published, then raises <see cref="DiagnosticsChanged"/>
	/// for the document.
	/// </summary>
	/// <param name="sender">The client that raised the event.</param>
	/// <param name="eventArgs">The published payload.</param>
	internal void HandlePublished(object? sender, DiagnosticsPublishedEventArgs eventArgs)
	{
		if (_context.Disposal.IsDisposed)
			return;

		PublishDiagnosticsParams parameters = eventArgs.Parameters;

		// The URI only selects a tracked document and is never opened, so a document on a network share keeps its diagnostics.
		if (!DocumentUri.TryParse(parameters.Uri, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? documentUri))
		{
			_context.Logger.LogDebug(
				"{DisplayName} diagnostics for URI '{Uri}' could not be read as a document URI.",
				_context.ProviderDisplayName,
				_context.CutServerText(parameters.Uri)
			);

			return;
		}

		MirroredDocumentSnapshot? document = _context.Documents.GetDocumentSnapshot(documentUri);

		// Without a tracked snapshot there is no synchronized content to map the diagnostics to document offsets, and reading the file from disk
		// on the LSP read loop for it is wasteful, so a payload for such a document keeps the positions the server gave, or it is dropped.
		if (document is null)
		{
			ReportUntracked(parameters.Uri, parameters.Diagnostics);
			return;
		}

		ForgetWorkspaceDiagnostics(document.HostDocumentUri);

		IReadOnlyList<Diagnostic>? diagnostics = HandlePayload(parameters, document);

		if (_context.Disposal.IsDisposed || diagnostics is null)
			return;

		_events.RaiseDiagnosticsChanged(document.HostDocumentUri, diagnostics, HostVersionOf(document));
	}

	/// <summary>
	/// Reports the diagnostics a server sent for a document that nothing tracks, when the options ask for them.
	/// </summary>
	/// <param name="uriText">The URI of the document as the server sent it.</param>
	/// <param name="payloads">The diagnostics the server sent for it, or <see langword="null"/> for none.</param>
	/// <remarks>
	/// The document is named by the URI the server sent, parsed under the provider's file URI authority policy,
	/// because the host receives it as the identity of a file it may open. A set equal to the stored
	/// one raises nothing.
	/// </remarks>
	private void ReportUntracked(string? uriText, IReadOnlyList<DiagnosticPayload>? payloads)
	{
		if (!_context.Options.ReportWorkspaceDiagnostics || _diagnosticMappingPolicy is null)
			return;

		if (
			!DocumentUri.TryParse(uriText, _context.Options.FileUriAuthority, out DocumentUri? documentUri)
			|| !_context.AcceptsDocument(documentUri, "Workspace diagnostics")
		)
		{
			return;
		}

		ApplyUntracked(documentUri, payloads, resultId: null);
	}

	/// <summary>Stores and announces the report that a workspace pull carries for one document.</summary>
	/// <param name="item">The report, whose URI is the server's.</param>
	/// <remarks>
	/// A document that the provider tracks has a snapshot to map offsets against, and the pull
	/// of that document reports it, so its entry is forgotten. An unchanged report keeps the stored diagnostics
	/// and takes the new result id.
	/// </remarks>
	private void ApplyWorkspaceReport(WorkspaceDocumentDiagnosticReportPayload item)
	{
		if (item.Uri is not { } uriText || !DocumentUri.TryParse(uriText, _context.Options.FileUriAuthority, out DocumentUri? documentUri))
			return;

		if (!_context.AcceptsDocument(documentUri, "Workspace diagnostics"))
			return;

		if (_context.Documents.GetDocumentSnapshot(documentUri) is not null)
		{
			ForgetWorkspaceDiagnostics(documentUri);
			return;
		}

		PreviousResultIdPayload? resultId = item.ResultId is { Length: > 0 } value ? new PreviousResultIdPayload(uriText, value) : null;

		if (item.IsFull)
			ApplyUntracked(documentUri, item.Items, resultId);
		else if (item.IsUnchanged && resultId is { } unchangedId)
			_workspaceDiagnostics.KeepDiagnostics(documentUri, unchangedId, ConnectionGeneration);
	}

	/// <summary>Maps the diagnostics of a document that nothing tracks, stores them and announces a change.</summary>
	/// <param name="documentUri">The document, named as the server named it.</param>
	/// <param name="payloads">The diagnostics the server reported for it, or <see langword="null"/> for none.</param>
	/// <param name="resultId">
	/// The result id of the report, or <see langword="null"/> for a publication or a report without one.
	/// </param>
	private void ApplyUntracked(DocumentUri documentUri, IReadOnlyList<DiagnosticPayload>? payloads, PreviousResultIdPayload? resultId)
	{
		if (_diagnosticMappingPolicy is not { } policy)
			return;

		ReadOnlyCollection<WorkspaceDiagnostic> diagnostics = WorkspaceDiagnosticsParser.Parse(
			payloads,
			policy,
			documentUri,
			relatedInformation: _relatedInformation
		);

		if (_workspaceDiagnostics.Replace(documentUri, diagnostics, ConnectionGeneration, resultId))
			_events.RaiseWorkspaceDiagnosticsChanged(documentUri, diagnostics);
	}

	/// <summary>
	/// Drops the workspace diagnostics and the result id of a document the host now tracks,
	/// and announces the empty set.
	/// </summary>
	/// <param name="documentUri">The document, in any spelling the identity treats as the stored one.</param>
	/// <remarks>
	/// The empty set names the document by the URI it is stored under, which is the one the event that listed
	/// it carried.
	/// </remarks>
	private void ForgetWorkspaceDiagnostics(DocumentUri documentUri)
	{
		if (_workspaceDiagnostics.Remove(documentUri) is { } listed)
			_events.RaiseWorkspaceDiagnosticsChanged(listed, []);
	}

	/// <summary>
	/// Maps a payload for a tracked document with the provider's policy and stores it, containing a fault
	/// of that policy.
	/// </summary>
	/// <returns>
	/// The diagnostics to raise, or <see langword="null"/> when the payload is dropped:
	/// <list type="bullet">
	/// <item><description>The provider supplies no policy.</description></item>
	/// <item><description>The payload could not be parsed, or it is stale for the tracked version.</description></item>
	/// <item><description>The provider is disposed.</description></item>
	/// <item><description>A newer payload superseded it before it was stored.</description></item>
	/// </list>
	/// </returns>
	/// <remarks>
	/// The returned list is the owned immutable snapshot the tracker caches, so it stays valid after the call returns.
	/// </remarks>
	private IReadOnlyList<Diagnostic>? HandlePayload(PublishDiagnosticsParams parameters, MirroredDocumentSnapshot document)
	{
		return CallbackContainment.RunOrDefault<IReadOnlyList<Diagnostic>?>(
			callback: () => MapAndStorePayload(parameters, document),
			fallbackValue: null,

			reportFault: exception =>
				_context.Logger.LogWarning(
					exception,
					"The diagnostics payload handling hook failed for the {DisplayName} provider; the failure is contained.",
					_context.ProviderDisplayName
				)
		);
	}

	/// <summary>
	/// Returns the number the host gave the text of a tracked snapshot, which is the text a payload accepted
	/// for it describes.
	/// </summary>
	/// <remarks>
	/// A payload is accepted only when it names the snapshot's version or none, and the store
	/// fences it against that version, so the host's number of the snapshot is the number of the text the diagnostics
	/// were computed for, also for a server that states no version.
	/// </remarks>
	private long? HostVersionOf(MirroredDocumentSnapshot document) => _context.Documents.GetVersionNumber(document.DocumentUri, document.Version);

	private ReadOnlyCollection<Diagnostic>? MapAndStorePayload(PublishDiagnosticsParams parameters, MirroredDocumentSnapshot document)
	{
		if (_diagnosticMappingPolicy is not { } policy)
			return null;

		if (
			!DiagnosticsParser.TryParse(
				parameters,
				documentUri: document.DocumentUri,
				content: document.Content,
				documentVersion: document.Version,
				policy,
				lineTerminators: _context.LineTerminatorOperations,
				out ParsedDiagnostics? publishedDiagnostics,
				relatedInformation: _relatedInformation
			)
		)
		{
			_context.Logger.LogDebug(
				"{DisplayName} diagnostics payload for '{DocumentUri}' was stale for the tracked document version and was dropped.",
				_context.ProviderDisplayName,
				document.DocumentUri
			);

			return null;
		}

		if (_context.Disposal.IsDisposed)
			return null;

		if (
			!_context.Documents.TryStoreDiagnostics(
				publishedDiagnostics,
				expectedDocumentVersion: document.Version,
				sourceContent: document.Content,
				hostVersion: HostVersionOf(document)
			)
		)
		{
			_context.Logger.LogDebug(
				"{DisplayName} diagnostics payload for '{DocumentUri}' was superseded before it could be stored and was dropped.",
				_context.ProviderDisplayName,
				document.DocumentUri
			);

			return null;
		}

		return publishedDiagnostics.Diagnostics;
	}
}
