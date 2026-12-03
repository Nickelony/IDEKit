namespace Nickelony.Lsp.Provider;

/// <summary>
/// Renames the tracked record of a document to a new URI and its server copy with it, through an exclusive operation
/// on both documents.
/// </summary>
/// <remarks>
/// A rename cancels the update queued for the vacated URI, announces both identities as invalidated,
/// and renames a close deferred by a request lease with the document. A server copy that was open is closed
/// under the old identity and opened under the new one when a server session is running. A destination that no host
/// holds open is closed on the server first and replaced, and a destination that a host holds open takes the leases
/// of the source and is reopened only when its content changes.
/// </remarks>
internal sealed class DocumentRenameCoordinator
{
	private readonly ProviderContext _context;
	private readonly ILanguageServerClient? _client;
	private readonly MirroredDocumentTracker _documents;
	private readonly DocumentOperationScheduler _scheduler;
	private readonly PendingCloseTracker _pendingCloses;
	private readonly ProviderLifecycleCoordinator _lifecycle;
	private readonly DocumentNotificationSender _notificationSender;
	private readonly DocumentSignals _signals;

	/// <param name="context">
	/// The client, the tracked documents and the disposal every provider collaborator shares.
	/// </param>
	/// <param name="scheduler">The scheduler that serializes the operations of one document.</param>
	/// <param name="pendingCloses">
	/// The tracker of the closes deferred while a request lease kept their document tracked.
	/// </param>
	/// <param name="lifecycle">The coordinator that classifies a failed send as an unavailable connection.</param>
	/// <param name="notificationSender">The sender of the open and close notifications.</param>
	/// <param name="signals">The reactions of the features that consume what happened to a document.</param>
	internal DocumentRenameCoordinator(
		ProviderContext context,
		DocumentOperationScheduler scheduler,
		PendingCloseTracker pendingCloses,
		ProviderLifecycleCoordinator lifecycle,
		DocumentNotificationSender notificationSender,
		DocumentSignals signals
	)
	{
		_context = context;
		_client = context.Client;
		_documents = context.Documents;
		_scheduler = scheduler;
		_pendingCloses = pendingCloses;
		_lifecycle = lifecycle;
		_notificationSender = notificationSender;
		_signals = signals;
	}

	/// <summary>
	/// Renames a tracked document to a new URI, mirrors the rename to the server, and announces it to the features.
	/// </summary>
	/// <returns><see langword="true"/> when the document is renamed; otherwise, <see langword="false"/>.</returns>
	internal async Task<bool> RenameAsync(
		DocumentUri oldDocumentUri,
		DocumentUri newDocumentUri,
		string content,
		CancellationToken cancellationToken,
		long? hostVersion = null
	)
	{
		if (_context.Disposal.IsDisposed || _client is null)
			return false;

		try
		{
			DocumentRenameDirective? request = await _scheduler
				.EnqueueExclusivePerDocumentAsync(
					firstDocumentUri: oldDocumentUri,
					secondDocumentUri: newDocumentUri,
					operationAsync: token => RenameCoreAsync(oldDocumentUri, newDocumentUri, content, hostVersion, cancellationToken: token),
					cancellationToken
				)
				.ConfigureAwait(false);

			if (request is not { } renameRequest)
				return false;

			_signals.Renamed(renameRequest.RenamedDocument.DocumentUri);

			// A rename that keeps the content carried the cached semantic tokens and diagnostics to the new URI, so the announced
			// state is already current and no server round-trip is needed.

			// A rename that changed the content of a server-open document behaves like an ordinary open: refresh the semantic
			// tokens and pull diagnostics for the renamed document, after the renamed or cleared state has been announced.

			// A record the server did not hold open sent no open, so a request for its new URI would ask about a document the
			// server lacks.
			if (ContentChangedByRename(renameRequest))
				_signals.Synchronized(renameRequest.RenamedDocument, DocumentSynchronizationKind.Open);

			return true;
		}
		// A rename runs with no caller cancellation token of its own: an OperationCanceledException can only be
		// disposal-driven and stays with the observed background task (the observer treats it as expected teardown).
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// Already invalidated by the send-site catch inside the exclusive rename operation. A disposal race needs no
			// unavailable transition.
			if (!_context.Disposal.IsDisposed)
				_lifecycle.MarkConnectionUnavailable();

			return false;
		}
	}

	/// <summary>
	/// Renames the tracked record and its server copy: closes the previous identity and opens the renamed document
	/// when a server session is running.
	/// </summary>
	/// <returns>The rename request when the document is renamed; otherwise, <see langword="null"/>.</returns>
	/// <remarks>
	/// The caller must run inside the exclusive rename operation.
	/// </remarks>
	private async Task<DocumentRenameDirective?> RenameCoreAsync(
		DocumentUri oldDocumentUri,
		DocumentUri newDocumentUri,
		string content,
		long? hostVersion,
		CancellationToken cancellationToken
	)
	{
		if (_client is null)
			return null;

		MirroredDocumentRenameResult result = _documents.Rename(oldDocumentUri, newDocumentUri, content, hostVersion);

		if (result.Directive is not { } renameRequest)
			return null;

		// The rename vacated the old identity; cancel an update queued behind this exclusive rename operation for it so
		// the update cannot recreate a tracked record under the old URI. Destination updates are deliberately
		// left queued: they were requested after the rename call and carry newer content for the new identity.
		_scheduler.CancelLatestUpdate(oldDocumentUri);

		// The rename vacated the old identity and the destination identity may already have had a refresh in
		// flight; cancel each so neither can re-store tokens or raise an update for a URI this rename changed.
		_signals.Invalidated(oldDocumentUri);
		_signals.Invalidated(newDocumentUri);

		// A close deferred while a request lease kept the old URI tracked follows the renamed document, so the
		// eventual request release still completes it. A destination that a host holds open has no deferred close
		// to keep, and one that was replaced loses the close it had deferred.
		if (renameRequest.MergedIntoDestination)
		{
			_pendingCloses.Cancel(oldDocumentUri);
		}
		else
		{
			_pendingCloses.Cancel(newDocumentUri);
			_pendingCloses.Rename(oldDocumentUri, newDocumentUri);
		}

		if (!renameRequest.SendsToServer)
			return renameRequest;

		// The startup-succeeded flag is not consulted here either (see CloseDocument): during a restart replay
		// the server is already running, and a document that the replay reopened carries a live server copy that
		// the rename must follow.
		if (!_client.IsReady)
		{
			_documents.InvalidateServerSynchronization(newDocumentUri);
			return renameRequest;
		}

		try
		{
			// The replaced destination closes first: it holds the URI the renamed document opens under.
			if (renameRequest.ReplacedDocument is not null)
			{
				await _notificationSender
					.SendAsync(
						new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, renameRequest.ReplacedDocument),
						cancellationToken
					)
					.ConfigureAwait(false);
			}

			if (renameRequest.PreviousDocument is not null)
			{
				await _notificationSender
					.SendAsync(
						new DocumentSynchronizationDirective(DocumentSynchronizationKind.Close, renameRequest.PreviousDocument),
						cancellationToken
					)
					.ConfigureAwait(false);
			}

			if (renameRequest.ReopenServerDocument)
			{
				await _notificationSender
					.SendAsync(
						new DocumentSynchronizationDirective(DocumentSynchronizationKind.Open, renameRequest.RenamedDocument),
						cancellationToken
					)
					.ConfigureAwait(false);
			}
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// A connection boundary or a disposal race invalidates the renamed document's server copy before the failure
			// propagates, so the next synchronization opens it again under the new URI.
			if (!_context.Disposal.IsDisposed)
				TrackedSynchronization.Invalidate(_documents, _signals, newDocumentUri);

			throw;
		}

		return renameRequest;
	}

	/// <summary>
	/// Determines whether a rename changed the content of a document the server held open, so the reopened document
	/// needs a fresh semantic-token refresh and diagnostics pull.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the server held the document open and the rename
	/// changed its content; otherwise, <see langword="false"/>.
	/// </returns>
	/// <remarks>
	/// A rename that keeps the content carries its cached payloads along unchanged. A record the server did not hold
	/// open sends no open, so it has nothing to refresh until a later synchronization opens it.
	/// </remarks>
	private static bool ContentChangedByRename(DocumentRenameDirective renameRequest)
	{
		if (!renameRequest.ReopenServerDocument)
			return false;

		// A destination that took the rename reopens only when its content changed, and a renamed record reopens with the content it had.
		return renameRequest.MergedIntoDestination
			|| (
				renameRequest.PreviousDocument is { } previousDocument
				&& !string.Equals(previousDocument.Content, renameRequest.RenamedDocument.Content, StringComparison.Ordinal)
			);
	}
}
