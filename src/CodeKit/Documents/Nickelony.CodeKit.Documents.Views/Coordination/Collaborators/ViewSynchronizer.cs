using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Synchronizes attached views with the document store's state, reporting the views that stay out of sync.
/// </summary>
/// <remarks>
/// A view that throws or faults from a probe, a refresh or an acknowledgment is recorded as unsynchronized
/// and reported as an issue instead of faulting the operation, and so is a view whose dispatcher refuses the call.
/// A member that starts a view access dispatches it through the dispatch; a member that the coordinator calls
/// from inside its own dispatched action says so, and one that takes a <see cref="ViewSection"/> starts view calls
/// whose continuations run in that section. None reads a view while the coordinator's lock is held.
/// </remarks>
internal sealed class ViewSynchronizer
{
	private readonly ViewTracker _views;
	private readonly ViewDispatcher _dispatch;
	private readonly IDocumentReader _documents;

	/// <param name="views">The tracker of the attached views.</param>
	/// <param name="dispatch">The delegate that runs actions where view access is legal.</param>
	/// <param name="documents">
	/// The reader of the store whose newest snapshot a view follows after it acknowledges an identity change.
	/// </param>
	internal ViewSynchronizer(ViewTracker views, ViewDispatcher dispatch, IDocumentReader documents)
	{
		_views = views;
		_dispatch = dispatch;
		_documents = documents;
	}

	// An OperationCanceledException while the token of the call is canceled says the coordinator stopped waiting for the call and no fault of the
	// view happened, whichever token the exception carries, because a view that links the token throws the linked one: the failure carries the
	// code of a cancellation and keeps the exception. Any other exception is a failure of the view, and so is a cancellation while the token is
	// not canceled, because the view chose to end the call for its own reason.
	internal static DocumentOperationFailure FailureOfCall(string code, Exception exception, CancellationToken cancellationToken)
	{
		return exception is OperationCanceledException && cancellationToken.IsCancellationRequested
			? new DocumentOperationFailure(DocumentOperationFailureCodes.Canceled, "The view ended the call: its token was canceled.", exception)
			: new DocumentOperationFailure(code, exception.Message, exception);
	}

	// Start the call inside a dispatched action. A view that throws, synchronously or through its task, answers with the failed outcome.
	private async ValueTask<DocumentViewApplyResult> AcknowledgeApplyAsync(
		IDocumentView view,
		DocumentMutationResult result,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await DocumentTypingContext
				.FollowAsync(_views.FindTyping(result.Snapshot), () => view.AcknowledgeApplyAsync(result, cancellationToken))
				.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new DocumentViewApplyResult(
				DocumentViewApplyOutcome.Failed,
				FailureOfCall(DocumentViewOperationFailureCodes.ViewAcknowledgeFailed, exception, cancellationToken)
			);
		}
	}

	private async ValueTask<DocumentViewRefreshResult> RefreshAsync(
		IDocumentView view,
		DocumentSnapshot snapshot,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await DocumentTypingContext
				.FollowAsync(_views.FindTyping(snapshot), () => view.RefreshAsync(snapshot, cancellationToken))
				.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new DocumentViewRefreshResult(
				DocumentViewRefreshOutcome.Failed,
				FailureOfCall(DocumentViewOperationFailureCodes.ViewRefreshFailed, exception, cancellationToken)
			);
		}
	}

	private async ValueTask<DocumentViewIdentityResult> AcknowledgeIdentityAsync(
		IDocumentView view,
		DocumentViewIdentityChange change,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await DocumentTypingContext
				.FollowAsync(_views.FindTyping(change.Snapshot), () => view.AcknowledgeIdentityAsync(change, cancellationToken))
				.ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new DocumentViewIdentityResult(
				DocumentViewIdentityOutcome.Failed,
				FailureOfCall(DocumentViewOperationFailureCodes.ViewIdentityUpdateFailed, exception, cancellationToken)
			);
		}
	}

	// A view blocks a store operation when it is marked unsynchronized, has pending edits or a conflict, or throws while
	// reporting that state. The recovery operations (save, reload and conflict resolution) ignore the unsynchronized state,
	// so a view whose only problem is a prior synchronization failure is retried instead of blocking them. A view with its own
	// dispatcher answers in a later action of the section, so the issues are complete once the steps ordered after this call
	// (Then) run. The issues are not normalized, and callers normalize them when they compose a result. A recorded failure and
	// a throwing probe carry their detail, while pending edits or a conflict report none. Runs inside a dispatched action.
	internal void CollectBlockingViewIssues(
		ViewSection section,
		IEnumerable<IDocumentView> views,
		bool includeUnsynchronizedState,
		List<DocumentViewSynchronizationIssue> blockingIssues
	)
	{
		foreach (IDocumentView view in views)
		{
			section.Call(
				view,
				startAsync: () => ProbeUnpublishedStateAsync(view),

				completed: probe =>
				{
					DocumentOperationFailure? failure = null;
					DocumentViewSynchronizationIssueKind? kind = null;

					// A view that its dispatcher did not reach is recorded as unsynchronized, so it blocks the operations that check that state.
					if (probe.Unavailable is not null)
						_views.RecordFailure(view, probe.Unavailable);

					if (includeUnsynchronizedState && _views.TryGetUnsynchronized(view, out DocumentOperationFailure? unsynchronizedFailure))
					{
						kind = DocumentViewSynchronizationIssueKind.Failed;
						failure = unsynchronizedFailure;
					}

					if (probe.Kind is { } stateKind)
					{
						kind = stateKind;

						// A throwing state probe is a view failure like a failed refresh or acknowledgment, so the reported
						// issue explains why the view blocked the operation instead of dropping the exception detail.
						if (probe.Failure is not null)
						{
							failure = probe.Failure;
							_views.RecordFailure(view, failure);
						}
					}

					if (kind is { } blockingKind)
						blockingIssues.Add(new DocumentViewSynchronizationIssue(ViewIdReader.Read(view), blockingKind, failure));
				},

				unavailable: unavailable => new UnpublishedProbe(Kind: null, Failure: null, unavailable)
			);
		}
	}

	// Runs through the dispatcher: returns the issues of the views that block a store
	// operation, or null when none block.
	internal Task<IReadOnlyList<DocumentViewSynchronizationIssue>?> GetBlockingIssuesAsync(
		DocumentUri documentUri,
		bool includeUnsynchronizedState = true
	)
	{
		return GetBlockingIssuesAsync(_views.GetPeers(documentUri, sourceView: null), includeUnsynchronizedState);
	}

	internal async Task<IReadOnlyList<DocumentViewSynchronizationIssue>?> GetBlockingIssuesAsync(
		IEnumerable<IDocumentView> views,
		bool includeUnsynchronizedState = true
	)
	{
		List<DocumentViewSynchronizationIssue> blockingIssues = [];

		await ViewSection
			.RunAsync(_dispatch, section => CollectBlockingViewIssues(section, views, includeUnsynchronizedState, blockingIssues))
			.ConfigureAwait(false);

		return blockingIssues.Count > 0 ? blockingIssues : null;
	}

	// Refreshes the views that fell behind the snapshot or whose synchronization failed earlier, and collects the views whose
	// refresh did not succeed when a collector is supplied. A view whose synchronization failed earlier is retried even when
	// its recorded version is current, because a successful refresh clears the unsynchronized state. A view that acquired
	// pending edits or a conflict after the pre-check is skipped rather than handed the snapshot, because that would overwrite
	// its unpublished buffer, and the collector reports it so the operation does not claim it synchronized. The probe and the
	// refresh of a view are one call where the view's members may run, so typing on that thread cannot land between them. Runs
	// inside a dispatched action, and a refresh that completes later records its result in a later action of the section.
	internal void RefreshPeerViews(
		ViewSection section,
		IEnumerable<IDocumentView> views,
		DocumentSnapshot snapshot,
		List<DocumentViewSynchronizationIssue>? failedViewIssues
	)
	{
		foreach (IDocumentView view in views)
		{
			if (!_views.IsBehind(view, snapshot) && !_views.IsMarkedUnsynchronized(view))
				continue;

			section.Call(
				view,
				startAsync: token => ProbeAndRefreshAsync(view, snapshot, token),

				completed: attempt =>
				{
					if (attempt.Skipped is { } stateKind)
					{
						// A probe failure is a view failure like a failed refresh; unpublished edits or a
						// conflict carry no detail, because the host can inspect that state on the view itself.
						if (attempt.ProbeFailure is not null)
							_views.RecordFailure(view, attempt.ProbeFailure);

						failedViewIssues?.Add(new DocumentViewSynchronizationIssue(ViewIdReader.Read(view), stateKind, attempt.ProbeFailure));
						return;
					}

					if (attempt.Refresh is not { } refresh)
						return;

					bool refreshed = refresh.Outcome == DocumentViewRefreshOutcome.Refreshed;

					_views.RecordResult(view, synchronized: refreshed, failure: refresh.Failure, snapshot);

					if (!refreshed)
						failedViewIssues?.Add(DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(view), refresh.Failure));
				},

				unavailable: unavailable => new ProbedRefreshResult(
					Skipped: null,
					ProbeFailure: null,
					new DocumentViewRefreshResult(DocumentViewRefreshOutcome.Failed, unavailable)
				)
			);
		}
	}

	// A view that holds unpublished state is skipped, and any other view is refreshed, in one call.
	private async ValueTask<ProbedRefreshResult> ProbeAndRefreshAsync(
		IDocumentView view,
		DocumentSnapshot snapshot,
		CancellationToken cancellationToken
	)
	{
		if (ProbeUnpublishedState(view, out DocumentOperationFailure? probeFailure) is { } stateKind)
			return new ProbedRefreshResult(stateKind, probeFailure, Refresh: null);

		return new ProbedRefreshResult(
			Skipped: null,
			ProbeFailure: null,
			await RefreshAsync(view, snapshot, cancellationToken).ConfigureAwait(false)
		);
	}

	// What a view answered to a probe and a refresh: either the state that kept the refresh from running, or the result of the refresh.
	private readonly record struct ProbedRefreshResult(
		DocumentViewSynchronizationIssueKind? Skipped,
		DocumentOperationFailure? ProbeFailure,
		DocumentViewRefreshResult? Refresh
	);

	// What a view answered when asked for the state a refresh or an operation that destroys the document must not overwrite.
	// A view that its dispatcher did not reach answers with the failure of the dispatcher and no state.
	private readonly record struct UnpublishedProbe(
		DocumentViewSynchronizationIssueKind? Kind,
		DocumentOperationFailure? Failure,
		DocumentOperationFailure? Unavailable = null
	);

	private static ValueTask<UnpublishedProbe> ProbeUnpublishedStateAsync(IDocumentView view)
	{
		DocumentViewSynchronizationIssueKind? kind = ProbeUnpublishedState(view, out DocumentOperationFailure? failure);
		return ValueTask.FromResult(new UnpublishedProbe(kind, failure));
	}

	// Names the state a view holds that the snapshot refresh must not overwrite, a conflict or unpublished edits, or returns
	// null when it holds none. A view that throws while reporting that state is treated as holding it, reported as Failed, and
	// the probe failure is returned for the caller to record. Runs where the members of the view may run.
	private static DocumentViewSynchronizationIssueKind? ProbeUnpublishedState(IDocumentView view, out DocumentOperationFailure? failure)
	{
		try
		{
			failure = null;

			if (view.HasConflict)
				return DocumentViewSynchronizationIssueKind.Conflict;

			return view.HasPendingEdits ? DocumentViewSynchronizationIssueKind.PendingEdits : null;
		}
		catch (Exception exception)
		{
			failure = new DocumentOperationFailure(DocumentViewOperationFailureCodes.ViewStateProbeFailed, exception.Message, exception);
			return DocumentViewSynchronizationIssueKind.Failed;
		}
	}

	// Refreshes the attached views from the snapshot through the dispatcher and returns the views that are not in sync with
	// the resulting document state, with the failure each reported. An empty list means every attached view synchronized. A
	// view that has pending edits, a conflict or a recorded synchronization failure when the report is composed counts as
	// unsynchronized, including one that acquired that state while the operation ran, because the report covers view state and
	// not only failures.
	internal async Task<IReadOnlyList<DocumentViewSynchronizationIssue>> RefreshViewsAndCollectUnsynchronizedAsync(
		DocumentUri documentUri,
		DocumentSnapshot snapshot
	)
	{
		List<DocumentViewSynchronizationIssue> issues = [];

		// The report is composed after the refreshes completed, so it covers the state the views reached.
		await ViewSection
			.RunAsync(
				_dispatch,

				section =>
				{
					IDocumentView[] peers = _views.GetPeers(documentUri, sourceView: null);

					// Another operation raises what is queued, so the change is queued only as the views follow it.
					_views.ObserveSnapshot(snapshot);
					RefreshPeerViews(section, views: peers, snapshot, failedViewIssues: null);

					section.Then(() => CollectBlockingViewIssues(section, views: peers, includeUnsynchronizedState: true, blockingIssues: issues));
				}
			)
			.ConfigureAwait(false);

		return issues;
	}

	// Collects the views that are not in sync with the document's current state when an operation did not
	// reach its post-operation refresh, so a failed save, reload, or conflict resolution still reports the
	// views it left unsynchronized instead of claiming a clean result. Runs through the dispatcher.
	internal async Task<IReadOnlyList<DocumentViewSynchronizationIssue>> CollectUnsynchronizedIssuesAsync(DocumentUri documentUri)
	{
		List<DocumentViewSynchronizationIssue> issues = [];

		await ViewSection
			.RunAsync(
				_dispatch,

				section =>
					CollectBlockingViewIssues(
						section,
						views: _views.GetPeers(documentUri, sourceView: null),
						includeUnsynchronizedState: true,
						blockingIssues: issues
					)
			)
			.ConfigureAwait(false);

		return issues;
	}

	// Asks every peer view attached to the document to acknowledge the mutation through the dispatch delegate and returns the
	// views that did not apply it, with the failure each reported. A failed acknowledgment is also recorded as unsynchronized
	// view state. A peer that already follows a newer snapshot is left alone, because another operation refreshed it between
	// the store call of the mutation and this action.
	internal async Task<List<DocumentViewSynchronizationIssue>> AcknowledgeDocumentViewsAsync(DocumentMutationResult result)
	{
		List<DocumentViewSynchronizationIssue> failedViewIssues = [];

		if (result.Snapshot is null)
			return failedViewIssues;

		await ViewSection
			.RunAsync(
				_dispatch,

				section =>
				{
					// The change is queued together with the calls of the views, so nobody hears of a text that they do not show yet.
					_views.ObserveSnapshot(result.Snapshot);

					foreach (IDocumentView view in _views.GetPeers(result.Snapshot.DocumentUri, sourceView: null))
					{
						if (_views.IsAhead(view, result.Snapshot))
							continue;

						AcknowledgeApply(section, view, result, failedViewIssues);
					}
				}
			)
			.ConfigureAwait(false);

		return failedViewIssues;
	}

	// Asks one view to acknowledge a mutation and records the outcome: a failed acknowledgment is recorded as unsynchronized view state and
	// reported as an issue. Runs inside a dispatched action.
	private void AcknowledgeApply(
		ViewSection section,
		IDocumentView view,
		DocumentMutationResult result,
		List<DocumentViewSynchronizationIssue> failedViewIssues
	)
	{
		section.Call(
			view,
			startAsync: token => AcknowledgeApplyAsync(view, result, token),

			completed: acknowledgment =>
			{
				bool applied = acknowledgment.Outcome == DocumentViewApplyOutcome.Applied;

				_views.RecordResult(view, synchronized: applied, failure: acknowledgment.Failure, snapshot: result.Snapshot);

				if (!applied)
					failedViewIssues.Add(DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(view), acknowledgment.Failure));
			},

			unavailable: unavailable => new DocumentViewApplyResult(DocumentViewApplyOutcome.Failed, unavailable)
		);
	}

	// Acknowledges a logical replacement: the view that published it learns the outcome, and the peers that fell behind the
	// replacement or whose synchronization failed earlier are refreshed. A no-change replacement still carries the authoritative
	// snapshot, so the peers are reconciled against it as well. Returns the views that did not follow, with the failure each reported.
	// The typing says whose text the replacement holds, or null when no view published it.
	internal async Task<List<DocumentViewSynchronizationIssue>> AcknowledgeReplacementAsync(
		DocumentMutationResult result,
		IDocumentView? sourceView,
		DocumentTypingContext? typing
	)
	{
		List<DocumentViewSynchronizationIssue> failedViewIssues = [];

		await ViewSection
			.RunAsync(
				_dispatch,

				section =>
				{
					_views.ObserveSnapshot(result.Snapshot);

					if (result.Outcome == DocumentMutationOutcome.Changed && result.Snapshot is { } published)
						_views.NoteTyping(published, typing);

					if (sourceView is not null)
						AcknowledgeApply(section, view: sourceView, result, failedViewIssues);

					// The peers follow once the view that published learned the outcome, and they are read then, so a view registered meanwhile follows too.
					section.Then(() =>
					{
						if (result.Snapshot is null || !result.Applied)
							return;

						RefreshPeerViews(
							section,
							views: _views.GetPeers(result.Snapshot.DocumentUri, sourceView),
							snapshot: result.Snapshot,
							failedViewIssues
						);
					});
				}
			)
			.ConfigureAwait(false);

		return failedViewIssues;
	}

	// Composes the view-synchronization outcome for a completed operation from the views that failed
	// to synchronize.
	internal static DocumentViewSynchronizationResult ComposeSynchronization(IReadOnlyList<DocumentViewSynchronizationIssue> failedViewIssues)
	{
		return failedViewIssues.Count == 0
			? DocumentViewSynchronizationResult.Synchronized
			: DocumentViewSynchronizationResult.Unsynchronized(failedViewIssues);
	}

	internal List<ViewSnapshotPair> GetSnapshotPairs(IEnumerable<DocumentSnapshot> snapshots)
	{
		List<ViewSnapshotPair> pairs = [];
		HashSet<IDocumentView> seen = new(ReferenceEqualityComparer.Instance);

		foreach (DocumentSnapshot snapshot in snapshots)
		{
			foreach (IDocumentView view in _views.GetPeers(snapshot.DocumentUri, sourceView: null))
			{
				if (seen.Add(view))
					pairs.Add(new ViewSnapshotPair(view, snapshot));
			}
		}

		return pairs;
	}

	// Yields the views of the pairs that are still registered to the document of their snapshot, each time it is enumerated, so a leased
	// operation that captured its views before an awaited store call leases and acknowledges only the views that still show the document.
	internal IEnumerable<IDocumentView> GetStillRegisteredViews(IEnumerable<ViewSnapshotPair> pairs)
	{
		foreach (ViewSnapshotPair pair in pairs)
		{
			if (IsStillOnTheCapturedDocument(pair))
				yield return pair.View;
		}
	}

	private bool IsStillOnTheCapturedDocument(ViewSnapshotPair pair) => _views.GetDocumentKey(pair.View) == pair.Snapshot.DocumentKey;

	// A view that cannot report its document key is not matched to a late identity change: the
	// captured pairs remain its only coordination point. Runs inside a dispatched action.
	internal static bool TryGetViewDocumentKey(IDocumentView view, [NotNullWhen(true)] out DocumentKey? documentKey)
	{
		try
		{
			documentKey = view.DocumentKey;
			return documentKey is not null;
		}
		catch
		{
			documentKey = null;
			return false;
		}
	}

	// Asks every peer view attached to the document to acknowledge an identity change and returns
	// the composed synchronization outcome for the operation result.
	internal async Task<DocumentViewSynchronizationResult> SynchronizeIdentitiesAsync(
		DocumentUri documentUri,
		DocumentKey oldDocumentKey,
		DocumentSnapshot snapshot
	)
	{
		return ComposeSynchronization(await AcknowledgeIdentityChangesAsync(documentUri, oldDocumentKey, snapshot).ConfigureAwait(false));
	}

	// Asks every peer view attached to the document to acknowledge the identity change through the dispatcher and updates the
	// recorded registration for each view that acknowledged. Returns the views that failed to acknowledge, with the failure
	// each reported. Peers are matched by the old document key rather than the document URI. A rename vacates the URI, so a
	// concurrent open at the vacated path registers a different document under the same URI, and a URI-only match would rekey
	// that unrelated view with the renamed document's snapshot.
	private async Task<List<DocumentViewSynchronizationIssue>> AcknowledgeIdentityChangesAsync(
		DocumentUri documentUri,
		DocumentKey oldDocumentKey,
		DocumentSnapshot snapshot
	)
	{
		List<DocumentViewSynchronizationIssue> failedViewIssues = [];
		DocumentViewIdentityChange change = new(oldDocumentKey, documentUri, snapshot);

		await ViewSection
			.RunAsync(
				_dispatch,

				section =>
				{
					_views.ObserveSnapshot(snapshot);

					foreach (IDocumentView view in _views.GetPeersByDocumentKey(oldDocumentKey))
						AcknowledgeIdentity(section, view, change, failedViewIssues);
				}
			)
			.ConfigureAwait(false);

		return failedViewIssues;
	}

	// Acknowledges the identity change of every view of a renamed folder: the views captured before the
	// rename by the snapshot they were paired with, and the views that attached while the store call was in
	// flight by the document key they report. Runs inside a dispatched action.
	internal void AcknowledgeFolderRename(
		ViewSection section,
		IEnumerable<ViewSnapshotPair> pairs,
		IReadOnlyList<DocumentSnapshot> renamedSnapshots,
		List<DocumentViewSynchronizationIssue> failedViewIssues
	)
	{
		// The result snapshots are indexed once; a per-pair linear search would make the
		// tail quadratic in the number of moved documents.
		Dictionary<DocumentKey, DocumentSnapshot> snapshotsByKey = [];

		foreach (DocumentSnapshot candidate in renamedSnapshots)
			snapshotsByKey[candidate.DocumentKey] = candidate;

		HashSet<IDocumentView> capturedViews = new(ReferenceEqualityComparer.Instance);

		foreach (ViewSnapshotPair pair in pairs)
		{
			// A view that the host detached or attached to another document since the capture does not show the moved document, so the
			// move of that document is not its identity change; a view now on another moved document follows through the key it reports.
			if (!IsStillOnTheCapturedDocument(pair))
				continue;

			capturedViews.Add(pair.View);

			if (!snapshotsByKey.TryGetValue(pair.Snapshot.DocumentKey, out DocumentSnapshot? snapshot))
			{
				// The result did not carry the view's snapshot, so the snapshot captured for it is stale: record it
				// as unsynchronized in addition to reporting it, matching the acknowledgment-failure
				// branch of AcknowledgeIdentity.
				_views.RecordFailure(pair.View);
				failedViewIssues.Add(DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(pair.View)));

				continue;
			}

			AcknowledgeIdentity(
				section,
				view: pair.View,
				change: new DocumentViewIdentityChange(pair.Snapshot.DocumentKey, pair.Snapshot.DocumentUri, snapshot),
				failedViewIssues
			);
		}

		// A view that attached while the store call was in flight is not in the captured
		// pairs. It is matched to its moved document by the document key it reports and
		// acknowledged the same way, so it does not stay attached to the vacated id.
		foreach (IDocumentView view in _views.GetRegisteredViews())
		{
			if (capturedViews.Contains(view))
				continue;

			section.Call(
				view,
				startAsync: () => ValueTask.FromResult(TryGetViewDocumentKey(view, out DocumentKey? reported) ? reported : null),

				completed: viewDocumentKey =>
				{
					if (viewDocumentKey is not { } documentKey || !snapshotsByKey.TryGetValue(documentKey, out DocumentSnapshot? lateSnapshot))
						return;

					DocumentUri? lateDocumentUri = _views.GetDocumentUri(view);

					if (lateDocumentUri is null)
						return;

					AcknowledgeIdentity(
						section,
						view,
						change: new DocumentViewIdentityChange(documentKey, lateDocumentUri, lateSnapshot),
						failedViewIssues
					);
				},

				unavailable: _ => null
			);
		}
	}

	// Asks one view to acknowledge an identity change and records the outcome: a successful
	// acknowledgment updates the registration and clears the unsynchronized state, and a failure is
	// recorded as unsynchronized view state and reported as an issue. Runs inside a dispatched action.
	internal void AcknowledgeIdentity(
		ViewSection section,
		IDocumentView view,
		DocumentViewIdentityChange change,
		List<DocumentViewSynchronizationIssue> failedViewIssues
	)
	{
		section.Call(
			view,
			startAsync: token => AcknowledgeIdentityAsync(view, change, token),

			completed: acknowledgment =>
			{
				if (acknowledgment.Outcome == DocumentViewIdentityOutcome.Updated)
				{
					// An acknowledgment that finished after a newer one moved nothing, and the newer one follows the store.
					if (_views.UpdateIdentity(view, change.Snapshot))
						FollowStore(section, view, acknowledged: change.Snapshot, failedViewIssues);
				}
				else
				{
					_views.RecordFailure(view, acknowledgment.Failure);
					failedViewIssues.Add(DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(view), acknowledgment.Failure));
				}
			},

			unavailable: unavailable => new DocumentViewIdentityResult(DocumentViewIdentityOutcome.Failed, unavailable)
		);
	}

	// A replacement that reached the store between an identity change and its acknowledgment found the view under the vacated id, so the view
	// follows the newest snapshot of the moved document now. Runs inside a dispatched action.
	private void FollowStore(
		ViewSection section,
		IDocumentView view,
		DocumentSnapshot acknowledged,
		List<DocumentViewSynchronizationIssue> failedViewIssues
	)
	{
		if (_documents.TryGetSnapshot(acknowledged.DocumentUri, out DocumentSnapshot? current) && current.DocumentKey == acknowledged.DocumentKey)
			RefreshPeerViews(section, views: [view], snapshot: current, failedViewIssues);
	}
}
