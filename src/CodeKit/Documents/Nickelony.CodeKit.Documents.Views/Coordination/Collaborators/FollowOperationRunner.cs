using Nickelony.CodeKit.Documents;
using static Nickelony.CodeKit.Documents.Views.Coordination.DocumentViewSynchronizationResult;
using static Nickelony.CodeKit.Documents.Views.Coordination.ViewSynchronizer;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the operations that no view state blocks, so the views follow the store: a discard, a rename,
/// a save-as and a folder rename.
/// </summary>
/// <remarks>
/// A discard abandons the logical changes, and a rename, a save-as and a folder rename cannot lose view edits,
/// so each acknowledges its result to the views afterwards and reports a view that did not follow.
/// </remarks>
internal sealed class FollowOperationRunner
{
	private readonly IDocumentStore _store;
	private readonly ViewTracker _views;
	private readonly ViewSynchronizer _synchronizer;
	private readonly DeleteLeaseCoordinator _deleteLeases;
	private readonly CoordinatorOperationRunner _operations;
	private readonly Action<string, string, bool> _reportMove;

	/// <param name="store">The store that moves the files.</param>
	/// <param name="views">The tracker of the attached views.</param>
	/// <param name="synchronizer">Tells the views what became of their documents.</param>
	/// <param name="deleteLeases">Holds the views still while a folder moves.</param>
	/// <param name="operations">Runs each operation as an active one.</param>
	/// <param name="reportMove">
	/// Called with the old path, the new path and whether it is a folder, right after the store moved it.
	/// </param>
	internal FollowOperationRunner(
		IDocumentStore store,
		ViewTracker views,
		ViewSynchronizer synchronizer,
		DeleteLeaseCoordinator deleteLeases,
		CoordinatorOperationRunner operations,
		Action<string, string, bool> reportMove
	)
	{
		_store = store;
		_views = views;
		_synchronizer = synchronizer;
		_deleteLeases = deleteLeases;
		_operations = operations;
		_reportMove = reportMove;
	}

	internal Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> DiscardAsync(
		DocumentDiscardRequest request,
		CancellationToken cancellationToken
	)
	{
		// Discard deliberately overrides attached view state: the caller already decided that the
		// logical changes are abandoned, so attached view state does not block it. Every attached view
		// is asked to acknowledge the restored snapshot, which clears its pending state; an
		// acknowledgment failure is retained as unsynchronized view state and reported on the result.
		return _operations.RunAsync(async () =>
		{
			if (cancellationToken.IsCancellationRequested)
			{
				_store.TryGetSnapshot(request.Identity.DocumentUri, out DocumentSnapshot? current);

				return DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.FromStore(
					new DocumentMutationResult(DocumentMutationOutcome.Canceled, request.Identity, current),
					DocumentViewSynchronizationResult.Synchronized
				);
			}

			DocumentMutationResult result = _store.Discard(request);

			if (result.Snapshot is null || !result.Applied)
			{
				_views.ObserveSnapshot(result.Snapshot);

				return DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.FromStore(
					result,
					DocumentViewSynchronizationResult.Synchronized
				);
			}

			List<DocumentViewSynchronizationIssue> failedViewIssues = await _synchronizer.AcknowledgeDocumentViewsAsync(result).ConfigureAwait(false);

			return DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>.FromStore(result, ComposeSynchronization(failedViewIssues));
		});
	}

	internal Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> RenameAsync(
		DocumentRenameRequest request,
		CancellationToken cancellationToken
	)
	{
		// Attached view state does not block a rename: the move cannot lose view edits, and the
		// identity change is acknowledged afterwards. Only an acknowledgment failure is reported.
		return _operations.RunAsync(async () =>
		{
			DocumentRenameResult result = await _store.RenameAsync(request, cancellationToken).ConfigureAwait(false);

			if (
				result is { Outcome: DocumentRenameOutcome.Renamed, Snapshot.DocumentUri.LocalPath: { } newPath }
				&& request.Identity.DocumentUri.LocalPath is { } oldPath
			)
			{
				_reportMove(oldPath, newPath, false);
			}

			if (result.Outcome != DocumentRenameOutcome.Renamed || result.Snapshot is null)
			{
				_views.ObserveSnapshot(result.Snapshot);
				return DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>.FromStore(result, DocumentViewSynchronizationResult.Synchronized);
			}

			return DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>.FromStore(
				result,

				await _synchronizer
					.SynchronizeIdentitiesAsync(request.Identity.DocumentUri, request.Identity.DocumentKey, result.Snapshot)
					.ConfigureAwait(false)
			);
		});
	}

	internal Task<DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>> SaveAsAsync(
		DocumentSaveAsRequest request,
		CancellationToken cancellationToken
	)
	{
		// Attached view state does not block a save-as: the write cannot lose view edits, and the
		// identity change is acknowledged afterwards. Only an acknowledgment failure is reported.
		return _operations.RunAsync(async () =>
		{
			DocumentSaveAsResult result = await _store.SaveAsAsync(request, cancellationToken).ConfigureAwait(false);

			if (result.Outcome != DocumentSaveAsOutcome.SavedAs || result.Snapshot is null)
			{
				_views.ObserveSnapshot(result.Snapshot);
				return DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>.FromStore(result, DocumentViewSynchronizationResult.Synchronized);
			}

			return DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>.FromStore(
				result,

				await _synchronizer
					.SynchronizeIdentitiesAsync(request.Identity.DocumentUri, request.Identity.DocumentKey, result.Snapshot)
					.ConfigureAwait(false)
			);
		});
	}

	internal Task<DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>> RenameFolderAsync(
		DocumentFolderRenameRequest request,
		CancellationToken cancellationToken
	)
	{
		// Attached view state does not block a folder rename for the same reason it does not block
		// a file rename: the move cannot lose view edits, and the identity changes are acknowledged
		// afterwards.
		return _operations.RunAsync(async () =>
		{
			DocumentSnapshot[] sourceSnapshots = [.. _store.GetSnapshotsUnderFolder(request.SourceFolderPath)];
			List<ViewSnapshotPair> pairs = _synchronizer.GetSnapshotPairs(sourceSnapshots);

			return await _deleteLeases
				.RunAsync(
					new LeasedOperationDescriptor<DocumentFolderRenameResult, DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>>
					{
						// A captured view that was detached or attached to another document since is not leased or acknowledged.
						Views = _synchronizer.GetStillRegisteredViews(pairs),
						RunStoreAsync = () => MoveFolderAsync(request, cancellationToken),
						IsApplied = result => result.Outcome == DocumentFolderRenameOutcome.Renamed,

						UpdateViews = (section, result, failedViewIssues) =>
						{
							foreach (DocumentSnapshot movedSnapshot in result.Snapshots)
								_views.ObserveSnapshot(movedSnapshot);

							_synchronizer.AcknowledgeFolderRename(section, pairs, renamedSnapshots: result.Snapshots, failedViewIssues);
						},

						Release = DeleteLeaseReleaseMode.AfterViewUpdates,

						CreateBlocked = issues =>
							DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>.Blocked(sourceSnapshots, Blocked(issues)),

						CreateCanceled = issues =>
							DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>.FromStore(
								new DocumentFolderRenameResult(
									DocumentFolderRenameOutcome.Canceled,
									request.SourceFolderPath,
									request.DestinationFolderPath,
									[.. _store.GetSnapshotsUnderFolder(request.SourceFolderPath)]
								),
								ComposeSynchronization(issues)
							),

						CreateResult = (result, issues) =>
							DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>.FromStore(result, ComposeSynchronization(issues)),
					}
				)
				.ConfigureAwait(false);
		});
	}

	private async Task<DocumentFolderRenameResult> MoveFolderAsync(DocumentFolderRenameRequest request, CancellationToken cancellationToken)
	{
		DocumentFolderRenameResult result = await _store.RenameFolderAsync(request, cancellationToken).ConfigureAwait(false);

		if (result.Outcome == DocumentFolderRenameOutcome.Renamed)
			_reportMove(request.SourceFolderPath, request.DestinationFolderPath, true);

		return result;
	}
}
