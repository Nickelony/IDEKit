namespace Nickelony.Lsp.Provider;

/// <summary>Releases the temporary lease of a document request and carries out what the release makes due.</summary>
/// <remarks>
/// <para>
/// The release comes first: it makes the record the lease held eligible for the close it deferred and for the idle trim.
/// The deferred close of the released path and the choice of the evicted records run in that path's scheduler slot, so no synchronization
/// of the path interleaves. The server copies of the evicted records close after the slot, each in its own slot, because a queued operation
/// cannot enqueue another, and a close that follows a moved record runs last, through the record's current path.
/// </para>
/// <para>
/// The release runs even when the caller cancels, because a skipped release would pin a request-only record indefinitely.
/// </para>
/// </remarks>
internal sealed class DocumentRequestReleaseRunner
{
	private readonly ProviderContext _context;
	private readonly MirroredDocumentTracker _documents;
	private readonly DocumentOperationScheduler _scheduler;
	private readonly PendingCloseTracker _pendingCloses;
	private readonly DocumentCloser _closer;
	private readonly LanguageServerFeatureProviderTestHooks _testHooks;

	/// <param name="context">The tracked documents, the options and the logger the release runs against.</param>
	/// <param name="scheduler">The scheduler that serializes the operations of one document.</param>
	/// <param name="pendingCloses">The tracker of the closes deferred while a request lease kept their document tracked.</param>
	/// <param name="closer">The closer that completes a deferred close and closes the server copy of an evicted record.</param>
	/// <param name="testHooks">The observers of the points a test cannot reach through behavior alone.</param>
	internal DocumentRequestReleaseRunner(
		ProviderContext context,
		DocumentOperationScheduler scheduler,
		PendingCloseTracker pendingCloses,
		DocumentCloser closer,
		LanguageServerFeatureProviderTestHooks testHooks
	)
	{
		_context = context;
		_documents = context.Documents;
		_scheduler = scheduler;
		_pendingCloses = pendingCloses;
		_closer = closer;
		_testHooks = testHooks;
	}

	/// <summary>
	/// Releases one request lease inside the record's per-document scheduler slot, completes a close that was deferred while the lease was active,
	/// and closes the server copies of the idle records the release evicts.
	/// </summary>
	/// <param name="requestLease">The lease bound to the tracked record.</param>
	/// <param name="cancellationToken">A token that can cancel the request; the release still runs when it is canceled.</param>
	internal async Task ReleaseAsync(DocumentRequestLease requestLease, CancellationToken cancellationToken)
	{
		// The tracker release runs unconditionally: it only mutates tracked state, and every close-send path it can
		// reach gates the send on the client itself. A null client must therefore not skip the release and pin a
		// request-only record indefinitely.
		if (requestLease.CurrentFilePath is not { } releasePath)
			return;

		try
		{
			IReadOnlyList<MirroredDocumentSnapshot> documentsToClose = await _scheduler
				.EnqueuePerDocumentAsync(
					releasePath,

					async token =>
					{
						// Caller cancellation must not skip request-lease cleanup, otherwise a canceled
						// language-feature request can leave a request-only tracked document pinned indefinitely.
						_documents.ReleaseRequestByLease(requestLease);

						// A rename that landed before this release ran carried any deferred close to the record's current
						// path; completing it needs that path's own scheduler slot, so the follow-up loop handles it.
						if (
							requestLease.CurrentFilePath is { } currentPath
							&& _context.Options.PathComparison.Comparer.Equals(currentPath, releasePath)
						)
						{
							await _closer.CompletePendingDocumentCloseAsync(releasePath).ConfigureAwait(false);
						}

						return _documents.TrimIdleDocuments(_context.Options.MaxTrackedIdleDocuments);
					},

					CancellationToken.None
				)
				.ConfigureAwait(false);

			for (int i = 0; i < documentsToClose.Count; i++)
				await _closer.CloseTrimmedDocumentAsync(documentsToClose[i]).ConfigureAwait(false);

			await FollowRenamedDocumentCloseAsync(requestLease, releasePath).ConfigureAwait(false);
		}
		catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested || _context.Disposal.IsDisposed) { }
		catch (Exception exception)
		{
			_context.LogBestEffortFailure("request-document release", releasePath, exception);
		}
	}

	/// <summary>
	/// Follows a record whose path is renamed while its request lease was being released and completes its deferred close through the record's
	/// current path.
	/// </summary>
	/// <param name="requestLease">The released lease bound to the record.</param>
	/// <param name="releasePath">The document path whose scheduler slot the release already went through.</param>
	/// <remarks>
	/// The follow repeats for every rename that lands while it runs, so a record that is renamed often during one release still gets its close.
	/// A hop needs a rename that landed after the previous hop read the path, so the follow ends once the record stops moving or no close is
	/// pending at its path. A close that another request lease keeps pending stays marked for that lease's release.
	/// </remarks>
	private async Task FollowRenamedDocumentCloseAsync(DocumentRequestLease requestLease, string releasePath)
	{
		while (true)
		{
			if (
				requestLease.CurrentFilePath is not { } currentPath
				|| _context.Options.PathComparison.Comparer.Equals(currentPath, releasePath)
				|| !_pendingCloses.IsPending(currentPath)
			)
			{
				return;
			}

			string closePath = currentPath;

			_testHooks.PendingCloseFollowObserver?.Invoke(closePath);

			await _scheduler
				.EnqueuePerDocumentAsync(
					closePath,

					async _ =>
					{
						await _closer.CompletePendingDocumentCloseAsync(closePath).ConfigureAwait(false);
						return true;
					},

					CancellationToken.None
				)
				.ConfigureAwait(false);

			releasePath = closePath;
		}
	}
}
