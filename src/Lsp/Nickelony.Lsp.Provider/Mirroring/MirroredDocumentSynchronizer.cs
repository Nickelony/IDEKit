using System.Collections.Concurrent;
using Nickelony.Lsp.Protocol;

namespace Nickelony.Lsp.Provider;

/// <summary>Mirrors the host's documents to the language server through one lane per document.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Every operation on one document runs in that document's lane, so the tracked record, the server copy
/// and the temporary request leases never see two operations at once. An operation never starts the connection:
/// each entry point ensures it before the operation runs and the operation only observes the readiness snapshot,
/// because a restart replays the tracked documents through the same scheduler.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each entry point reserves its place among the calls on the document when the host
/// makes the call, and only then waits for the connection, so the calls reach the document's lane in the order
/// the host made them, whichever order their waits end in. A call completes its reservation on every exit path:
/// an update when it has joined the scheduler, so a later update can still supersede it, and the other calls
/// when they have finished.
/// </description>
/// </item>
/// <item>
/// <description>
/// The synchronizer announces what happened to a document through <see cref="DocumentSignals"/>
/// and knows nothing of the features that consume the signals: the order in which they react belongs to the provider
/// that composes them.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class MirroredDocumentSynchronizer
{
	// The number of extra attempts an open or an update makes while a startup or restart-replay flow settles.
	private const int MaxOpenDeferralRetries = 2;

	// The text of the host's newest open or update of each document, which a skipped update retries only while it is still the newest.
	private readonly ConcurrentDictionary<DocumentUri, HostText> _newestHostTexts;
	private long _hostTextStamp;

	// The documents whose skipped update has not finished its retry, which a save waits for.
	private readonly OwedRetryTracker _owedRetries;

	private readonly ProviderContext _context;
	private readonly ILanguageServerClient? _client;
	private readonly MirroredDocumentTracker _documents;
	private readonly DocumentOperationScheduler _scheduler;
	private readonly PendingCloseTracker _pendingCloses;
	private readonly ProviderLifecycleCoordinator _lifecycle;
	private readonly DocumentNotificationSender _notificationSender;
	private readonly DocumentCloser _closer;
	private readonly DocumentRenameCoordinator _renamer;
	private readonly DocumentSignals _signals;
	private readonly LanguageServerFeatureProviderTestHooks _testHooks;

	/// <param name="context">The collaborators the synchronizer runs against.</param>
	internal MirroredDocumentSynchronizer(MirroredDocumentSynchronizerContext context)
	{
		_context = context.Provider;
		_client = _context.Client;
		_documents = _context.Documents;
		_scheduler = context.Scheduler;
		_pendingCloses = context.PendingCloses;
		_lifecycle = context.Lifecycle;
		_notificationSender = context.NotificationSender;
		_closer = context.Closer;
		_renamer = context.Renamer;
		_signals = context.Signals;
		_testHooks = context.TestHooks;

		_newestHostTexts = new(_documents.Comparer);
		_owedRetries = new OwedRetryTracker(_documents.Comparer);
	}

	/// <summary>
	/// Opens a document: cancels its pending update, then ensures the connection and synchronizes the open
	/// in the background.
	/// </summary>
	internal void Open(DocumentUri documentUri, string content, long? hostVersion = null)
	{
		_scheduler.CancelLatestUpdate(documentUri);

		CallOrderTracker.CallReservation reservation = _scheduler.ReserveCall(documentUri);
		HostText hostText = RecordHostText(documentUri, content, hostVersion);

		_context.ObserveBackgroundTask(OpenDocumentAsync(reservation, documentUri, hostVersion, content, hostText), $"Document open '{documentUri}'");
	}

	/// <summary>
	/// Synchronizes the latest content of a document in the background, coalescing it with the updates still pending
	/// for the document.
	/// </summary>
	internal void Update(DocumentUri documentUri, string content, long? hostVersion = null)
	{
		CallOrderTracker.CallReservation reservation = _scheduler.ReserveCall(documentUri);
		HostText hostText = RecordHostText(documentUri, content, hostVersion);

		_context.ObserveBackgroundTask(
			UpdateDocumentAsync(reservation, documentUri, hostVersion, content, hostText),
			$"Document change '{documentUri}'"
		);
	}

	/// <summary>Closes a document: releases one open lease, or all of them, in the background.</summary>
	/// <param name="documentUri">The URI of the document.</param>
	/// <param name="releaseAllOpenLeases">
	/// <see langword="true"/> to release every open lease, for a document that leaves the schemes
	/// the provider serves; otherwise, one lease.
	/// </param>
	/// <remarks>
	/// The close cancels no update, so every update the host made before it reaches the server first.
	/// </remarks>
	internal void Close(DocumentUri documentUri, bool releaseAllOpenLeases = false)
	{
		CallOrderTracker.CallReservation reservation = _scheduler.ReserveCall(documentUri);
		_context.ObserveBackgroundTask(CloseDocumentAsync(reservation, documentUri, releaseAllOpenLeases), $"Document close '{documentUri}'");
	}

	/// <summary>Tells the server in the background that the file of a tracked document was written.</summary>
	/// <remarks>
	/// The save takes its place among the calls on the document when the host makes it, and it runs
	/// on the document's lane, so it reaches the server after every change the host made before it. It never starts
	/// the connection and does not refresh the document, because it changes no text.
	/// </remarks>
	internal void Save(DocumentUri documentUri)
	{
		CallOrderTracker.CallReservation reservation = _scheduler.ReserveCall(documentUri);
		_context.ObserveBackgroundTask(MarkDocumentSavedAsync(reservation, documentUri), $"Document save '{documentUri}'");
	}

	/// <summary>Renames a tracked document to a new URI in the background.</summary>
	internal void Rename(DocumentUri oldDocumentUri, DocumentUri newDocumentUri, string content, long? hostVersion = null)
	{
		CallOrderTracker.CallReservation reservation = _scheduler.ReserveCall(oldDocumentUri, newDocumentUri);

		_context.ObserveBackgroundTask(
			RenameDocumentAsync(reservation, oldDocumentUri, newDocumentUri, content, hostVersion),
			$"Document rename '{oldDocumentUri}' to '{newDocumentUri}'"
		);
	}

	/// <summary>
	/// Synchronizes the document a request is about to ask the server for, acquiring the request's temporary lease.
	/// </summary>
	/// <returns>
	/// <see langword="true"/> when the tracked state is up to date for the request; otherwise, <see langword="false"/>.
	/// </returns>
	internal async Task<bool> SynchronizeForRequestAsync(
		DocumentUri documentUri,
		string content,
		DocumentRequestLease requestLease,
		CancellationToken cancellationToken
	)
	{
		DocumentSynchronizationResult result = await SynchronizeDocumentAsync(
				documentUri,
				hostVersion: null,
				content,
				mode: DocumentSynchronizationMode.Request,
				requestLease,
				cancellationToken
			)
			.ConfigureAwait(false);

		// A document that was only committed locally is not up to date on the server, so the request has nothing to ask about.
		return result.Succeeded;
	}

	/// <summary>Ensures the connection outside the document's lane and then opens the document.</summary>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// The connection must be ensured before an operation runs:
	/// a restart replay queues per-document scheduler operations, and queueing them from inside an operation
	/// is rejected by the scheduler and can deadlock the operation's own lane
	/// while it waits on the startup lock. An operation therefore never starts the connection itself; it only observes
	/// <see cref="ProviderLifecycleCoordinator.IsConnectionReady"/> after this flow returns.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// Unlike an update, an open cannot be re-established by a later operation that supplies content: the open lease
	/// the host acquired must not be dropped. When the open's operation ran while a startup or a restart replay
	/// owned the tracked records, or while the provider had cleared its startup flag but the client was still ready,
	/// this flow retries the open while a new startup settles, up to <see cref="MaxOpenDeferralRetries"/> retries.
	/// A retry whose start fails records the open locally for the next replay
	/// unless the client is ready or a replay is pending, and a connection that keeps failing leaves the open unapplied
	/// like every other failed-startup operation.
	/// </description>
	/// </item>
	/// </list>
	/// </remarks>
	private async Task OpenDocumentAsync(
		CallOrderTracker.CallReservation reservation,
		DocumentUri documentUri,
		long? hostVersion,
		string content,
		HostText hostText
	)
	{
		try
		{
			await _lifecycle.TryEnsureStartedForOperationAsync(CancellationToken.None).ConfigureAwait(false);

			if (!await WaitForTurnAsync(reservation).ConfigureAwait(false))
				return;

			DocumentSynchronizationResult result = await SynchronizeDocumentAsync(
					documentUri,
					hostVersion,
					content,
					mode: DocumentSynchronizationMode.Open,
					requestLease: null,
					cancellationToken: CancellationToken.None
				)
				.ConfigureAwait(false);

			// The reservation stays until the last attempt, so a call the host made after this one cannot join the lane between two attempts.
			// Only a skipped open retries: a committed one is recorded for the next replay, and a failed one is not owed.
			for (int attempt = 0; attempt < MaxOpenDeferralRetries && result.Outcome == DocumentMirrorOutcome.SkippedWhileUnavailable; attempt++)
			{
				bool started = await _lifecycle.TryEnsureStartedForOperationAsync(CancellationToken.None).ConfigureAwait(false);

				// A failed start still lets the open record itself locally unless the client is ready or a replay is pending: the
				// start that made the previous attempt skip has settled, and the next replay carries the record.
				result = await SynchronizeDocumentAsync(
						documentUri,
						hostVersion,
						content,
						mode: DocumentSynchronizationMode.Open,
						requestLease: null,
						cancellationToken: CancellationToken.None
					)
					.ConfigureAwait(false);

				if (!started)
					break;
			}
		}
		finally
		{
			reservation.Complete();
			ForgetHostText(documentUri, hostText);
		}
	}

	/// <summary>Ensures the connection outside the document's lane and then synchronizes the latest update.</summary>
	/// <remarks>
	/// <para>
	/// See <see cref="OpenDocumentAsync"/> for why the connection is ensured outside the lane.
	/// </para>
	/// <para>
	/// An update that ran while a startup or restart replay owned the tracked records was skipped, so its text
	/// never reached the tracker. The update retries once the startup settles, like an open, but only while no later
	/// open or update of the document states newer text.
	/// </para>
	/// <para>
	/// A save that reached the lane behind a skipped update waits for the retry, so it follows the change
	/// the retry sends.
	/// </para>
	/// </remarks>
	private async Task UpdateDocumentAsync(
		CallOrderTracker.CallReservation reservation,
		DocumentUri documentUri,
		long? hostVersion,
		string content,
		HostText hostText
	)
	{
		var lease = new OwedRetryTracker.RetryLease();

		try
		{
			await _lifecycle.TryEnsureStartedForOperationAsync(CancellationToken.None).ConfigureAwait(false);

			if (!await WaitForTurnAsync(reservation).ConfigureAwait(false))
				return;

			DocumentMirrorOutcome? outcome = await SynchronizeLatestDocumentAsync(reservation, documentUri, hostVersion, content, retryLease: lease)
				.ConfigureAwait(false);

			if (outcome == DocumentMirrorOutcome.SkippedWhileUnavailable)
				await RetrySkippedUpdateAsync(documentUri, hostText).ConfigureAwait(false);
		}
		finally
		{
			reservation.Complete();
			ForgetHostText(documentUri, hostText);
			_owedRetries.Settle(documentUri, lease);
		}
	}

	/// <summary>Retries a skipped update while a startup or restart replay settles, as an open does.</summary>
	/// <remarks>
	/// The retry applies the text of <paramref name="hostText"/> only while it is the newest text the host stated
	/// for the document and the document is still tracked. The check runs in the document's lane, so a close or a later
	/// call that is already queued has run first, and the retry never overwrites the text of a later call or recreates
	/// a closed document.
	/// </remarks>
	private async Task RetrySkippedUpdateAsync(DocumentUri documentUri, HostText hostText)
	{
		for (int attempt = 0; attempt < MaxOpenDeferralRetries; attempt++)
		{
			bool started = await _lifecycle.TryEnsureStartedForOperationAsync(CancellationToken.None).ConfigureAwait(false);

			_testHooks.UpdateRetryObserver?.Invoke(documentUri);

			DocumentSynchronizationResult result = await SynchronizeDocumentAsync(
					documentUri,
					hostVersion: hostText.HostVersion,
					content: hostText.Content,
					mode: DocumentSynchronizationMode.Update,
					requestLease: null,
					cancellationToken: CancellationToken.None,

					appliesInLane: () =>
						_newestHostTexts.TryGetValue(documentUri, out HostText? newest) && newest == hostText && _documents.IsTracked(documentUri)
				)
				.ConfigureAwait(false);

			if (result.Outcome != DocumentMirrorOutcome.SkippedWhileUnavailable || !started)
				return;
		}
	}

	/// <summary>Records the text of an open or an update as the newest the host stated for the document.</summary>
	private HostText RecordHostText(DocumentUri documentUri, string content, long? hostVersion)
	{
		var hostText = new HostText(Interlocked.Increment(ref _hostTextStamp), content, hostVersion);

		_newestHostTexts[documentUri] = hostText;

		return hostText;
	}

	/// <summary>Forgets the text of a call that ended, unless a later call recorded its own.</summary>
	private void ForgetHostText(DocumentUri documentUri, HostText hostText) =>
		_newestHostTexts.TryRemove(new KeyValuePair<DocumentUri, HostText>(documentUri, hostText));

	/// <summary>Closes the document once the calls the host made before the close have joined the scheduler.</summary>
	private async Task CloseDocumentAsync(CallOrderTracker.CallReservation reservation, DocumentUri documentUri, bool releaseAllOpenLeases)
	{
		try
		{
			if (!await WaitForTurnAsync(reservation).ConfigureAwait(false))
				return;

			await _closer.CloseDocumentAsync(documentUri, CancellationToken.None, releaseAllOpenLeases).ConfigureAwait(false);
		}
		finally
		{
			reservation.Complete();
		}
	}

	/// <summary>Sends the save once the calls the host made before it have joined the scheduler.</summary>
	/// <remarks>
	/// The operation sends nothing unless the tracker holds the document open on the server, so a save of a document
	/// the server does not hold, or of one a restart has not reopened yet, sends nothing. The notification carries
	/// the tracked text, which is the text of the last change the operation sent. A send that fails
	/// with an <see cref="IOException"/> or an <see cref="ObjectDisposedException"/> marks the connection unavailable,
	/// as a failed open or change does; the tracked server copy stays as it is, because a save
	/// changes no text. A save that finds a skipped update of the document with its retry still owed leaves the lane,
	/// waits for the retry and queues again, so it follows the retried change.
	/// </remarks>
	private async Task MarkDocumentSavedAsync(CallOrderTracker.CallReservation reservation, DocumentUri documentUri)
	{
		try
		{
			if (!await WaitForTurnAsync(reservation).ConfigureAwait(false))
				return;

			Task? owedRetry;

			do
			{
				owedRetry = null;

				await _scheduler
					.EnqueuePerDocumentAsync(
						documentUri,

						async token =>
						{
							// An update that this lane skipped before the save still owes its change to the server, which the save must follow, so
							// the save leaves the lane and queues again once the retry ended.
							if (_owedRetries.PendingFor(documentUri) is { } pending)
							{
								owedRetry = pending;
								return false;
							}

							if (_documents.GetOpenDocumentSnapshot(documentUri) is not { } document)
								return false;

							return await _notificationSender
								.SendAsync(new DocumentSynchronizationDirective(DocumentSynchronizationKind.Save, document), token)
								.ConfigureAwait(false);
						},

						CancellationToken.None
					)
					.ConfigureAwait(false);

				if (owedRetry is not null)
					await owedRetry.ConfigureAwait(false);
			} while (owedRetry is not null);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// Nothing is logged: the failure is a lost connection, which the client logs when it detaches the session and the restart logs when
			// it replays the documents, so a line here would repeat it for every save. The save changed no text, so no tracked copy needs
			// invalidating. A disposal race needs no unavailable transition.
			if (!_context.Disposal.IsDisposed)
				_lifecycle.MarkConnectionUnavailable();
		}
		finally
		{
			reservation.Complete();
		}
	}

	/// <summary>
	/// Renames the document once the calls the host made before the rename have joined the scheduler.
	/// </summary>
	private async Task RenameDocumentAsync(
		CallOrderTracker.CallReservation reservation,
		DocumentUri oldDocumentUri,
		DocumentUri newDocumentUri,
		string content,
		long? hostVersion
	)
	{
		try
		{
			if (!await WaitForTurnAsync(reservation).ConfigureAwait(false))
				return;

			await _renamer
				.RenameAsync(oldDocumentUri, newDocumentUri, content, cancellationToken: CancellationToken.None, hostVersion)
				.ConfigureAwait(false);
		}
		finally
		{
			reservation.Complete();
		}
	}

	/// <summary>Waits until every call the host made before this one has joined the scheduler.</summary>
	/// <returns>
	/// <see langword="true"/> when the call
	/// may join the scheduler; otherwise, <see langword="false"/> because the provider is disposing.
	/// </returns>
	/// <remarks>
	/// The wait is already complete when no earlier call is pending, so the call joins the scheduler
	/// before the host's call returns. Disposal ends the wait, so a call behind a stalled one never outlives
	/// the provider.
	/// </remarks>
	private async Task<bool> WaitForTurnAsync(CallOrderTracker.CallReservation reservation)
	{
		try
		{
			await reservation.WaitForTurnAsync(_context.Disposal.Token).ConfigureAwait(false);
			return true;
		}
		catch (OperationCanceledException) when (_context.Disposal.IsDisposed)
		{
			return false;
		}
	}

	/// <summary>
	/// Coalesces a document update into the latest-update registration and synchronizes it when the registration runs.
	/// </summary>
	/// <returns>
	/// The outcome of the synchronization
	/// the scheduled update ran; otherwise, <see langword="null"/> when the update was superseded,
	/// the provider is disposed, no client is configured, or a connection failure interrupted the update.
	/// </returns>
	/// <remarks>
	/// The update's reservation completes once the update has joined the scheduler. An update that the lane skipped
	/// records the retry it owes in <paramref name="retryLease"/> before the lane moves on to the next operation.
	/// </remarks>
	private async Task<DocumentMirrorOutcome?> SynchronizeLatestDocumentAsync(
		CallOrderTracker.CallReservation reservation,
		DocumentUri documentUri,
		long? hostVersion,
		string content,
		OwedRetryTracker.RetryLease retryLease
	)
	{
		if (_context.Disposal.IsDisposed)
			return null;

		if (_client is null)
		{
			_lifecycle.ReportClientUnavailableFailure();
			return null;
		}

		try
		{
			DocumentMirrorOutcome? outcome = null;

			// The latest-update node runs the synchronization as the scheduled operation itself. Queueing an inner
			// per-document operation from inside the delegate would deadlock the document's lane, so the in-operation
			// synchronization must not enqueue again.
			Task queued = _scheduler.EnqueueLatestUpdateAsync(
				documentUri,

				async token =>
				{
					DocumentSynchronizationResult result = await SynchronizeDocumentInSlotAsync(
							documentUri,
							hostVersion,
							content,
							mode: DocumentSynchronizationMode.Update,
							requestLease: null,
							cancellationToken: token
						)
						.ConfigureAwait(false);

					outcome = result.Outcome;

					if (outcome == DocumentMirrorOutcome.SkippedWhileUnavailable)
						_owedRetries.Owe(documentUri, retryLease);
				},

				reservation
			);

			// The enqueue has joined the scheduler once it returns, so the update that comes next may supersede this one while it waits for its turn
			// on the lane; completing the reservation later would run every update of a burst one after the other.
			reservation.Complete();

			await queued.ConfigureAwait(false);

			return outcome;
		}
		catch (OperationCanceledException) when (_context.Disposal.IsDisposed)
		{
			// Disposal-driven cancellation surfaces as the documented null result.
			return null;
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// The tracked synchronization was already invalidated by the send-site catch inside the operation;
			// invalidating again here would run after the lane released it and could mark the document closed
			// after a queued operation already reopened it. A disposal race needs no unavailable transition, and
			// TrySetState ignores one anyway.
			if (!_context.Disposal.IsDisposed)
				_lifecycle.MarkConnectionUnavailable();

			return null;
		}
	}

	// A non-null appliesInLane runs in the document's lane before the synchronization, which it leaves out with
	// DocumentMirrorOutcome.NotApplied when the check returns false.
	private async Task<DocumentSynchronizationResult> SynchronizeDocumentAsync(
		DocumentUri documentUri,
		long? hostVersion,
		string content,
		DocumentSynchronizationMode mode,
		DocumentRequestLease? requestLease,
		CancellationToken cancellationToken,
		Func<bool>? appliesInLane = null
	)
	{
		cancellationToken.ThrowIfCancellationRequested();

		if (_context.Disposal.IsDisposed)
			return new(DocumentMirrorOutcome.Failed, Document: null);

		if (_client is null)
		{
			_lifecycle.ReportClientUnavailableFailure();
			return new(DocumentMirrorOutcome.Failed, Document: null);
		}

		try
		{
			return await _scheduler
				.EnqueuePerDocumentAsync(
					documentUri,

					token =>
						appliesInLane is not null && !appliesInLane()
							? Task.FromResult(new DocumentSynchronizationResult(DocumentMirrorOutcome.NotApplied, Document: null))
							: SynchronizeDocumentInSlotAsync(documentUri, hostVersion, content, mode, requestLease, cancellationToken: token),

					cancellationToken
				)
				.ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
		{
			throw;
		}
		catch (OperationCanceledException) when (_context.Disposal.IsDisposed)
		{
			// Disposal-driven cancellation surfaces as the documented false result.
			return new(DocumentMirrorOutcome.Failed, Document: null);
		}
		catch (OperationCanceledException)
		{
			// An unowned cancellation (neither the caller token nor disposal) is classified like the runner
			// classifies it: the documented false result instead of a leaked cancellation.
			return new(DocumentMirrorOutcome.Failed, Document: null);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// Already invalidated by the send-site catch inside the per-document lane; see
			// SynchronizeLatestDocumentAsync. A disposal race needs no unavailable transition.
			if (!_context.Disposal.IsDisposed)
				_lifecycle.MarkConnectionUnavailable();

			return new(DocumentMirrorOutcome.Failed, Document: null);
		}
	}

	/// <summary>
	/// Synchronizes one document while its lane is already held and refreshes the language-specific state after a sent
	/// notification that the mode refreshes.
	/// </summary>
	/// <remarks>
	/// The operation must not start or restart the connection; the entry points ensure it before the operation runs
	/// (see <see cref="OpenDocumentAsync"/>).
	/// </remarks>
	private async Task<DocumentSynchronizationResult> SynchronizeDocumentInSlotAsync(
		DocumentUri documentUri,
		long? hostVersion,
		string content,
		DocumentSynchronizationMode mode,
		DocumentRequestLease? requestLease,
		CancellationToken cancellationToken
	)
	{
		DocumentSynchronizationResult result;

		try
		{
			result = await SynchronizeDocumentCoreAsync(documentUri, hostVersion, content, mode, requestLease, cancellationToken)
				.ConfigureAwait(false);
		}
		finally
		{
			// An open lease cancels a close that was deferred while a temporary request lease kept the
			// document tracked: the host holds the document open again, so the deferred close must not run later.
			// This runs even when the synchronization throws, because the host acquired the open lease by
			// requesting the open regardless of whether the synchronization succeeded.
			if (mode.AcquiresOpenLease)
				_pendingCloses.Cancel(documentUri);
		}

		// A change the negotiated synchronization mode could not express does not advance the server's copy, so a refresh
		// computed from it would describe stale content (stale semantic tokens, for example).

		// A request-driven change refreshes too: the host's update with the same text finds nothing to send afterwards, so it
		// would refresh nothing, and the tokens the server computed for the earlier text would stay. A request-driven open is
		// the temporary open of a document the host does not show, so it refreshes nothing.

		// The host's open that takes the first open lease of a document the server already holds with the same text, such as
		// one a request mirrored, sends nothing and refreshes, because the host shows the document for the first time.
		if (
			result.Outcome == DocumentMirrorOutcome.SucceededAndAnnounced
			&& result.Document is { } synchronizedDocument
			&& result.AnnouncedKind is { } announcedKind
			&& (mode.RefreshesAfterOpen || announcedKind == DocumentSynchronizationKind.Change)
		)
		{
			_signals.Synchronized(synchronizedDocument, announcedKind);
		}

		return result;
	}

	/// <summary>Synchronizes one document and classifies the final synchronization result for the caller.</summary>
	/// <remarks>
	/// <para>
	/// When the connection is not ready, the content is committed locally only while the client is down and no restart
	/// replay owns the tracked records, so a local commit cannot reopen a record that the guarded replay then skips,
	/// and cannot claim a copy that a live session never received.
	/// </para>
	/// <para>
	/// A fault raised by the document tracker propagates unchanged: the tracker produces the record
	/// this synchronization mirrors, so a contained fault could not produce a truthful result and would also swallow
	/// the tracker's deliberate contract exceptions (an already-bound request lease, for example).
	/// The identity-bound request lease is still released on that path because the caller releases it by identity
	/// once it is bound.
	/// </para>
	/// </remarks>
	private async Task<DocumentSynchronizationResult> SynchronizeDocumentCoreAsync(
		DocumentUri documentUri,
		long? hostVersion,
		string content,
		DocumentSynchronizationMode mode,
		DocumentRequestLease? requestLease,
		CancellationToken cancellationToken
	)
	{
		bool shouldTrackLocallyWhileUnavailable = mode.AcquiresOpenLease || _documents.IsTracked(documentUri);
		bool includeChangeRange = _client?.NegotiatedCapabilities.TextDocumentSyncKind == TextDocumentSyncKind.Incremental;

		// An operation never starts or restarts the connection: the entry points ensure it before the operation runs (see
		// EnsureConnectionStartedAsync and OpenDocumentAsync), and the operation only observes the readiness snapshot.
		if (!_lifecycle.IsConnectionReady)
		{
			// A restart attempt or a pending replay owns the tracked records, and a commit that lands after the replay snapshot
			// would claim a server copy that was never sent. A ready client has no replay at all, because only a start that finds
			// the client down takes the snapshot.

			// The lifecycle decides and commits under the startup lock and skips the commit in those cases; the skip is reported
			// so an entry point that owes the host a guaranteed effect can retry. A terminally failed provider is skipped too,
			// because it never retries.
			bool committedLocally =
				shouldTrackLocallyWhileUnavailable
				&& _lifecycle.TryCommitWhileUnavailable(() =>
					_documents.Synchronize(
						documentUri,
						content,
						leases: mode.Leases & DocumentLeaseKinds.Open,
						includeChangeRange,
						requestLease: null,
						hostVersion
					)
				);

			// A start that finished before the commit attempt left the connection ready, so the document is mirrored below.
			if (committedLocally)
				return new(DocumentMirrorOutcome.CommittedLocally, Document: null);

			if (!_lifecycle.IsConnectionReady)
				return new(DocumentMirrorOutcome.SkippedWhileUnavailable, Document: null);
		}

		// The tracker binds the lease while it holds its tracker lock, so the request pipeline releases it on every
		// exit path, including a failed send.
		DocumentSynchronizationCommitResult commit = _documents.Synchronize(
			documentUri,
			content,
			leases: mode.Leases,
			includeChangeRange,
			requestLease,
			hostVersion
		);

		// A null directive means the tracker already mirrors the document, so nothing is sent. The host's first open of such a document hands it to
		// the features that refresh, because a request mirrored it and a request refreshes nothing.
		if (commit.Directive is not { } pendingRequest)
		{
			return commit.OpenedHeldDocument is { } heldDocument
				? new(DocumentMirrorOutcome.SucceededAndAnnounced, heldDocument, DocumentSynchronizationKind.Open)
				: new(DocumentMirrorOutcome.Succeeded, Document: null);
		}

		bool notificationDelivered;

		try
		{
			notificationDelivered = await _notificationSender.SendAsync(pendingRequest, cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception) when (exception is IOException or ObjectDisposedException)
		{
			// A connection boundary or a disposal race invalidates the tracked server copy before the failure
			// propagates, so the next synchronization reopens the document instead of trusting an unsent change.
			if (!_context.Disposal.IsDisposed)
				TrackedSynchronization.Invalidate(_documents, _signals, documentUri);

			throw;
		}
		catch (OperationCanceledException)
		{
			// The content and version were committed before the send, so a cancellation that aborts the send (an open or rename
			// cancels a running update, or the caller cancels a request) leaves the tracked record claiming a server state that
			// may not have been delivered.

			// The client had already handed the notification to the connection unless the token fired before its check, so the
			// server's copy holds unknown content: mark the text unknown instead of closing the record.

			// The next synchronization sends the whole text, which is right whether or not the canceled notification arrived, and
			// a close of the document still sends didClose. An open is sent without the token, so this catch never leaves a
			// document that the server was not told about.
			if (!_context.Disposal.IsDisposed)
				TrackedSynchronization.MarkContentUnknown(_documents, _signals, documentUri);

			throw;
		}

		// A server that asked for no open and close still answers requests for the document by its URI, so an open that is not sent hands the
		// document to the features that refresh, as the restart replay does.
		bool openNotOwed = pendingRequest.Kind == DocumentSynchronizationKind.Open && !_notificationSender.SendsOpenAndClose;

		return notificationDelivered || openNotOwed
			? new(DocumentMirrorOutcome.SucceededAndAnnounced, pendingRequest.Document, pendingRequest.Kind)
			: new(DocumentMirrorOutcome.Succeeded, pendingRequest.Document);
	}

	/// <summary>The text of one open or update call of the host.</summary>
	/// <param name="Stamp">The order in which the host made its calls, so a larger stamp is a later call.</param>
	/// <param name="Content">The text the call stated.</param>
	/// <param name="HostVersion">
	/// The host's version of the text, or <see langword="null"/> when the host stated none.
	/// </param>
	private sealed record HostText(long Stamp, string Content, long? HostVersion);

	/// <summary>Describes the result of one document synchronization.</summary>
	/// <param name="Outcome">How far the synchronization got.</param>
	/// <param name="Document">The synchronized document snapshot, when one remains tracked.</param>
	/// <param name="AnnouncedKind">
	/// The kind of the notification that was sent, or <see cref="DocumentSynchronizationKind.Open"/> when the open
	/// stood unsent because the server needed none; otherwise, <see langword="null"/>.
	/// </param>
	private readonly record struct DocumentSynchronizationResult(
		DocumentMirrorOutcome Outcome,
		MirroredDocumentSnapshot? Document,
		DocumentSynchronizationKind? AnnouncedKind = null
	)
	{
		/// <summary>Whether the tracked state is up to date, whether or not a notification was needed.</summary>
		/// <remarks>
		/// A document that was only committed locally does not count, because the server never received it.
		/// </remarks>
		internal bool Succeeded => Outcome is DocumentMirrorOutcome.Succeeded or DocumentMirrorOutcome.SucceededAndAnnounced;
	}

	/// <summary>
	/// Classifies how far one document synchronization got in mirroring the document to the language server.
	/// </summary>
	private enum DocumentMirrorOutcome
	{
		/// <summary>
		/// The synchronization failed or was canceled, so nothing is guaranteed about the server's copy.
		/// </summary>
		Failed,

		/// <summary>The connection was down, so the content was recorded in the tracker without a send.</summary>
		/// <remarks>
		/// The next start replays the record, so an entry point does not retry, and a request that needs the server's
		/// copy of the document finds none.
		/// </remarks>
		CommittedLocally,

		/// <summary>
		/// The not-ready path declined to apply the operation at all: nothing was committed locally
		/// and nothing was sent.
		/// </summary>
		/// <remarks>
		/// An entry point that owes the host a guaranteed effect can retry it once the startup flow settles.
		/// </remarks>
		SkippedWhileUnavailable,

		/// <summary>
		/// The operation's own check found, when its turn in the lane came, that a later call or a close
		/// had made it obsolete, so it changed nothing.
		/// </summary>
		NotApplied,

		/// <summary>
		/// The tracked state is up to date and no notification was sent, either because the server already mirrors
		/// it or because the negotiated mode could not express the change.
		/// </summary>
		Succeeded,

		/// <summary>The tracked state is up to date and the server holds it.</summary>
		/// <remarks>
		/// An <c>Open</c> or <c>Change</c> notification was sent, or the open stood unsent because the server asked
		/// for no open and close, or because the server already held the document the host opened.
		/// </remarks>
		SucceededAndAnnounced,
	}

	/// <summary>
	/// Describes how one document synchronization acquires leases and whether an open it sends refreshes
	/// language-specific state.
	/// </summary>
	/// <param name="Leases">The leases the synchronization acquires for the document.</param>
	/// <param name="RefreshesAfterOpen">
	/// Whether a sent open refreshes language-specific state; a sent change always does.
	/// </param>
	private readonly record struct DocumentSynchronizationMode(DocumentLeaseKinds Leases, bool RefreshesAfterOpen)
	{
		internal bool AcquiresOpenLease => (Leases & DocumentLeaseKinds.Open) != 0;

		/// <summary>An explicit document open: acquires an open lease and refreshes language-specific state.</summary>
		internal static DocumentSynchronizationMode Open { get; } = new(DocumentLeaseKinds.Open, RefreshesAfterOpen: true);

		/// <summary>
		/// A coalesced content update: keeps the existing leases and refreshes language-specific state.
		/// </summary>
		internal static DocumentSynchronizationMode Update { get; } = new(DocumentLeaseKinds.None, RefreshesAfterOpen: true);

		/// <summary>
		/// A request-driven synchronization: acquires only a temporary request lease and refreshes after a change only.
		/// </summary>
		internal static DocumentSynchronizationMode Request { get; } = new(DocumentLeaseKinds.Request, RefreshesAfterOpen: false);
	}
}
