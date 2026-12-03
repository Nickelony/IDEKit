using System.Collections.Concurrent;
using Nickelony.CodeKit.LanguageFeatures.Diagnostics;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Pulls the diagnostics of tracked documents from a server that advertises pull diagnostics, and applies the reports
/// it answers with.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A pull runs only against a server that advertises pull diagnostics, because a push server would receive a request
/// it never advertised.
/// </description>
/// </item>
/// <item>
/// <description>A new pull for a document supersedes the previous one, and disposal drains them all.</description>
/// </item>
/// <item>
/// <description>
/// Each document keeps the last result id its report carried, so the next pull can answer an unchanged document
/// without resending its diagnostics. The coordinator drops a document's id when its server copy goes away.
/// </description>
/// </item>
/// <item>
/// <description>
/// A server that registers several pull sources is pulled once per identifier, all at once, and each report is applied
/// as it arrives, so the quick source shows before the slow one.
/// </description>
/// </item>
/// <item>
/// <description>
/// A document keeps the result id and the last full report of each source, and the diagnostics it shows are the reports
/// of all its sources together.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class DiagnosticsPullCoordinator
{
	private readonly ProviderContext _context;
	private readonly RequestRunner _requestRunner;
	private readonly DocumentOperationScheduler _scheduler;
	private readonly Func<PublishDiagnosticsParams, MirroredDocumentSnapshot, IReadOnlyList<Diagnostic>?> _mapAndStore;
	private readonly Action<DocumentUri, IReadOnlyList<Diagnostic>, long?> _raiseChanged;
	private readonly Action<string, IReadOnlyList<DiagnosticPayload>?> _reportUntracked;

	// Runs the superseding per-document pulls: a new pull for a document cancels the previous one, and disposal drains
	// them all.
	private readonly PerDocumentRequestCoordinator _requests;

	// The last resultId and full report of each source of each document, threaded back as previousResultId so a pull-only server
	// can answer with an unchanged report. A missing entry sends the next pull without a previousResultId, so the server answers with a full report.
	private readonly ConcurrentDictionary<DocumentUri, DocumentPullState> _sources;

	/// <param name="context">The client, the tracked documents and the logger the provider shares.</param>
	/// <param name="requestRunner">
	/// The runner that sends each pull request under the timeout and restart policy.
	/// </param>
	/// <param name="scheduler">The scheduler whose active context a detached pull must not inherit.</param>
	/// <param name="mapAndStore">
	/// Maps a payload for a tracked document with the provider's policy and stores it, and returns the diagnostics
	/// to raise or <see langword="null"/> when the payload is dropped.
	/// </param>
	/// <param name="raiseChanged">
	/// Raises the update event for a document with its diagnostics and the number the host gave the text
	/// they were computed for.
	/// </param>
	/// <param name="reportUntracked">
	/// Reports the diagnostics of a related document that nothing tracks, given its URI
	/// as the server sent it, for a host that asks for them.
	/// </param>
	internal DiagnosticsPullCoordinator(
		ProviderContext context,
		RequestRunner requestRunner,
		DocumentOperationScheduler scheduler,
		Func<PublishDiagnosticsParams, MirroredDocumentSnapshot, IReadOnlyList<Diagnostic>?> mapAndStore,
		Action<DocumentUri, IReadOnlyList<Diagnostic>, long?> raiseChanged,
		Action<string, IReadOnlyList<DiagnosticPayload>?> reportUntracked
	)
	{
		_context = context;
		_requestRunner = requestRunner;
		_scheduler = scheduler;
		_mapAndStore = mapAndStore;
		_raiseChanged = raiseChanged;
		_reportUntracked = reportUntracked;
		_sources = new ConcurrentDictionary<DocumentUri, DocumentPullState>(context.Options.IdentityPolicy.Comparer);

		_requests = new PerDocumentRequestCoordinator(
			documents: context.Documents,
			disposal: context.Disposal,
			maxConcurrentRequests: PerDocumentRequestCoordinator.DefaultMaxConcurrentRequests,
			requestKind: "diagnostics",
			cachedNoun: "diagnostics",
			providerDisplayName: context.ProviderDisplayName,
			options: context.Options,
			timeProvider: context.TimeProvider,
			logger: context.Logger
		);
	}

	/// <summary>
	/// Queues a pull-diagnostics request for a document that was synchronized or reopened, when the server
	/// is pull-only.
	/// </summary>
	/// <param name="document">The synchronized tracked document snapshot.</param>
	/// <remarks>
	/// The pull starts as <see cref="IServerPayloadRefresher.Trigger"/> describes.
	/// </remarks>
	internal void Trigger(MirroredDocumentSnapshot document)
	{
		// Only a pull-only server needs the request; a push server would receive a request it never advertised.
		if (_context.Client is not { NegotiatedCapabilities.SupportsPullDiagnostics: true })
			return;

		_scheduler.RunDetachedFromActiveContext(() =>
			_context.ObserveBackgroundTask(PullAsync(document, CancellationToken.None), "Diagnostics pull")
		);
	}

	/// <summary>
	/// Pulls the diagnostics of every open document after a pull-only server asks the client to re-pull.
	/// </summary>
	/// <remarks>
	/// A server asks for a re-pull when workspace state changed outside a document change. The fan-out mirrors
	/// the document-sync trigger but starts from the open-document snapshot.
	/// </remarks>
	internal void RequestRefresh() => _context.ObserveBackgroundTask(PullTrackedAsync(CancellationToken.None), "Diagnostics pull");

	/// <summary>Cancels the in-flight pull for one document and drops the result id threaded for it.</summary>
	/// <param name="documentUri">The document.</param>
	/// <remarks>
	/// The document has no tracked server copy the diagnostics belong to, so a later reopen must not advertise an id
	/// the server may have discarded when the document closed.
	/// </remarks>
	internal void Cancel(DocumentUri documentUri)
	{
		_sources.TryRemove(documentUri, out _);
		_requests.Cancel(documentUri);
	}

	/// <summary>Cancels every in-flight pull and drops every threaded result id.</summary>
	internal void CancelAll()
	{
		_sources.Clear();
		_requests.CancelAll();
	}

	private async Task PullTrackedAsync(CancellationToken cancellationToken)
	{
		if (_context.Disposal.IsDisposed || _context.Client is not { NegotiatedCapabilities.SupportsPullDiagnostics: true })
			return;

		await _requests.RunForOpenDocumentsAsync(PullAsync, cancellationToken).ConfigureAwait(false);
	}

	/// <summary>
	/// Pulls the diagnostics for a tracked document, superseding any in-flight pull for the same document.
	/// </summary>
	/// <param name="document">The tracked document snapshot to pull diagnostics for.</param>
	/// <param name="cancellationToken">A token that can cancel the pull.</param>
	/// <remarks>
	/// A failed round trip keeps the cached diagnostics: the last known report is a better fallback than clearing
	/// the document until the next successful pull. An unchanged report also keeps the cache, because the server
	/// reports that nothing changed since the request's <c>previousResultId</c>. A source that the server rejected
	/// is pulled again, and the sources that answered are not.
	/// </remarks>
	private async Task PullAsync(MirroredDocumentSnapshot document, CancellationToken cancellationToken)
	{
		if (_context.Client is not { NegotiatedCapabilities.SupportsPullDiagnostics: true })
			return;

		// A retry pulls only the sources that failed, so a source that answered is not asked again.
		IReadOnlyList<string?> pending = _context.Client?.NegotiatedCapabilities.PullDiagnosticIdentifiers is { Count: > 0 } stated ? stated : [null];

		RetainSources(document, pending);

		await _requests
			.RunAsync(
				document,

				async effectiveToken =>
				{
					var pulls = new List<(string? Identifier, Task<bool> Pull)>(
						pending.Select(identifier => (identifier, PullSourceAsync(document, identifier, effectiveToken)))
					);

					var failed = new List<string?>();

					// Each source applies its own report, so the first answer shows without waiting for the slowest source.
					while (pulls.Count > 0)
					{
						Task<bool> finished = await Task.WhenAny(pulls.Select(static entry => entry.Pull)).ConfigureAwait(false);
						int index = pulls.FindIndex(entry => entry.Pull == finished);

						if (!await finished.ConfigureAwait(false))
							failed.Add(pulls[index].Identifier);

						pulls.RemoveAt(index);
					}

					pending = failed;

					return failed.Count == 0;
				},

				cancellationToken
			)
			.ConfigureAwait(false);
	}

	/// <summary>Pulls one diagnostic source of a document and applies its report.</summary>
	/// <param name="document">The tracked document snapshot to pull for.</param>
	/// <param name="identifier">
	/// The identifier of the source, or <see langword="null"/> for the source that states none.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the pull.</param>
	/// <returns>
	/// <see langword="false"/> when the server rejected the request and the coordinator should pull
	/// this source again; otherwise, <see langword="true"/>.
	/// </returns>
	/// <remarks>
	/// A pull that timed out is not pulled again, because the next change or refresh asks anyway and a server
	/// that is slow answers a second request no sooner. A <see langword="null"/> answer is final.
	/// </remarks>
	private async Task<bool> PullSourceAsync(MirroredDocumentSnapshot document, string? identifier, CancellationToken cancellationToken)
	{
		RequestAttemptResult<DocumentDiagnosticReportPayload?> result = await SendRequestAsync(document, identifier, cancellationToken)
			.ConfigureAwait(false);

		if (_context.Disposal.IsDisposed || cancellationToken.IsCancellationRequested)
			return true;

		if (result.Outcome != RequestAttemptOutcome.Succeeded)
			return result.Outcome == RequestAttemptOutcome.TimedOut;

		if (result.Response is { } report)
			ApplyReport(document, identifier, report);

		return true;
	}

	private Task<RequestAttemptResult<DocumentDiagnosticReportPayload?>> SendRequestAsync(
		MirroredDocumentSnapshot document,
		string? identifier,
		CancellationToken cancellationToken
	)
	{
		// The parameters are built at each send, so an attempt that the runner repeats on a new session carries the result id of that session
		// and not the one of the session that ended.
		return _requestRunner.SendClassifiedAsync(
			new ServerRequest<DocumentDiagnosticReportPayload?>(
				LspMethodNames.DocumentDiagnostic,

				(client, token) =>
					LanguageServerClientExtensions.RequestDocumentDiagnosticAsync(
						client,

						new DocumentDiagnosticParams(
							new TextDocumentIdentifier(document.DocumentUri.ToString()),
							GetResultId(document.DocumentUri, identifier)
						)
						{
							Identifier = identifier,
						},

						token
					)
			),

			cancellationToken
		);
	}

	/// <summary>Applies one pull-diagnostics report to the diagnostics cache and the update event.</summary>
	/// <remarks>
	/// A full report is fed through the same mapping and raise path the push notification uses, so push and pull
	/// delivery share one mapping and caching path. The report is parsed against the request-time snapshot,
	/// so a document that changed while the request was in flight is fenced out by the same version check the push
	/// path relies on. Related reports name documents the server resolved on this request's behalf; each is applied
	/// when it maps to a tracked document, and otherwise reaches the workspace set as a published payload does.
	/// </remarks>
	private void ApplyReport(MirroredDocumentSnapshot document, string? identifier, DocumentDiagnosticReportPayload report)
	{
		ApplyReportCore(document, report, identifier);

		if (report.RelatedDocuments is not { Count: > 0 } relatedDocuments)
			return;

		foreach (KeyValuePair<string, DocumentDiagnosticReportPayload> related in relatedDocuments)
		{
			// The URI only selects a tracked document and is never opened.
			if (!DocumentUri.TryParse(related.Key, FileUriAuthorityPolicy.AllowRemote, out DocumentUri? relatedDocumentUri))
				continue;

			// An untracked related document has no content snapshot to map offsets against, so it takes the path of a published payload for
			// such a document, which keeps the positions the server gave or drops them.
			if (_context.Documents.GetDocumentSnapshot(relatedDocumentUri) is not { } relatedDocument)
			{
				if (related.Value.IsFull)
					_reportUntracked(related.Key, related.Value.Items);

				continue;
			}

			ApplyReportCore(relatedDocument, related.Value, identifier);
		}
	}

	/// <summary>Applies one report to its own document without following the related documents.</summary>
	/// <param name="document">The tracked document snapshot the report was requested for.</param>
	/// <param name="report">The report the server returned.</param>
	/// <param name="identifier">
	/// The identifier of the source the report answers, or <see langword="null"/> for the source that states none.
	/// </param>
	internal void ApplyReportCore(MirroredDocumentSnapshot document, DocumentDiagnosticReportPayload report, string? identifier = null)
	{
		// An unchanged report means the request's previousResultId still describes the document: the cache is already correct,
		// and only the reported id needs to be threaded forward.

		// The id is stored only while the request-time snapshot is still current: a change that landed while the pull was in
		// flight makes the reported id describe older content, and storing it would make the next request send a stale
		// previousResultId. The full-report branch is protected the same way by the tracker's version fence.
		if (report.IsUnchanged)
		{
			if (IsCurrentDocumentSnapshot(document))
				GetOrCreateSources(document.DocumentUri).StoreResultId(identifier, report.ResultId);

			return;
		}

		if (!report.IsFull)
		{
			_context.Logger.LogDebug(
				"{DisplayName} pull diagnostics report for '{DocumentUri}' had an unrecognized kind '{Kind}' and was dropped.",
				_context.ProviderDisplayName,
				document.DocumentUri,
				_context.CutServerText(report.Kind)
			);

			return;
		}

		// The sources of a document apply one at a time, so each stored payload holds every source's last report.
		DocumentPullState sources = GetOrCreateSources(document.DocumentUri);
		IReadOnlyList<Diagnostic>? diagnostics;
		long applied;

		lock (sources.Gate)
		{
			// A pull that was already applying when the server stopped registering its source must not bring the source back.
			if (!sources.IsActive(identifier))
				return;

			var parameters = new PublishDiagnosticsParams(document.DocumentUri.ToString(), document.Version, sources.Merge(identifier, report.Items));

			diagnostics = _mapAndStore(parameters, document);

			if (_context.Disposal.IsDisposed || diagnostics is null)
				return;

			applied = sources.Commit(identifier, report.ResultId, report.Items);
		}

		// A newer report of another source already carries this one, so a stale raise would only show older diagnostics.
		if (sources.IsLatest(applied))
			_raiseChanged(document.HostDocumentUri, diagnostics, _context.Documents.GetVersionNumber(document.DocumentUri, document.Version));
	}

	/// <summary>Determines whether a request-time document snapshot still matches the tracked document.</summary>
	/// <param name="document">The snapshot the in-flight pull was issued against.</param>
	/// <returns>
	/// <see langword="true"/> when the tracked document still has the same synchronization version, meaning no change
	/// landed while the pull was in flight.
	/// </returns>
	private bool IsCurrentDocumentSnapshot(MirroredDocumentSnapshot document) =>
		_context.Documents.GetDocumentSnapshot(document.DocumentUri) is { } current && current.Version == document.Version;

	// A result id names a report of the session that issued it, so the state of an earlier session is never read.

	// A server that numbers its ids from the start in every session would otherwise answer "unchanged" for a report it never made, and a source that the new session no longer registers would keep its last items in every merged report.
	private DocumentPullState GetOrCreateSources(DocumentUri documentUri)
	{
		long generation = _context.Client?.ConnectionGeneration ?? 0;

		while (true)
		{
			DocumentPullState state = _sources.GetOrAdd(documentUri, _ => new DocumentPullState(generation));

			if (state.ConnectionGeneration == generation)
				return state;

			var fresh = new DocumentPullState(generation);

			if (_sources.TryUpdate(documentUri, fresh, state))
				return fresh;
		}
	}

	private string? GetResultId(DocumentUri documentUri, string? identifier)
	{
		if (!_sources.TryGetValue(documentUri, out DocumentPullState? sources))
			return null;

		return sources.ConnectionGeneration == (_context.Client?.ConnectionGeneration ?? 0) ? sources.GetResultId(identifier) : null;
	}

	/// <summary>
	/// Forgets the sources of a document that the server stopped registering, and shows the reports of the sources
	/// that remain.
	/// </summary>
	/// <param name="document">The tracked document snapshot the pull runs for.</param>
	/// <param name="identifiers">The identifiers of the sources the server registers now.</param>
	/// <remarks>
	/// The remaining sources may answer that nothing changed, which would leave
	/// the diagnostics of the dropped source in the shown report, so the merged report of the remaining
	/// sources is stored and raised here. The state of an earlier session is replaced, because its reports
	/// are never shown again. A report of a dropped source that is still being applied is refused afterward,
	/// so it cannot bring the source back.
	/// </remarks>
	private void RetainSources(MirroredDocumentSnapshot document, IReadOnlyList<string?> identifiers)
	{
		DocumentPullState sources = GetOrCreateSources(document.DocumentUri);

		IReadOnlyList<Diagnostic>? diagnostics;
		long applied;

		lock (sources.Gate)
		{
			if (!sources.Retain(identifiers))
				return;

			var parameters = new PublishDiagnosticsParams(document.DocumentUri.ToString(), document.Version, sources.MergeRemaining());

			diagnostics = _mapAndStore(parameters, document);

			if (_context.Disposal.IsDisposed || diagnostics is null)
				return;

			applied = sources.MarkApplied();
		}

		if (sources.IsLatest(applied))
			_raiseChanged(document.HostDocumentUri, diagnostics, _context.Documents.GetVersionNumber(document.DocumentUri, document.Version));
	}

	/// <summary>The result id and last full report of each diagnostic source of one document.</summary>
	/// <remarks>
	/// A source is keyed by its identifier, and the source that states none shares the empty identifier.
	/// The sources keep the order in which they first reported, so the merged diagnostics list them in a stable order.
	/// </remarks>
	private sealed class DocumentPullState(long connectionGeneration)
	{
		private readonly List<SourceState> _states = [];
		private long _applied;

		// The sources the server registers as of the last pull; null before the first, when any source may report.
		private HashSet<string>? _activeKeys;

		/// <summary>The connection generation whose session issued the result ids this state holds.</summary>
		internal long ConnectionGeneration { get; } = connectionGeneration;

		/// <summary>Drops the sources that are not in <paramref name="identifiers"/>.</summary>
		/// <param name="identifiers">The identifiers of the sources that remain.</param>
		/// <returns>
		/// <see langword="true"/> when a dropped source had reported diagnostics,
		/// so the shown report changes; otherwise, <see langword="false"/>.
		/// </returns>
		/// <remarks>
		/// The sources that remain are the only ones that may report afterward, until the next call names others.
		/// </remarks>
		internal bool Retain(IReadOnlyList<string?> identifiers)
		{
			lock (Gate)
			{
				_activeKeys = [.. identifiers.Select(Key)];

				bool droppedReport = _states.Any(state => state.Items is not null && !IsRetained(state, identifiers));

				_states.RemoveAll(state => !IsRetained(state, identifiers));

				return droppedReport;
			}
		}

		/// <summary>The lock that makes the merge, the store and the commit of one report a single step.</summary>
		internal object Gate { get; } = new();

		/// <summary>Determines whether a source may still report.</summary>
		/// <param name="identifier">The identifier of the source.</param>
		/// <returns>
		/// <see langword="false"/> when the server stopped registering the source
		/// after the last pull began; otherwise, <see langword="true"/>.
		/// </returns>
		internal bool IsActive(string? identifier)
		{
			lock (Gate)
				return _activeKeys is null || _activeKeys.Contains(Key(identifier));
		}

		/// <summary>Reads the result id a source's last report carried.</summary>
		/// <param name="identifier">The identifier of the source.</param>
		/// <returns>The id, or <see langword="null"/> when the source has not reported.</returns>
		internal string? GetResultId(string? identifier)
		{
			lock (Gate)
				return Find(identifier)?.ResultId;
		}

		/// <summary>Threads the result id of an unchanged report.</summary>
		/// <param name="identifier">The identifier of the source.</param>
		/// <param name="resultId">The id the report carried.</param>
		/// <remarks>
		/// An absent id leaves the last threaded id in place: without a replacement the next request
		/// must still advertise the last id the server acknowledged, not silently drop to a full report.
		/// </remarks>
		internal void StoreResultId(string? identifier, string? resultId)
		{
			if (string.IsNullOrEmpty(resultId))
				return;

			lock (Gate)
			{
				if (IsActive(identifier))
					GetOrAdd(identifier).ResultId = resultId;
			}
		}

		/// <summary>
		/// Builds the diagnostics of all sources as they would be after a source's report replaced its earlier one.
		/// </summary>
		/// <param name="identifier">The identifier of the reporting source.</param>
		/// <param name="items">The diagnostics of its report.</param>
		/// <returns>
		/// The report's own diagnostics when no other source has reported, so a server with a single source sees
		/// its payload unchanged; otherwise, the diagnostics of every source in order.
		/// </returns>
		internal IReadOnlyList<DiagnosticPayload>? Merge(string? identifier, IReadOnlyList<DiagnosticPayload>? items)
		{
			lock (Gate)
			{
				if (_states.All(state => Key(identifier) == state.Key))
					return items;

				var merged = new List<DiagnosticPayload>();
				bool placed = false;

				foreach (SourceState state in _states)
				{
					IReadOnlyList<DiagnosticPayload>? stateItems = state.Key == Key(identifier) ? items : state.Items;
					placed |= state.Key == Key(identifier);

					if (stateItems is not null)
						merged.AddRange(stateItems);
				}

				if (!placed && items is not null)
					merged.AddRange(items);

				return merged;
			}
		}

		/// <summary>Builds the diagnostics of the sources that hold a report.</summary>
		/// <returns>The diagnostics of every source in order, which is empty when no source holds one.</returns>
		internal List<DiagnosticPayload> MergeRemaining()
		{
			lock (Gate)
			{
				var merged = new List<DiagnosticPayload>();

				foreach (SourceState state in _states)
				{
					if (state.Items is not null)
						merged.AddRange(state.Items);
				}

				return merged;
			}
		}

		/// <summary>Records a report that was stored without a source's new answer.</summary>
		/// <returns>A sequence number that <see cref="IsLatest"/> compares with the newest commit.</returns>
		internal long MarkApplied()
		{
			lock (Gate)
				return ++_applied;
		}

		/// <summary>Records the report a source's accepted payload came from.</summary>
		/// <param name="identifier">The identifier of the reporting source.</param>
		/// <param name="resultId">The id the report carried.</param>
		/// <param name="items">The diagnostics of the report.</param>
		/// <returns>A sequence number that <see cref="IsLatest"/> compares with the newest commit.</returns>
		internal long Commit(string? identifier, string? resultId, IReadOnlyList<DiagnosticPayload>? items)
		{
			lock (Gate)
			{
				SourceState state = GetOrAdd(identifier);
				state.Items = items;

				if (!string.IsNullOrEmpty(resultId))
					state.ResultId = resultId;

				return ++_applied;
			}
		}

		internal bool IsLatest(long applied)
		{
			lock (Gate)
				return applied == _applied;
		}

		private static string Key(string? identifier) => identifier ?? string.Empty;

		private static bool IsRetained(SourceState state, IReadOnlyList<string?> identifiers) =>
			identifiers.Any(identifier => Key(identifier) == state.Key);

		private SourceState? Find(string? identifier) => _states.Find(state => state.Key == Key(identifier));

		private SourceState GetOrAdd(string? identifier)
		{
			SourceState? state = Find(identifier);

			if (state is null)
			{
				state = new SourceState(Key(identifier));
				_states.Add(state);
			}

			return state;
		}
	}

	private sealed class SourceState(string key)
	{
		internal string Key { get; } = key;

		internal string? ResultId { get; set; }

		internal IReadOnlyList<DiagnosticPayload>? Items { get; set; }
	}
}
