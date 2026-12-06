using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;
using static Nickelony.CodeKit.Documents.Views.Coordination.DocumentViewSynchronizationResult;
using static Nickelony.CodeKit.Documents.Views.Coordination.ViewSynchronizer;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Runs the operations that destroy the document behind a view: a host replacement, a close,
/// a delete and a folder delete.
/// </summary>
/// <remarks>
/// Each operation reads the state of the attached views first and reports <c>Blocked</c> when a view holds
/// pending edits or a conflict, or its state probe throws, because the operation would overwrite or remove that text.
/// A delete also blocks on an unsynchronized failure, and a close blocks on any attached view, because the store
/// would stop tracking the document the view shows. The check runs in the dispatched action that holds the store call
/// (a replacement or a close) or acquires the delete leases (a delete), so typing on the views' own thread cannot land
/// between the check and the step it protects.
/// </remarks>
internal sealed class DestroyOperationRunner
{
	private readonly IDocumentStore _store;
	private readonly ViewTracker _views;
	private readonly ViewSynchronizer _synchronizer;
	private readonly DeleteLeaseCoordinator _deleteLeases;
	private readonly ViewAttacher _attacher;
	private readonly ViewDispatcher _dispatch;
	private readonly CoordinatorOperationRunner _operations;

	internal DestroyOperationRunner(
		IDocumentStore store,
		ViewTracker views,
		ViewSynchronizer synchronizer,
		DeleteLeaseCoordinator deleteLeases,
		ViewAttacher attacher,
		ViewDispatcher dispatch,
		CoordinatorOperationRunner operations
	)
	{
		_store = store;
		_views = views;
		_synchronizer = synchronizer;
		_deleteLeases = deleteLeases;
		_attacher = attacher;
		_dispatch = dispatch;
		_operations = operations;
	}

	internal Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> ReplaceAsync(
		DocumentReplaceRequest request,
		CancellationToken cancellationToken
	)
	{
		// The check of the views, the store replacement and the refresh of the views run in one dispatched action. When the dispatcher runs the
		// views' own thread, typing runs there too, so it cannot land between the check and the replacement. The changes are raised with a
		// contained fault, so a call that changed the document always returns its result.
		return _operations.RunAsync(
			async () =>
			{
				if (cancellationToken.IsCancellationRequested)
					return CanceledReplacement(request);

				DocumentMutationResult? result = null;
				List<DocumentViewSynchronizationIssue>? blockingIssues = null;
				List<DocumentViewSynchronizationIssue> failedViewIssues = [];
				IDocumentView[] peers = [];
				string[] peerIds = [];

				try
				{
					await ViewSection
						.RunAsync(
							_dispatch,

							section =>
							{
								peers = _views.GetPeers(request.Identity.DocumentUri, sourceView: null);

								List<DocumentViewSynchronizationIssue> issues = [];

								_synchronizer.CollectBlockingViewIssues(
									section,
									views: peers,
									includeUnsynchronizedState: false,
									blockingIssues: issues
								);

								// The store call follows the check in the same action when every view answers inside its call. A view with a dispatcher
								// of its own answers in a later action, and typing on its thread can land before the store call; the refresh keeps that
								// typing and the result reports the view as unsynchronized.
								section.Then(() =>
								{
									if (issues.Count > 0)
									{
										blockingIssues = issues;
										return;
									}

									peerIds = [.. peers.Select(ViewIdReader.Read)];
									result = _store.Replace(request);

									_views.ObserveSnapshot(result.Snapshot);

									if (result is { Snapshot: { } snapshot, Applied: true })
										_synchronizer.RefreshPeerViews(section, views: peers, snapshot, failedViewIssues);
								});
							}
						)
						.ConfigureAwait(false);
				}
				catch (Exception exception) when (result is not null)
				{
					// The store replaced the document before the dispatcher or the refresh faulted, so the replacement is reported, and every view of
					// the document is recorded as unsynchronized so a later operation refreshes it.
					var failure = new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewRefreshFailed, exception.Message, exception);
					failedViewIssues = [];

					for (int index = 0; index < peers.Length; index++)
					{
						_views.RecordFailure(peers[index], failure);
						failedViewIssues.Add(DocumentViewSynchronizationIssue.FailedView(peerIds[index], failure));
					}
				}

				if (result is not null)
					return DocumentViewCoordinatorDocumentResult<DocumentMutationResult>.FromStore(result, ComposeSynchronization(failedViewIssues));

				if (blockingIssues is null)
					throw new InvalidOperationException("The dispatcher completed the replacement without running it.");

				return DocumentViewCoordinatorDocumentResult<DocumentMutationResult>.Blocked(
					GetCurrentSnapshot(request.Identity.DocumentUri),
					Blocked(blockingIssues)
				);
			},

			containRaiseFault: true
		);
	}

	internal Task<DocumentViewCoordinatorDocumentResult<DocumentCloseResult>> CloseAsync(
		DocumentCloseRequest request,
		CancellationToken cancellationToken
	)
	{
		// Any view of the document instance blocks the close, whatever its state, because the view shows the document. The check and the store
		// close run in one dispatched action, so a registration, which is a dispatched action too, cannot land between them.
		return _operations.RunAsync(async () =>
		{
			if (cancellationToken.IsCancellationRequested)
				return CanceledClose(request);

			DocumentCloseResult? result = null;
			DocumentViewSynchronizationIssue[]? attachedIssues = null;

			await _dispatch
				.InvokeAsync(() =>
				{
					IDocumentView[] attached = _views.GetPeersByDocumentKey(request.Identity.DocumentKey);

					if (attached.Length > 0)
					{
						attachedIssues =
						[
							.. attached.Select(view => new DocumentViewSynchronizationIssue(
								ViewIdReader.Read(view),
								DocumentViewSynchronizationIssueKind.Attached
							)),
						];

						return;
					}

					result = _store.Close(request);
				})
				.ConfigureAwait(false);

			if (result is not null)
				return DocumentViewCoordinatorDocumentResult<DocumentCloseResult>.FromStore(result, Synchronized);

			if (attachedIssues is null)
				throw new InvalidOperationException("The dispatcher completed the close without running it.");

			return DocumentViewCoordinatorDocumentResult<DocumentCloseResult>.Blocked(
				GetCurrentSnapshot(request.Identity.DocumentUri),
				Blocked(attachedIssues)
			);
		});
	}

	/// <summary>
	/// Closes a document that an operation created and that no view shows, so a create whose attach failed leaves
	/// nothing tracked.
	/// </summary>
	/// <param name="created">The snapshot the create returned.</param>
	/// <param name="isHeldElsewhere">
	/// Reports whether a caller without a view holds the document; the dispatched action asks it with the check
	/// of the views.
	/// </param>
	/// <remarks>
	/// The operation that created the document calls this member, so it does not admit a second operation.
	/// The check of the views and the store close run in one dispatched action. A document that a view shows,
	/// that a caller without a view holds, or that has unsaved changes, stays tracked. A fault is contained,
	/// because the operation reports the failure that ended the create.
	/// </remarks>
	internal async Task CloseUnattachedAsync(DocumentSnapshot created, Func<bool> isHeldElsewhere)
	{
		try
		{
			await _dispatch
				.InvokeAsync(() =>
				{
					if (_views.GetPeersByDocumentKey(created.DocumentKey).Length > 0 || isHeldElsewhere())
						return;

					if (_store.TryGetSnapshot(created.DocumentUri, out DocumentSnapshot? current) && current.DocumentKey == created.DocumentKey)
						_store.Close(new DocumentCloseRequest(current.Identity));
				})
				.ConfigureAwait(false);
		}
		catch (Exception)
		{
			// The store or the dispatcher failed, and the caller reports the failure that ended the create.
		}
	}

	internal Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> DeleteAsync(
		DocumentDeleteRequest request,
		CancellationToken cancellationToken
	)
	{
		return _operations.RunAsync(async () =>
		{
			// A document without a file answers NotOnDisk and changes nothing, so its views have nothing to lease, block on or close.
			if (!request.Identity.DocumentUri.IsFile)
			{
				return DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.FromStore(
					await _store.DeleteAsync(request, cancellationToken).ConfigureAwait(false),
					Synchronized
				);
			}

			IDocumentView[] views = _views.GetPeers(request.Identity.DocumentUri, sourceView: null);

			return await _deleteLeases
				.RunAsync(
					new LeasedOperationDescriptor<DocumentDeleteResult, DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>>
					{
						// The views are read again in the action that acquires the leases, so a view detached since is not leased.
						Views = GetPeerViews(request.Identity.DocumentUri),

						// A view with pending edits, a conflict or an unsynchronized failure blocks the delete: the delete destroys the
						// document whose unsaved state the view still holds. The check runs in the action that acquires the leases, so typing
						// cannot land between them.
						CollectBlockingIssues = (section, issues) =>
							_synchronizer.CollectBlockingViewIssues(
								section,
								views: GetPeerViews(request.Identity.DocumentUri),
								includeUnsynchronizedState: true,
								blockingIssues: issues
							),

						RunStoreAsync = () => _store.DeleteAsync(request, cancellationToken),
						// A document the store does not track is gone either way, so it closes its views like a
						// completed delete: leaving them registered would report them synchronized for a document
						// that does not exist.
						IsApplied = result => result.Outcome is DocumentDeleteOutcome.Deleted or DocumentDeleteOutcome.DocumentNotFound,

						UpdateViews = (section, result, failedViewIssues) =>
						{
							// An identity from before a rename names a URI that the document left, so the store answers DocumentNotFound while the
							// document still exists under its new URI, and its views stay open to follow the rename.
							if (result.Outcome == DocumentDeleteOutcome.DocumentNotFound && IsTracked(request.Identity.DocumentKey))
								return;

							foreach (IDocumentView view in views)
								_attacher.CloseCapturedView(section, view, deletedDocumentKey: request.Identity.DocumentKey, failedViewIssues);

							_attacher.CloseLateAttachedViews(
								section,
								documentUri: request.Identity.DocumentUri,
								deletedDocumentKey: request.Identity.DocumentKey,
								failedViewIssues
							);
						},

						Release = DeleteLeaseReleaseMode.BeforeViewUpdates,

						CreateBlocked = issues =>
							DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.Blocked(
								GetCurrentSnapshot(request.Identity.DocumentUri),
								Blocked(issues)
							),

						CreateCanceled = issues =>
							DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.FromStore(
								new DocumentDeleteResult(
									DocumentDeleteOutcome.Canceled,
									request.Identity,
									GetCurrentSnapshot(request.Identity.DocumentUri)
								),
								ComposeSynchronization(issues)
							),

						CreateResult = (result, issues) =>
							DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>.FromStore(result, ComposeSynchronization(issues)),
					}
				)
				.ConfigureAwait(false);
		});
	}

	internal Task<DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>> DeleteFolderAsync(
		DocumentFolderDeleteRequest request,
		CancellationToken cancellationToken
	)
	{
		return _operations.RunAsync(async () =>
		{
			DocumentSnapshot[] sourceSnapshots = [.. _store.GetSnapshotsUnderFolder(request.FolderPath)];
			List<ViewSnapshotPair> pairs = _synchronizer.GetSnapshotPairs(sourceSnapshots);

			return await _deleteLeases
				.RunAsync(
					new LeasedOperationDescriptor<DocumentFolderDeleteResult, DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>>
					{
						// A captured view detached since is not leased or checked.
						Views = _synchronizer.GetStillRegisteredViews(pairs),

						// A view with pending edits, a conflict or an unsynchronized failure blocks the delete: the delete destroys the
						// documents whose unsaved state the view still holds. The check runs in the action that acquires the leases.
						CollectBlockingIssues = (section, issues) =>
							_synchronizer.CollectBlockingViewIssues(
								section,
								views: _synchronizer.GetStillRegisteredViews(pairs),
								includeUnsynchronizedState: true,
								blockingIssues: issues
							),

						RunStoreAsync = () => _store.DeleteFolderAsync(request, cancellationToken),
						IsApplied = result => result.Outcome == DocumentFolderDeleteOutcome.Deleted,

						UpdateViews = (section, result, failedViewIssues) =>
						{
							foreach (ViewSnapshotPair pair in pairs)
							{
								_attacher.CloseCapturedView(
									section,
									view: pair.View,
									deletedDocumentKey: pair.Snapshot.DocumentKey,
									failedViewIssues
								);
							}

							// The result snapshots cover every removed descendant, including descendants that
							// attached after this operation enumerated them; views reopened at the same paths
							// carry new keys and are left alone.
							foreach (DocumentSnapshot removedSnapshot in result.Snapshots)
							{
								_attacher.CloseLateAttachedViews(
									section,
									documentUri: removedSnapshot.DocumentUri,
									deletedDocumentKey: removedSnapshot.DocumentKey,
									failedViewIssues
								);
							}
						},

						Release = DeleteLeaseReleaseMode.BeforeViewUpdates,

						CreateBlocked = issues =>
							DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>.Blocked(sourceSnapshots, Blocked(issues)),

						CreateCanceled = issues =>
							DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>.FromStore(
								new DocumentFolderDeleteResult(
									DocumentFolderDeleteOutcome.Canceled,
									request.FolderPath,
									[.. _store.GetSnapshotsUnderFolder(request.FolderPath)]
								),
								ComposeSynchronization(issues)
							),

						CreateResult = (result, issues) =>
							DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>.FromStore(result, ComposeSynchronization(issues)),
					}
				)
				.ConfigureAwait(false);
		});
	}

	private bool IsTracked(DocumentKey documentKey) => _store.GetSnapshots().Any(snapshot => snapshot.DocumentKey == documentKey);

	private DocumentSnapshot? GetCurrentSnapshot(DocumentUri documentUri) =>
		_store.TryGetSnapshot(documentUri, out DocumentSnapshot? snapshot) ? snapshot : null;

	// A replacement whose token was canceled before the store was reached changed nothing, and no view needs to follow.
	private DocumentViewCoordinatorDocumentResult<DocumentMutationResult> CanceledReplacement(DocumentReplaceRequest request)
	{
		return DocumentViewCoordinatorDocumentResult<DocumentMutationResult>.FromStore(
			new DocumentMutationResult(DocumentMutationOutcome.Canceled, request.Identity, GetCurrentSnapshot(request.Identity.DocumentUri)),
			Synchronized
		);
	}

	// A close whose token was canceled before the store was reached changed nothing, and no view needs to follow.
	private DocumentViewCoordinatorDocumentResult<DocumentCloseResult> CanceledClose(DocumentCloseRequest request)
	{
		return DocumentViewCoordinatorDocumentResult<DocumentCloseResult>.FromStore(
			new DocumentCloseResult(DocumentCloseOutcome.Canceled, request.Identity, GetCurrentSnapshot(request.Identity.DocumentUri)),
			Synchronized
		);
	}

	// Reads the views of the document each time it is enumerated, so a leased operation sees the views registered when its action runs.
	private IEnumerable<IDocumentView> GetPeerViews(DocumentUri documentUri)
	{
		foreach (IDocumentView view in _views.GetPeers(documentUri, sourceView: null))
			yield return view;
	}
}
