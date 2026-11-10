namespace Nickelony.Lsp.Provider;

/// <summary>
/// Tracks the documents a provider mirrors to its language server: their content, version and leases, and the payloads the server published for them.
/// </summary>
/// <remarks>
/// <para>
/// One lock guards every tracked document, and the tracker never blocks inside it on work that needs another thread to take that lock.
/// The lock is shared with the <see cref="TrackedDocumentSet"/> that holds the records and with the <see cref="DocumentSynchronizationCommitter"/>
/// that commits a synchronization.
/// </para>
/// <para>
/// The cached payload members normalize the supplied path, so a caller may pass a raw or a normalized one.
/// </para>
/// <para>
/// Path arguments are validated strictly: a <see langword="null"/> path throws <see cref="ArgumentNullException"/> and a path that cannot be resolved
/// to a local file path throws <see cref="ArgumentException"/>, <see cref="PathTooLongException"/>, or <see cref="NotSupportedException"/>,
/// as <see cref="LocalPath.Normalize(string)"/> documents. This is deliberately stricter than the provider read
/// surfaces (<c>GetDiagnostics</c>/<c>GetSemanticTokens</c>), which degrade an unusable path to an empty result because a host supplies their input;
/// the tracker's callers pass paths they already own, so an invalid one is a programming error.
/// </para>
/// </remarks>
internal sealed class MirroredDocumentTracker
{
	// Tracker state is keyed by normalized file path and guarded by _syncRoot.
	private readonly object _syncRoot = new();

	private readonly LocalPathComparisonPolicy _pathComparison;
	private readonly TrackedDocumentSet _documents;
	private readonly DocumentSynchronizationCommitter _committer;

	/// <param name="options">
	/// The provider options whose path comparison decides which paths identify one document, or <see langword="null"/> for the defaults.
	/// </param>
	internal MirroredDocumentTracker(LanguageServerFeatureProviderOptions? options = null)
	{
		_pathComparison = LanguageServerFeatureProviderOptions.PathComparisonOf(options);
		_documents = new TrackedDocumentSet(_syncRoot, _pathComparison);
		_committer = new DocumentSynchronizationCommitter(_syncRoot, _documents);
	}

	/// <summary>Returns the current snapshot for a tracked document.</summary>
	/// <param name="filePath">The local file path of the document.</param>
	/// <returns>The current snapshot, or <see langword="null"/> when the document is not tracked.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="filePath"/> is empty or whitespace-only, or the path is invalid on the current platform.
	/// </exception>
	internal MirroredDocumentSnapshot? GetDocumentSnapshot(string filePath) =>
		WithTrackedDocument(filePath, static state => state.CreateSnapshot(), default);

	/// <summary>Returns the URI that the provider's events carry for a document.</summary>
	/// <param name="filePath">The local file path of the document.</param>
	/// <returns>
	/// The URI the host supplied for the tracked document, or the file URI of <paramref name="filePath"/> when the document is not tracked.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="filePath"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="filePath"/> is empty or whitespace-only, or the path is invalid on the current platform.
	/// </exception>
	internal DocumentUri GetDocumentUri(string filePath) =>
		WithTrackedDocument(filePath, static state => state.DocumentUri, DocumentUri.FromLocalPath(filePath));

	/// <summary>Returns the tracked document's current content without building a snapshot.</summary>
	/// <remarks>
	/// A content comparison does not need the path, URI, and version a <see cref="MirroredDocumentSnapshot"/> carries, so this predicate avoids
	/// the snapshot allocation a content-only check would otherwise pay on the completion-resolve hot path.
	/// </remarks>
	internal bool TryGetContent(string filePath, out string? content)
	{
		content = WithTrackedDocument<string?>(filePath, static state => state.Content, null);
		return content is not null;
	}

	/// <summary>Indicates whether a tracked document currently holds exactly the supplied content.</summary>
	/// <remarks>
	/// A resolved answer addresses the text it was requested against, so a caller applies it only while the document still holds that text.
	/// </remarks>
	internal bool HoldsContent(string filePath, string content) =>
		TryGetContent(filePath, out string? trackedContent) && string.Equals(trackedContent, content, StringComparison.Ordinal);

	/// <summary>Indicates whether a document is currently tracked.</summary>
	/// <remarks>
	/// Prefer this predicate over testing <see cref="GetDocumentSnapshot"/> for <see langword="null"/> when the snapshot is not needed:
	/// it performs no snapshot allocation.
	/// </remarks>
	internal bool IsTracked(string filePath) => IsTrackedNormalized(LocalPath.Normalize(filePath));

	/// <summary>Indicates whether a document is currently tracked, using a path the caller has already normalized.</summary>
	/// <param name="normalizedFilePath">The normalized local file path of the document.</param>
	/// <returns><see langword="true"/> when the document is tracked; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// Internal fast path for a caller that already holds a normalized path (the provider normalizes each document path once as it enters
	/// the request pipeline); it skips <see cref="LocalPath.Normalize(string)"/>.
	/// </remarks>
	internal bool IsTrackedNormalized(string normalizedFilePath)
	{
		lock (_syncRoot)
			return _documents.Contains(normalizedFilePath);
	}

	/// <summary>Returns the snapshot of a tracked document whose server copy is open.</summary>
	/// <param name="normalizedFilePath">The normalized local file path of the document.</param>
	/// <returns>The current snapshot, or <see langword="null"/> when the document is not tracked or the server does not hold it open.</returns>
	internal MirroredDocumentSnapshot? GetOpenDocumentSnapshot(string normalizedFilePath)
	{
		lock (_syncRoot)
			return _documents.TryGet(normalizedFilePath, out TrackedDocumentState? state) && state.IsOpen ? state.CreateSnapshot() : null;
	}

	/// <summary>Returns snapshots for all documents that are currently considered open, ordered by file path.</summary>
	/// <returns>The open-document snapshots in ascending ordinal file-path order.</returns>
	/// <remarks>
	/// The diagnostics-pull and semantic-token fan-outs each take one such list per refresh, which is the deliberate cost of snapshotting the open
	/// set while still holding the tracker lock only briefly.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> GetOpenDocuments()
	{
		lock (_syncRoot)
			return _documents.GetOpenSnapshots();
	}

	/// <inheritdoc cref="DocumentSynchronizationCommitter.Synchronize"/>
	internal DocumentSynchronizationCommitResult SynchronizeNormalized(
		string normalizedFilePath,
		string content,
		DocumentLeaseKinds leases,
		bool includeChangeRange,
		DocumentRequestLease? requestLease,
		DocumentUri? documentUri = null,
		long? hostVersion = null
	)
	{
		return _committer.Synchronize(normalizedFilePath, content, leases, includeChangeRange, requestLease, documentUri, hostVersion);
	}

	/// <summary>Returns the host's version of the text that a tracked version of a document held.</summary>
	/// <param name="filePath">The local file path of the document.</param>
	/// <param name="version">The tracked version, which is the version the server states for the text it computed an answer for.</param>
	/// <returns>
	/// The version the host stated for that text; <see langword="null"/> when the document is not tracked or the host never stated
	/// a version for it; otherwise, <see cref="TrackedDocumentState.UnmappedHostVersion"/> when the host stated none for that text or the version
	/// is older than the tracker remembers.
	/// </returns>
	internal long? GetHostVersion(string filePath, int version) =>
		WithTrackedDocument(filePath, state => state.GetHostVersion(version), fallbackValue: (long?)null);

	/// <summary>
	/// Releases one temporary request-driven lease acquired through <c>SynchronizeNormalized</c> by identity, so the release also finds the record
	/// after a rename relocated it.
	/// </summary>
	/// <remarks>
	/// The lease is released exactly once; releasing an unbound lease or releasing the same lease again is a no-op.
	/// The record is not evicted here: idle records are removed by <see cref="Close"/> or <see cref="TrimIdleDocuments"/>.
	/// </remarks>
	internal void ReleaseRequestByLease(DocumentRequestLease requestLease)
	{
		if (!requestLease.TryClaimRelease(out TrackedDocumentState? state))
			return;

		lock (_syncRoot)
		{
			// The set counts a lease change only for the record it tracks.
			if (_documents.TryGet(state.FilePath, out TrackedDocumentState? trackedState) && ReferenceEquals(trackedState, state))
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

	/// <summary>Evicts the oldest idle documents until at most <paramref name="maxCount"/> idle documents remain tracked.</summary>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="maxCount"/> is negative.</exception>
	/// <remarks>
	/// Idle means the document has no open or request leases, so idle server-open records are also eligible. The snapshots of open evicted
	/// records are returned so the caller can close the server copies; an evicted record that was already closed is removed without a snapshot.
	/// Deliver each close through the same serialization the host uses for that document path (for example the path's per-document lane)
	/// and re-check the tracked state when it runs. A concurrent open can recreate the record, and an unguarded closing notification would close
	/// a server document that the client considers open again.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> TrimIdleDocuments(int maxCount)
	{
		ArgumentOutOfRangeException.ThrowIfNegative(maxCount);

		lock (_syncRoot)
			return _documents.TrimIdle(maxCount);
	}

	/// <summary>Releases one open lease for <paramref name="filePath"/> and removes the document from local tracking when no leases remain.</summary>
	/// <returns>
	/// <see cref="DocumentCloseOutcome.Closed"/> when the tracked
	/// record was removed; <see cref="DocumentCloseOutcome.StillOpen"/> when other host-open leases remain;
	/// <see cref="DocumentCloseOutcome.BusyWithRequests"/> when only temporary request
	/// leases remain and the close is therefore deferred; otherwise, <see cref="DocumentCloseOutcome.Untracked"/>. The closing snapshot is present
	/// only for a <see cref="DocumentCloseOutcome.Closed"/> outcome whose server copy is open.
	/// </returns>
	/// <remarks>
	/// A call made after the state has already been removed is a no-op. Any existing idle
	/// record is treated as explicit cleanup even when it has no open lease, so this method is also the explicit close path for an idle record.
	/// A <see cref="DocumentCloseOutcome.BusyWithRequests"/> outcome means the caller should retry the close once the request leases are released.
	/// </remarks>
	internal DocumentCloseResult Close(string filePath)
	{
		string normalizedFilePath = LocalPath.Normalize(filePath);

		lock (_syncRoot)
		{
			if (!_documents.TryGet(normalizedFilePath, out TrackedDocumentState? state))
				return new(DocumentCloseOutcome.Untracked, ClosingDocument: null);

			_documents.ReleaseOpenLease(state);

			if (state.Leases.HasOpenLeases)
				return new(DocumentCloseOutcome.StillOpen, ClosingDocument: null);

			if (!state.Leases.IsIdle)
			{
				state.SetLastAccessStamp(_documents.NextAccessStamp());
				return new(DocumentCloseOutcome.BusyWithRequests, ClosingDocument: null);
			}

			MirroredDocumentSnapshot? closingDocument = state.IsOpen ? state.CreateSnapshot() : null;

			_documents.Remove(normalizedFilePath);
			return new(DocumentCloseOutcome.Closed, closingDocument);
		}
	}

	/// <summary>Renames a tracked document to a new file path.</summary>
	/// <returns>
	/// The rename outcome and, when the rename landed, the request that should be mirrored to the server. Paths that identify the same file
	/// on the current host, an untracked source, and an already-tracked destination each leave every record untouched and carry no request.
	/// </returns>
	/// <remarks>
	/// <para>
	/// When the old and new paths identify the same file on the current host (for example a case-only rename on a case-insensitive host),
	/// the call is a no-op and the tracked record is neither renamed nor updated. The server still holds the document under the same URI,
	/// and no request could carry the change. Deliver content changes through <see cref="SynchronizeNormalized"/> instead, so the tracked content
	/// stays equal to what the server received and incremental change ranges remain valid.
	/// </para>
	/// <para>
	/// The renamed record takes the latest host content, <paramref name="newDocumentUri"/> as its URI unless the document is named
	/// by the normalized new path, and <paramref name="hostVersion"/> as the host's version of the content.
	/// </para>
	/// </remarks>
	internal MirroredDocumentRenameResult Rename(
		string oldFilePath,
		string newFilePath,
		string? content = null,
		DocumentUri? newDocumentUri = null,
		long? hostVersion = null
	)
	{
		string normalizedOldFilePath = LocalPath.Normalize(oldFilePath);
		string normalizedNewFilePath = LocalPath.Normalize(newFilePath);

		// A same-file rename mirrors nothing to the server. Committing supplied content here would advance the
		// tracked content without any request reaching the server, so a later incremental change would compute its
		// range against text the server never received.
		if (_pathComparison.Comparer.Equals(normalizedOldFilePath, normalizedNewFilePath))
			return new(MirroredDocumentRenameOutcome.PathsEquivalent, null);

		lock (_syncRoot)
		{
			if (!_documents.TryGet(normalizedOldFilePath, out TrackedDocumentState? state))
				return new(MirroredDocumentRenameOutcome.SourceUntracked, null);

			if (_documents.Contains(normalizedNewFilePath))
				return new(MirroredDocumentRenameOutcome.DestinationTracked, null);

			string safeContent = content ?? state.Content;
			bool contentChanged = !string.Equals(state.Content, safeContent, StringComparison.Ordinal);
			MirroredDocumentSnapshot? previousDocument = state.IsOpen ? state.CreateSnapshot() : null;

			// The URI conversion is the one step that can throw, so it runs before the entry leaves the set: the
			// invariant that an entry's key always equals its state's path (trimming removes entries by state.FilePath)
			// then holds on every path.
			string newUri = FileUriConversion.FromPath(normalizedNewFilePath);

			_documents.Remove(normalizedOldFilePath);
			state.RenameDocument(normalizedNewFilePath, newUri, newDocumentUri);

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

			_documents.Set(normalizedNewFilePath, state);

			return new(MirroredDocumentRenameOutcome.Renamed, new(previousDocument, state.CreateSnapshot(), previousDocument is not null));
		}
	}

	/// <summary>Marks every tracked document as locally closed before a language-server restart.</summary>
	/// <returns>The snapshots of the documents that hold an open or a request lease, which should be reopened on the next successful start.</returns>
	/// <remarks>
	/// Replay these snapshots through <see cref="ReopenAfterRestart"/> after the restart: a document that was closed or retracked while the restart
	/// was in flight must not be reopened on the server. A document that only a request holds is included, because that request may retry
	/// on the new connection.
	/// </remarks>
	internal IReadOnlyList<MirroredDocumentSnapshot> PrepareForRestart()
	{
		lock (_syncRoot)
			return _documents.MarkAllClosedForRestart();
	}

	/// <summary>
	/// Reopens one document captured by <see cref="PrepareForRestart"/> when it is still tracked, still holds an open or a request lease,
	/// and is not open on the server again yet.
	/// </summary>
	/// <returns>
	/// The open to send for the current tracked content, or <see langword="null"/> when the document is untracked, holds no lease (it was closed
	/// or its request finished while the restart was in flight), or is already open on the server again.
	/// </returns>
	/// <remarks>
	/// This is the guarded replay counterpart of <see cref="PrepareForRestart"/>. Unlike <see cref="SynchronizeNormalized"/> it never creates
	/// a new tracked record, so replaying a snapshot for a document the host stopped tracking cannot leave a phantom server-open document behind.
	/// </remarks>
	internal DocumentReopenDirective? ReopenAfterRestart(string filePath)
	{
		string normalizedFilePath = LocalPath.Normalize(filePath);

		lock (_syncRoot)
		{
			if (!_documents.TryGet(normalizedFilePath, out TrackedDocumentState? state))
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
	/// <param name="filePath">The local file path of the document.</param>
	/// <param name="slot">The slot that names the feature's cache.</param>
	/// <param name="read">Reads the cache; it runs under the tracker lock, so it must not call back into the tracker.</param>
	/// <param name="fallbackValue">The value returned when the document is not tracked.</param>
	/// <returns>The value the read returned, or <paramref name="fallbackValue"/> when the document is not tracked.</returns>
	internal TResult ReadPayload<TCache, TResult>(string filePath, PayloadSlot<TCache> slot, Func<TCache, TResult> read, TResult fallbackValue)
		where TCache : class, IPayloadCache, new()
	{
		return WithTrackedDocument(filePath, state => read(state.GetPayloadCache(slot)), fallbackValue);
	}

	/// <summary>Stores a payload into one feature's cache when it is not stale for the tracked document version.</summary>
	/// <remarks>
	/// The <paramref name="store"/> delegate stores the payload and reports whether the cache accepted it; it runs under the tracker lock.
	/// The producer compared the payload version against the snapshot it read. Inside the tracked-document lock, the first check
	/// fences the produce-to-store window: the tracked version must still equal the snapshot version, so a payload produced against an older snapshot
	/// cannot overwrite a payload stored for a newer one. The cache then applies its own version rule.
	/// </remarks>
	internal bool TryStorePayload<TCache>(string filePath, PayloadSlot<TCache> slot, int expectedDocumentVersion, Func<TCache, bool> store)
		where TCache : class, IPayloadCache, new()
	{
		return WithTrackedDocument(
			filePath,
			state => DocumentVersionPolicy.IsPayloadCurrent(state.Version, expectedDocumentVersion) && store(state.GetPayloadCache(slot)),
			fallbackValue: false
		);
	}

	/// <summary>Marks the specified document as closed on the server, so the next synchronization opens it again.</summary>
	/// <param name="filePath">The local file path of the document.</param>
	/// <returns><see langword="true"/> when the document was found and invalidated; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// A connection boundary calls this, because the new session never saw the document. A canceled send on a live connection
	/// calls <see cref="MarkServerContentUnknown"/> instead, because the server still holds the document open.
	/// </remarks>
	internal bool InvalidateServerSynchronization(string filePath) =>
		ResetServerSynchronization(filePath, static state => state.MarkDocumentClosed());

	/// <summary>Marks the text the server holds for a document as unknown, so the next synchronization sends the whole text.</summary>
	/// <param name="filePath">The local file path of the document.</param>
	/// <returns><see langword="true"/> when the document was found; otherwise, <see langword="false"/>.</returns>
	/// <remarks>
	/// The record stays open, so closing the document still reports the server copy to close. A record the server does not hold open stays closed.
	/// </remarks>
	internal bool MarkServerContentUnknown(string filePath) => ResetServerSynchronization(filePath, static state => state.MarkServerContentUnknown());

	private bool ResetServerSynchronization(string filePath, Action<TrackedDocumentState> markState)
	{
		return WithTrackedDocument(
			filePath,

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
	/// Executes a callback against a tracked document while holding the tracker lock, or returns the fallback value when the document is not tracked.
	/// </summary>
	private TResult WithTrackedDocument<TResult>(string filePath, Func<TrackedDocumentState, TResult> accessTrackedDocument, TResult fallbackValue)
	{
		string normalizedFilePath = LocalPath.Normalize(filePath);

		lock (_syncRoot)
			return _documents.TryGet(normalizedFilePath, out TrackedDocumentState? state) ? accessTrackedDocument(state) : fallbackValue;
	}
}
