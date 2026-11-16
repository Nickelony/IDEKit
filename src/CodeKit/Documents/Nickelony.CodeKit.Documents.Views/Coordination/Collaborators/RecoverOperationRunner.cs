using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.Views.Coordination.DocumentViewSynchronizationResult;
using static Nickelony.CodeKit.Documents.Views.Coordination.ViewSynchronizer;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the operations that recover a document from its file: a commit, a reload and an external-conflict resolution.
/// </summary>
/// <remarks>
/// A view with pending edits or a conflict blocks the operation, because the operation would replace that state.
/// A view whose only outstanding state is a prior synchronization failure does not block it, so the operation
/// can be retried, and its refresh retries the failed synchronization.
/// </remarks>
internal sealed class RecoverOperationRunner
{
	private readonly IDocumentStore _store;
	private readonly ViewTracker _views;
	private readonly ViewSynchronizer _synchronizer;
	private readonly CoordinatorOperationRunner _operations;

	internal RecoverOperationRunner(IDocumentStore store, ViewTracker views, ViewSynchronizer synchronizer, CoordinatorOperationRunner operations)
	{
		_store = store;
		_views = views;
		_synchronizer = synchronizer;
		_operations = operations;
	}

	internal Task<DocumentViewCoordinatorDocumentResult<DocumentCommitResult>> CommitAsync(
		DocumentCommitRequest request,
		CancellationToken cancellationToken
	)
	{
		// A view whose only outstanding state is a prior synchronization failure does not block the
		// commit: the commit proceeds (a clean document makes it a no-op) and the post-commit
		// refresh retries the failed synchronization. Pending edits, conflicts, and a state probe
		// that throws still block the commit.
		return RunRecoveryAsync(
			documentUri: request.Identity.DocumentUri,
			executeStoreAsync: () => _store.CommitAsync(request, cancellationToken),
			getRefreshSnapshot: result => result.Outcome == DocumentCommitOutcome.Committed ? result.Snapshot : null,
			getFileWrite: _ => FileWriteKind.Possible
		);
	}

	internal Task<DocumentViewCoordinatorDocumentResult<DocumentReloadResult>> ReloadAsync(
		DocumentReloadRequest request,
		CancellationToken cancellationToken
	)
	{
		// A view with pending edits or a conflict would lose that state when the document content is
		// replaced from disk, so it blocks the reload instead of being refreshed over. A view whose
		// only outstanding state is a prior synchronization failure does not block: the reload
		// retries the failed synchronization.
		return RunRecoveryAsync(
			documentUri: request.Identity.DocumentUri,
			executeStoreAsync: () => _store.ReloadAsync(request, cancellationToken),
			getRefreshSnapshot: result => result.Outcome == DocumentReloadOutcome.Reloaded ? result.Snapshot : null,
			getFileWrite: _ => FileWriteKind.None
		);
	}

	internal Task<DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken
	)
	{
		// Pending edits or a conflict block the resolution: the view state would be replaced by the
		// resolution. A prior synchronization failure does not block; the post-resolution refresh
		// retries it.
		return RunRecoveryAsync(
			documentUri: request.Identity.DocumentUri,
			executeStoreAsync: () => _store.ResolveExternalConflictAsync(request, cancellationToken),

			getRefreshSnapshot: result =>
				result.Outcome is DocumentConflictResolutionOutcome.ResolvedWithDisk or DocumentConflictResolutionOutcome.ResolvedWithLogical
					? result.Snapshot
					: null,

			// Resolving in favor of the logical text writes it over the file even when the document had no unsaved changes.
			getFileWrite: result =>
				result.Outcome == DocumentConflictResolutionOutcome.ResolvedWithLogical ? FileWriteKind.Certain : FileWriteKind.None
		);
	}

	// What an operation did to the file, as far as its result tells.
	private enum FileWriteKind
	{
		// The operation did not write the logical text.
		None,

		// The operation wrote the logical text unless the document was clean, which the persisted version of the snapshot tells.
		Possible,

		// The operation wrote the logical text.
		Certain,
	}

	// Runs a store operation that recovers the document from a conflict with its file. The operation is blocked only by
	// pending edits and conflicts. When it took effect, the views are refreshed from its snapshot. Otherwise, the report is
	// composed from the current view state instead of claiming a clean result. An operation that wrote the logical text also
	// queues the save of the attached document.
	private Task<DocumentViewCoordinatorDocumentResult<TStoreResult>> RunRecoveryAsync<TStoreResult>(
		DocumentUri documentUri,
		Func<Task<TStoreResult>> executeStoreAsync,
		Func<TStoreResult, DocumentSnapshot?> getRefreshSnapshot,
		Func<TStoreResult, FileWriteKind> getFileWrite
	)
		where TStoreResult : class
	{
		return _operations.RunAsync(async () =>
		{
			// A document without a file answers NotOnDisk and changes nothing, so its views have nothing to block on or to follow.
			if (!documentUri.IsFile)
				return DocumentViewCoordinatorDocumentResult<TStoreResult>.FromStore(await executeStoreAsync().ConfigureAwait(false), Synchronized);

			IReadOnlyList<DocumentViewSynchronizationIssue>? blockingIssues = await _synchronizer
				.GetBlockingIssuesAsync(documentUri, includeUnsynchronizedState: false)
				.ConfigureAwait(false);

			if (blockingIssues is not null)
				return DocumentViewCoordinatorDocumentResult<TStoreResult>.Blocked(GetCurrentSnapshot(documentUri), Blocked(blockingIssues));

			TStoreResult result = await executeStoreAsync().ConfigureAwait(false);
			DocumentSnapshot? refreshSnapshot = getRefreshSnapshot(result);

			FileWriteKind write = refreshSnapshot is null ? FileWriteKind.None : getFileWrite(result);

			if (write == FileWriteKind.None)
				_views.ObserveSnapshot(refreshSnapshot);
			else
				_views.ObserveWrite(refreshSnapshot, forcedWrite: write == FileWriteKind.Certain);

			IReadOnlyList<DocumentViewSynchronizationIssue> unsynchronizedIssues = refreshSnapshot is { } snapshot
				? await _synchronizer.RefreshViewsAndCollectUnsynchronizedAsync(documentUri, snapshot).ConfigureAwait(false)
				: await _synchronizer.CollectUnsynchronizedIssuesAsync(documentUri).ConfigureAwait(false);

			return DocumentViewCoordinatorDocumentResult<TStoreResult>.FromStore(result, ComposeSynchronization(unsynchronizedIssues));
		});
	}

	private DocumentSnapshot? GetCurrentSnapshot(DocumentUri documentUri) =>
		_store.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot) ? snapshot : null;
}
