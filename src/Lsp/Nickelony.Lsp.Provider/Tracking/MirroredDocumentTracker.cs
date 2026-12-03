using Nickelony.Toolkit.TextFiles;

namespace Nickelony.Lsp.Provider;

/// <summary>
/// Tracks the documents a provider mirrors to its language server: their content, version and leases, and the payloads
/// the server published for them.
/// </summary>
/// <remarks>
/// <para>
/// One lock guards every tracked document, and the tracker never blocks inside it on work that needs another thread
/// to take that lock. The lock is shared with the <see cref="TrackedDocumentSet"/> that holds the records
/// and with the <see cref="DocumentSynchronizationCommitter"/> that commits a synchronization.
/// </para>
/// <para>
/// Every member takes the URI of a document and finds its record under the comparer of the document identity,
/// so any spelling the identity treats as equal reaches the same record.
/// </para>
/// </remarks>
internal sealed class MirroredDocumentTracker
{
	// Tracker state is keyed by document URI and guarded by _syncRoot.
	private readonly object _syncRoot = new();
	private readonly TrackedDocumentSet _documents;
	private readonly DocumentSynchronizationCommitter _committer;

	/// <param name="identityPolicy">
	/// The policy that decides which spellings of a URI identify one document,
	/// or <see langword="null"/> for the platform default.
	/// </param>
	/// <param name="serverLineTerminators">
	/// The characters that end a line for the server, which the incremental change ranges are counted in.
	/// </param>
	/// <param name="initialDocumentVersion">The version a document gets when it is first tracked.</param>
	internal MirroredDocumentTracker(
		DocumentIdentityPolicy? identityPolicy = null,
		LineTerminatorMode serverLineTerminators = LineTerminatorMode.Standard,
		int initialDocumentVersion = 1
	)
	{
		identityPolicy ??= new DocumentIdentityPolicy();

		Comparer = identityPolicy.Comparer;
		_documents = new TrackedDocumentSet(_syncRoot, identityPolicy);

		_committer = new DocumentSynchronizationCommitter(
			syncRoot: _syncRoot,
			documents: _documents,
			serverLineTerminators,
			initialVersion: initialDocumentVersion
		);
	}

	/// <summary>The comparer that decides which spellings of a URI name one document.</summary>
	internal DocumentUriComparer Comparer { get; }

	/// <summary>Returns the current snapshot for a tracked document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>The current snapshot, or <see langword="null"/> when the document is not tracked.</returns>
	internal MirroredDocumentSnapshot? GetDocumentSnapshot(DocumentUri documentUri) =>
		WithTrackedDocument(documentUri, static state => state.CreateSnapshot(), default);

	/// <summary>Returns the URI that the provider's events carry for a document.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// The URI the host supplied for the tracked document, or <paramref name="documentUri"/> when the document
	/// is not tracked.
	/// </returns>
	internal DocumentUri GetHostDocumentUri(DocumentUri documentUri) =>
		WithTrackedDocument(documentUri, static state => state.HostDocumentUri, documentUri);

	/// <summary>Returns the tracked document's current content without building a snapshot.</summary>
	/// <remarks>
	/// A content comparison does not need the URIs and version a <see cref="MirroredDocumentSnapshot"/> carries,
	/// so this predicate avoids the snapshot allocation a content-only check would otherwise pay
	/// on the completion-resolve hot path.
	/// </remarks>
	internal bool TryGetContent(DocumentUri documentUri, out string? content)
	{
		content = WithTrackedDocument<string?>(documentUri, static state => state.Content, null);
		return content is not null;
	}

	/// <summary>Determines whether a tracked document currently holds exactly the supplied content.</summary>
	/// <remarks>
	/// A resolved answer addresses the text it was requested against, so a caller applies it only while the document
	/// still holds that text.
	/// </remarks>
	internal bool HoldsContent(DocumentUri documentUri, string content) =>
		TryGetContent(documentUri, out string? trackedContent) && string.Equals(trackedContent, content, StringComparison.Ordinal);

	/// <summary>Determines whether a document is currently tracked.</summary>
	/// <remarks>
	/// Prefer this predicate over testing <see cref="GetDocumentSnapshot"/> for <see langword="null"/>
	/// when the snapshot is not needed: it performs no snapshot allocation.
	/// </remarks>
	internal bool IsTracked(DocumentUri documentUri)
	{
		lock (_syncRoot)
			return _documents.Contains(documentUri);
	}

	/// <summary>Returns the snapshot of a tracked document whose server copy is open.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// The current snapshot, or <see langword="null"/> when the document is not tracked or the server does not hold
	/// it open.
	/// </returns>
	internal MirroredDocumentSnapshot? GetOpenDocumentSnapshot(DocumentUri documentUri)
	{
		lock (_syncRoot)
			return _documents.TryGet(documentUri, out TrackedDocumentState? state) && state.IsOpen ? state.CreateSnapshot() : null;
	}

	/// <summary>
	/// Returns snapshots for all documents that are currently considered open, in the order of the document
	/// identity's comparer.
	/// </summary>
	/// <returns>The open-document snapshots.</returns>
	/// <remarks>
	/// The diagnostics-pull and semantic-token fan-outs each take one such list per refresh, which is the deliberate
	/// cost of snapshotting the open set while still holding the tracker lock only briefly.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> GetOpenDocuments()
	{
		lock (_syncRoot)
			return _documents.GetOpenSnapshots();
	}

	/// <inheritdoc cref="DocumentSynchronizationCommitter.Synchronize"/>
	internal DocumentSynchronizationCommitResult Synchronize(
		DocumentUri documentUri,
		string content,
		DocumentLeaseKinds leases,
		bool includeChangeRange,
		DocumentRequestLease? requestLease,
		long? hostVersion = null
	)
	{
		return _committer.Synchronize(documentUri, content, leases, includeChangeRange, requestLease, hostVersion);
	}

	/// <summary>Returns the host's version of the text that a tracked version of a document held.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="version">
	/// The tracked version, which is the version the server states for the text it computed an answer for.
	/// </param>
	/// <returns>
	/// The version the host stated for that text, or <see langword="null"/> when the document is not tracked
	/// or the host never stated a version for it.
	/// </returns>
	/// <remarks>
	/// The result is <see cref="TrackedDocumentState.UnmappedHostVersion"/> when the host stated none for that text
	/// or the version is older than the tracker remembers.
	/// </remarks>
	internal long? GetHostVersion(DocumentUri documentUri, int version) =>
		WithTrackedDocument(documentUri, state => state.GetHostVersion(version), fallbackValue: (long?)null);

	/// <summary>
	/// Releases one temporary request-driven lease acquired through <see cref="Synchronize"/> by identity,
	/// so the release also finds the record after a rename relocated it.
	/// </summary>
	/// <remarks>
	/// The lease is released exactly once; releasing an unbound lease or releasing
	/// the same lease again is a no-op. The record is not evicted here: idle records are removed by <see cref="Close"/>
	/// or <see cref="TrimIdleDocuments"/>.
	/// </remarks>
	internal void ReleaseRequestByLease(DocumentRequestLease requestLease)
	{
		if (!requestLease.TryClaimRelease(out TrackedDocumentState? state))
			return;

		lock (_syncRoot)
		{
			// The set counts a lease change only for the record it tracks.
			if (_documents.TryGet(state.DocumentUri, out TrackedDocumentState? trackedState) && ReferenceEquals(trackedState, state))
			{
				_documents.ReleaseRequestLease(state);
				trackedState.SetLastAccessStamp(_documents.NextAccessStamp());
			}
			else
			{
				state.Leases.ReleaseRequest();
			}
		}
	}

	/// <summary>
	/// Evicts the oldest idle documents until at most <paramref name="maxCount"/> idle documents remain tracked.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCount"/> is negative.</exception>
	/// <remarks>
	/// Idle means the document has no open or request leases, so idle server-open records are also eligible.
	/// The snapshots of open evicted records are returned so the caller can close the server copies; an evicted record
	/// that was already closed is removed without a snapshot. Deliver each close through the same serialization
	/// the host uses for that document (for example the document's lane) and re-check the tracked state when it runs.
	/// A concurrent open can recreate the record, and an unguarded closing notification would close a server document
	/// that the client considers open again.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> TrimIdleDocuments(int maxCount)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(maxCount);

		lock (_syncRoot)
			return _documents.TrimIdle(maxCount);
	}

	/// <summary>
	/// Releases one open lease for <paramref name="documentUri"/>, or all of them, and removes the document from local
	/// tracking when no leases remain.
	/// </summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="releaseAllOpenLeases">
	/// <see langword="true"/> to release every open lease, as a document does that leaves the schemes
	/// the provider serves; otherwise, one lease.
	/// </param>
	/// <returns>
	/// The outcome of the close:
	/// <list type="bullet">
	/// <item>
	/// <description><see cref="DocumentCloseOutcome.Closed"/> when the tracked record was removed.</description>
	/// </item>
	/// <item>
	/// <description><see cref="DocumentCloseOutcome.StillOpen"/> when other host-open leases remain.</description>
	/// </item>
	/// <item>
	/// <description>
	/// <see cref="DocumentCloseOutcome.BusyWithRequests"/> when only temporary request leases remain, so the close
	/// is deferred.
	/// </description>
	/// </item>
	/// <item>
	/// <description><see cref="DocumentCloseOutcome.Untracked"/> when none of the other outcomes applies.</description>
	/// </item>
	/// </list>
	/// </returns>
	/// <remarks>
	/// The closing snapshot is present only for a <see cref="DocumentCloseOutcome.Closed"/> outcome whose server
	/// copy is open. A call made after the state has already been removed is a no-op. Any existing idle record
	/// is treated as explicit cleanup even when it has no open lease, so this method is also the explicit close path
	/// for an idle record. A <see cref="DocumentCloseOutcome.BusyWithRequests"/> outcome means the caller should retry
	/// the close once the request leases are released.
	/// </remarks>
	internal DocumentCloseResult Close(DocumentUri documentUri, bool releaseAllOpenLeases = false)
	{
		lock (_syncRoot)
		{
			if (!_documents.TryGet(documentUri, out TrackedDocumentState? state))
				return new(DocumentCloseOutcome.Untracked, ClosingDocument: null);

			do _documents.ReleaseOpenLease(state);
			while (releaseAllOpenLeases && state.Leases.HasOpenLeases);

			if (state.Leases.HasOpenLeases)
				return new(DocumentCloseOutcome.StillOpen, ClosingDocument: null);

			if (!state.Leases.IsIdle)
			{
				state.SetLastAccessStamp(_documents.NextAccessStamp());
				return new(DocumentCloseOutcome.BusyWithRequests, ClosingDocument: null);
			}

			MirroredDocumentSnapshot? closingDocument = state.IsOpen ? state.CreateSnapshot() : null;

			_documents.Remove(documentUri);
			return new(DocumentCloseOutcome.Closed, closingDocument);
		}
	}

	/// <summary>Renames a tracked document to a new URI.</summary>
	/// <returns>
	/// The rename outcome and, when the rename landed, the request that should be mirrored to the server.
	/// URIs that identify the same document under the document identity and an untracked source each leave every record
	/// untouched and carry no request.
	/// </returns>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A destination that is already tracked never refuses the rename. A destination that no host
	/// holds open loses its record, which the request carries as the replaced document when the server holds it open.
	/// A destination that a host holds open keeps its record, takes the open leases of the source and the content
	/// of the rename, and the source record goes.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// When the old and new URIs identify the same document (for example a case-only
	/// rename on a case-insensitive host), the call leaves the tracked record in place and takes
	/// <paramref name="newDocumentUri"/> as its host URI, which the provider's events carry. The server still holds
	/// the document under the same URI, and no request could carry the change. Deliver content changes
	/// through <see cref="Synchronize"/> instead, so the tracked content stays equal to what the server received
	/// and incremental change ranges remain valid.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// The renamed record takes the latest host content, <paramref name="newDocumentUri"/> as its URI,
	/// and <paramref name="hostVersion"/> as the host's version of the content.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	internal MirroredDocumentRenameResult Rename(
		DocumentUri oldDocumentUri,
		DocumentUri newDocumentUri,
		string? content = null,
		long? hostVersion = null
	)
	{
		// A same-document rename mirrors nothing to the server. Committing supplied content here would advance the
		// tracked content without any request reaching the server, so a later incremental change would compute its
		// range against text the server never received.
		if (Comparer.Equals(oldDocumentUri, newDocumentUri))
		{
			// The server keeps the spelling it was given, and the host spells the document differently from now on, so its events carry that spelling.
			lock (_syncRoot)
			{
				if (_documents.TryGet(oldDocumentUri, out TrackedDocumentState? sameDocument))
					sameDocument.AdoptHostDocumentUri(newDocumentUri);
			}

			return new(MirroredDocumentRenameOutcome.DocumentsEquivalent, null);
		}

		lock (_syncRoot)
		{
			if (!_documents.TryGet(oldDocumentUri, out TrackedDocumentState? state))
				return new(MirroredDocumentRenameOutcome.SourceUntracked, null);

			MirroredDocumentSnapshot? replacedDocument = null;
			bool destinationReplaced = false;

			if (_documents.TryGet(newDocumentUri, out TrackedDocumentState? destination))
			{
				if (destination.Leases.HasOpenLeases)
					return MergeIntoDestination(oldDocumentUri, source: state, destination, content, hostVersion);

				// No host holds the destination open, so a request or an earlier open left it behind and the renamed document takes its place.
				replacedDocument = destination.IsOpen ? destination.CreateSnapshot() : null;
				destinationReplaced = true;

				_documents.Remove(newDocumentUri);
			}

			string safeContent = content ?? state.Content;
			bool contentChanged = !string.Equals(state.Content, safeContent, StringComparison.Ordinal);
			MirroredDocumentSnapshot? previousDocument = state.IsOpen ? state.CreateSnapshot() : null;

			_documents.Remove(oldDocumentUri);
			state.RenameDocument(newDocumentUri);

			if (contentChanged)
			{
				state.ReplaceContent(safeContent, hostVersion);

				// The cached payloads were produced for the previous content, so they would describe text that is gone.
				state.ClearPayloadCaches();
			}
			else if (hostVersion is { } restatedVersion)
			{
				state.SetHostVersion(restatedVersion);
			}

			_documents.Set(newDocumentUri, state);

			return new(
				destinationReplaced ? MirroredDocumentRenameOutcome.DestinationReplaced : MirroredDocumentRenameOutcome.Renamed,
				new(previousDocument, RenamedDocument: state.CreateSnapshot(), ReopenServerDocument: previousDocument is not null, replacedDocument)
			);
		}
	}

	/// <summary>
	/// Folds a renamed document into a destination that a host holds open, and removes the source record.
	/// </summary>
	/// <remarks>
	/// The destination takes the open leases of the source and the content of the rename.
	/// The caller must hold the tracker lock. The server closes the source, and it closes and reopens the destination
	/// only when the content differs, so a destination whose text the rename keeps is not reopened.
	/// </remarks>
	private MirroredDocumentRenameResult MergeIntoDestination(
		DocumentUri oldDocumentUri,
		TrackedDocumentState source,
		TrackedDocumentState destination,
		string? content,
		long? hostVersion
	)
	{
		string safeContent = content ?? source.Content;
		bool contentChanged = !string.Equals(destination.Content, safeContent, StringComparison.Ordinal);

		MirroredDocumentSnapshot? previousDocument = source.IsOpen ? source.CreateSnapshot() : null;
		MirroredDocumentSnapshot? replacedDocument = contentChanged && destination.IsOpen ? destination.CreateSnapshot() : null;

		_documents.Remove(oldDocumentUri);

		for (int movedLease = 0; movedLease < source.Leases.OpenLeaseCount; movedLease++)
			_documents.AcquireOpenLease(destination);

		if (contentChanged)
		{
			destination.ReplaceContent(safeContent, hostVersion);

			// The cached payloads were produced for the previous content, so they would describe text that is gone.
			destination.ClearPayloadCaches();
		}
		else if (hostVersion is { } restatedVersion)
		{
			destination.SetHostVersion(restatedVersion);
		}

		destination.SetLastAccessStamp(_documents.NextAccessStamp());

		return new(
			MirroredDocumentRenameOutcome.DestinationMerged,

			new(
				previousDocument,
				RenamedDocument: destination.CreateSnapshot(),
				ReopenServerDocument: replacedDocument is not null,
				replacedDocument,
				MergedIntoDestination: true
			)
		);
	}

	/// <summary>Marks every tracked document as locally closed before a language-server restart.</summary>
	/// <returns>
	/// The snapshots of the documents that hold an open or a request lease, which should be reopened on the next
	/// successful start.
	/// </returns>
	/// <remarks>
	/// Replay these snapshots through <see cref="ReopenAfterRestart"/> after the restart: a document that was closed
	/// or retracked while the restart was in flight must not be reopened on the server. A document that only a request
	/// holds is included, because that request may retry on the new connection.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> PrepareForRestart()
	{
		lock (_syncRoot)
			return _documents.MarkAllClosedForRestart();
	}

	/// <summary>
	/// Returns the snapshots of the documents that hold an open or a request lease and are not open on the server.
	/// </summary>
	/// <returns>
	/// The snapshots under the URI each record has now, in the order of the comparer of the document identity.
	/// </returns>
	/// <remarks>
	/// After <see cref="PrepareForRestart"/> these are the documents the replay still owes the server.
	/// A document renamed after the capture is among them under its new URI, which the captured snapshot does not name.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> GetDocumentsAwaitingReopen()
	{
		lock (_syncRoot)
			return _documents.GetSnapshotsAwaitingReopen();
	}

	/// <summary>
	/// Reopens one document captured by <see cref="PrepareForRestart"/> when it is still tracked, still holds an open
	/// or a request lease, and is not open on the server again yet.
	/// </summary>
	/// <returns>
	/// The open to send for the current tracked content, or <see langword="null"/> when the document is untracked,
	/// holds no lease (it was closed or its request finished while the restart was in flight), or is already open
	/// on the server again.
	/// </returns>
	/// <remarks>
	/// This is the guarded replay counterpart of <see cref="PrepareForRestart"/>.
	/// Unlike <see cref="Synchronize"/> it never creates a new tracked record, so replaying a snapshot for a document
	/// the host stopped tracking cannot leave a phantom server-open document behind.
	/// </remarks>
	internal DocumentReopenDirective? ReopenAfterRestart(DocumentUri documentUri)
	{
		lock (_syncRoot)
		{
			if (!_documents.TryGet(documentUri, out TrackedDocumentState? state))
				return null;

			if (state.IsOpen || state.Leases.IsIdle)
				return null;

			state.ReopenDocument(state.Content);

			return new(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, state.CreateSnapshot()), state.Leases.HasOpenLeases);
		}
	}

	/// <summary>Reads one feature's payload cache of a tracked document under the tracker lock.</summary>
	/// <typeparam name="TCache">The cache type of the slot.</typeparam>
	/// <typeparam name="TResult">The type the read returns.</typeparam>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="slot">The slot that names the feature's cache.</param>
	/// <param name="read">
	/// Reads the cache; it runs under the tracker lock, so it must not call back into the tracker.
	/// </param>
	/// <param name="fallbackValue">The value returned when the document is not tracked.</param>
	/// <returns>
	/// The value the read returned, or <paramref name="fallbackValue"/> when the document is not tracked.
	/// </returns>
	internal TResult ReadPayload<TCache, TResult>(
		DocumentUri documentUri,
		PayloadSlot<TCache> slot,
		Func<TCache, TResult> read,
		TResult fallbackValue
	)
		where TCache : class, IPayloadCache, new()
	{
		return WithTrackedDocument(documentUri, state => read(state.GetOrCreatePayloadCache(slot)), fallbackValue);
	}

	/// <summary>
	/// Stores a payload into one feature's cache when it is not stale for the tracked document version.
	/// </summary>
	/// <remarks>
	/// The <paramref name="store"/> delegate stores
	/// the payload and reports whether the cache accepted it; it runs under the tracker lock. The producer compared
	/// the payload version against the snapshot it read. Inside the tracked-document lock, the first check
	/// fences the produce-to-store window: the tracked version must still equal the snapshot version, so a payload
	/// produced against an older snapshot cannot overwrite a payload stored for a newer one. The cache then applies
	/// its own version rule.
	/// </remarks>
	internal bool TryStorePayload<TCache>(DocumentUri documentUri, PayloadSlot<TCache> slot, int expectedDocumentVersion, Func<TCache, bool> store)
		where TCache : class, IPayloadCache, new()
	{
		return TryStorePayload(
			documentUri,
			slot,
			accepts: state => DocumentVersionPolicy.IsPayloadCurrent(state.Version, expectedDocumentVersion),
			store
		);
	}

	/// <summary>
	/// Stores a payload into one feature's cache when the feature's rule accepts the tracked document.
	/// </summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="slot">The slot that names the feature's cache.</param>
	/// <param name="accepts">
	/// Decides from the tracked state whether the payload may be stored; it runs under the tracker lock.
	/// </param>
	/// <param name="store">
	/// Stores the payload and reports whether the cache accepted it; it runs under the tracker lock.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the document is tracked, the rule accepted it and the cache
	/// stored the payload; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool TryStorePayload<TCache>(
		DocumentUri documentUri,
		PayloadSlot<TCache> slot,
		Func<TrackedDocumentState, bool> accepts,
		Func<TCache, bool> store
	)
		where TCache : class, IPayloadCache, new()
	{
		return WithTrackedDocument(documentUri, state => accepts(state) && store(state.GetOrCreatePayloadCache(slot)), fallbackValue: false);
	}

	/// <summary>
	/// Marks the specified document as closed on the server, so the next synchronization opens it again.
	/// </summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns>
	/// <see langword="true"/> when the document was found and invalidated; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A connection boundary calls this, because the new session never saw the document. A canceled send
	/// on a live connection calls <see cref="MarkServerContentUnknown"/> instead, because the server still holds
	/// the document open.
	/// </remarks>
	internal bool InvalidateServerSynchronization(DocumentUri documentUri) =>
		ResetServerSynchronization(documentUri, static state => state.MarkDocumentClosed());

	/// <summary>
	/// Marks the text the server holds for a document as unknown, so the next synchronization sends the whole text.
	/// </summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <returns><see langword="true"/> when the document was found; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The record stays open, so closing the document still reports the server copy to close. A record the server
	/// does not hold open stays closed.
	/// </remarks>
	internal bool MarkServerContentUnknown(DocumentUri documentUri) =>
		ResetServerSynchronization(documentUri, static state => state.MarkServerContentUnknown());

	private bool ResetServerSynchronization(DocumentUri documentUri, Action<TrackedDocumentState> markState)
	{
		return WithTrackedDocument(
			documentUri,

			state =>
			{
				markState(state);

				// The server-side synchronization is unknown after the mark, so each payload cache drops its version stamp and
				// the next payload of any kind is accepted regardless of the version it reports.
				state.ResetPayloadVersionStamps();

				return true;
			},

			fallbackValue: false
		);
	}

	/// <summary>
	/// Executes a callback against a tracked document while holding the tracker lock, or returns the fallback value
	/// when the document is not tracked.
	/// </summary>
	private TResult WithTrackedDocument<TResult>(
		DocumentUri documentUri,
		Func<TrackedDocumentState, TResult> accessTrackedDocument,
		TResult fallbackValue
	)
	{
		lock (_syncRoot)
			return _documents.TryGet(documentUri, out TrackedDocumentState? state) ? accessTrackedDocument(state) : fallbackValue;
	}
}
