using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>
/// Acquires and releases the delete lease that protects attached views from a file delete, a folder move,
/// or a folder delete.
/// </summary>
/// <param name="viewTracker">The tracker that records a release failure as unsynchronized view state.</param>
/// <param name="dispatch">The delegate that runs actions where view access is legal.</param>
/// <remarks>
/// <para>
/// Every lease call reaches a view through the dispatcher. The acquired leases
/// are latched on live views and the caller owns them: every exit path that skips the explicit release releases
/// them from a <see cref="DeleteLeaseSet"/>, or the views stay leased for every later synchronization.
/// </para>
/// <para>
/// A release failure is recorded as unsynchronized view state when the view stays attached after the operation,
/// and is reported through the issue list when the caller supplies one.
/// </para>
/// <para>
/// A view whose lease call completes later keeps the leased operation closed: the check of the views
/// waits for every acquisition, because the lease is the barrier that holds once the acquisition completed, and the release runs
/// after the store operation whatever the outcome of the acquisitions.
/// </para>
/// </remarks>
internal sealed class DeleteLeaseCoordinator(ViewTracker viewTracker, ViewDispatcher dispatch)
{
	/// <summary>
	/// Runs a store operation between the acquisition and the release of the delete lease on the views it can destroy
	/// or move.
	/// </summary>
	/// <typeparam name="TStoreResult">The result type of the store operation.</typeparam>
	/// <typeparam name="TResult">The result type of the coordinator operation.</typeparam>
	/// <param name="plan">The steps that differ between the leased operations.</param>
	/// <returns>
	/// The canceled result when the stop of the coordinator ended a lease acquisition; the blocked result when a view
	/// rejected its lease or its state blocks the operation; otherwise, the result built from the store result and the
	/// views that stayed unsynchronized.
	/// </returns>
	/// <remarks>
	/// A store operation that did not take effect releases the leases at once. One that did releases
	/// them inside the same dispatched action that updates the views, and every exit releases whatever lease
	/// is still held.
	/// </remarks>
	internal async Task<TResult> RunAsync<TStoreResult, TResult>(LeasedOperationDescriptor<TStoreResult, TResult> plan)
	{
		DeleteLeaseSet leases = new(this);
		await using ConfiguredAsyncDisposable leasesDisposal = leases.ConfigureAwait(false);

		List<DocumentViewSynchronizationIssue> canceledAcquisitions = [];

		List<DocumentViewSynchronizationIssue> blockingIssues = await AcquireAsync(
				plan.Views,
				leases.AcquiredLeases,
				plan.CollectBlockingIssues,
				canceledAcquisitions
			)
			.ConfigureAwait(false);

		// The stop of the coordinator ended an acquisition before the store was reached, so the operation reports its own Canceled outcome, and the
		// views that were already leased are rolled back. The other views still report what failed on them.
		if (canceledAcquisitions.Count > 0)
			return plan.CreateCanceled(blockingIssues);

		if (blockingIssues.Count > 0)
			return plan.CreateBlocked(blockingIssues);

		TStoreResult result = await plan.RunStoreAsync().ConfigureAwait(false);

		if (!plan.IsApplied(result))
		{
			// The store failed, so the leases are released here; a release failure leaves the view
			// unsynchronized and is reported on the result.
			List<DocumentViewSynchronizationIssue> releaseIssues = [];
			await ReleaseAsync(leases.AcquiredLeases, releaseIssues).ConfigureAwait(false);

			return plan.CreateResult(result, releaseIssues);
		}

		List<DocumentViewSynchronizationIssue> failedViewIssues = [];

		await ViewSection
			.RunAsync(
				dispatch,

				section =>
				{
					if (plan.Release == DeleteLeaseReleaseMode.BeforeViewUpdates)
						Release(section, views: leases.AcquiredLeases, failedViewIssues, recordState: false);

					section.Then(() => plan.UpdateViews(section, result, failedViewIssues));

					if (plan.Release == DeleteLeaseReleaseMode.AfterViewUpdates)
						section.Then(() => Release(section, leases.AcquiredLeases, failedViewIssues));
				}
			)
			.ConfigureAwait(false);

		return plan.CreateResult(result, failedViewIssues);
	}

	/// <summary>
	/// Acquires the delete lease on every view, then checks the state of the views, and returns the views that
	/// rejected, threw or block, with the failure each reported.
	/// </summary>
	/// <param name="views">The views to lease.</param>
	/// <param name="acquiredLeases">Receives the leases that were acquired.</param>
	/// <param name="collectBlockingIssues">
	/// Starts the checks of the state of the views and adds the views whose state blocks the operation
	/// to the list it receives, or <see langword="null"/> for an operation that no view state blocks.
	/// </param>
	/// <param name="canceledAcquisitions">
	/// Receives the views whose acquisition the stop of the coordinator canceled, instead of the returned issues, and
	/// the check of the views is skipped because the operation is canceled; or <see langword="null"/> to report such a
	/// view as a failed one.
	/// </param>
	/// <remarks>
	/// The check starts after every acquisition completed, in the dispatched action of the last acquisition,
	/// so typing that the dispatcher runs between two actions cannot land between the acquisitions and the check,
	/// and a lease that makes an editor read-only already holds when the check reads it. A view with a dispatcher
	/// of its own answers the check in a later action, and the lease keeps it from changing until then. When any view
	/// fails or blocks, the leases that were already acquired are rolled back and the rollback's release failures join
	/// the returned issues.
	/// </remarks>
	internal async Task<List<DocumentViewSynchronizationIssue>> AcquireAsync(
		IEnumerable<IDocumentView> views,
		List<IDocumentDeleteLeaseView> acquiredLeases,
		Action<ViewSection, List<DocumentViewSynchronizationIssue>>? collectBlockingIssues = null,
		List<DocumentViewSynchronizationIssue>? canceledAcquisitions = null
	)
	{
		List<DocumentViewSynchronizationIssue> issues = [];
		List<DocumentViewSynchronizationIssue> canceled = canceledAcquisitions ?? [];

		await ViewSection
			.RunAsync(
				dispatch,

				section =>
				{
					Acquire(section, views, acquiredLeases, failedLeaseIssues: issues, canceledLeaseIssues: canceledAcquisitions);

					// A rejected, failed or canceled acquisition rolls back the acquisitions that succeeded, and the check follows the rollback.
					section.Then(() =>
					{
						if (issues.Count == 0 && canceled.Count == 0)
							return;

						Release(section, acquiredLeases, issues);
					});

					section.Then(() =>
					{
						if (collectBlockingIssues is null || canceled.Count > 0)
							return;

						List<DocumentViewSynchronizationIssue> blockingIssues = [];
						collectBlockingIssues(section, blockingIssues);

						section.Then(() =>
						{
							if (blockingIssues.Count == 0)
								return;

							issues.AddRange(blockingIssues);
							Release(section, acquiredLeases, issues);
						});
					});
				}
			)
			.ConfigureAwait(false);

		return issues;
	}

	/// <summary>Releases the acquired leases through the dispatcher after a failed or abandoned operation.</summary>
	/// <param name="acquiredLeases">The leases to release.</param>
	/// <param name="failedViewIssues">Receives an issue for each lease whose release failed.</param>
	/// <remarks>
	/// Lease failures are recorded as unsynchronized view state by <see cref="Release"/> and reported as issues.
	/// </remarks>
	internal Task ReleaseAsync(List<IDocumentDeleteLeaseView> acquiredLeases, List<DocumentViewSynchronizationIssue> failedViewIssues) =>
		ViewSection.RunAsync(dispatch, section => Release(section, acquiredLeases, failedViewIssues));

	/// <summary>Releases the lease of every view; runs inside a dispatched action.</summary>
	/// <param name="section">
	/// The section whose dispatched action runs the call, and which continues after a release that completes later.
	/// </param>
	/// <param name="views">The leased views, which leave the list one at a time as their releases start.</param>
	/// <param name="failedViewIssues">
	/// Receives an issue for each lease whose release failed, or <see langword="null"/> to report none.
	/// </param>
	/// <param name="recordState">
	/// <see langword="true"/> to record a release failure as unsynchronized view state because the view stays attached
	/// after the operation; <see langword="false"/> when the views are detached afterwards, where recording state
	/// for a view about to disappear is pointless.
	/// </param>
	internal void Release(
		ViewSection section,
		List<IDocumentDeleteLeaseView> views,
		List<DocumentViewSynchronizationIssue>? failedViewIssues = null,
		bool recordState = true
	)
	{
		// A lease leaves the list before its release starts, so a fault later in the operation cannot release it a second time.
		while (views.Count > 0)
		{
			IDocumentDeleteLeaseView view = views[0];

			views.RemoveAt(0);

			section.Call(
				view,
				startAsync: () => ReleaseLeaseAsync(view, section.Lifetime),

				completed: release =>
				{
					if (!release.Failed)
						return;

					if (recordState)
						viewTracker.RecordFailure(view, release.Failure);

					failedViewIssues?.Add(DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(view), release.Failure));
				},

				unavailable: unavailable => (Failed: true, Failure: unavailable)
			);
		}
	}

	/// <summary>
	/// Releases the leases that an exit path skipped, as the best effort of <see cref="DeleteLeaseSet.DisposeAsync"/>.
	/// </summary>
	/// <param name="views">The leases still held.</param>
	/// <remarks>
	/// The acquired leases were latched on live views, so leaving them set would block every later synchronization.
	/// A failure here cannot be reported through a result the caller never receives, so it is recorded
	/// as unsynchronized view state instead.
	/// </remarks>
	internal async Task ReleaseViaDispatchAsync(List<IDocumentDeleteLeaseView> views)
	{
		bool released = false;

		try
		{
			await ViewSection
				.RunAsync(
					dispatch,

					section =>
					{
						Release(section, views);
						released = true;
					}
				)
				.ConfigureAwait(false);
		}
		catch
		{
			// A delegate that faults before running the action leaves every lease held, so each view is
			// recorded as unsynchronized. The release itself records a per-view failure for every view it
			// could not release, so a fault after the action ran must not over-mark the views that released
			// cleanly.
			if (released)
				return;

			foreach (IDocumentView view in views)
				viewTracker.RecordFailure(view);
		}
	}

	// A lease release that reports any outcome but Released or throws is a failure; a thrown call gets the
	// delete-lease failure code with its exception detail, unless it ended with the cancellation of its token, which carries the code of a
	// cancellation, while a reported outcome without a detail stays null because the view chose to report none.
	private static async ValueTask<(bool Failed, DocumentOperationFailure? Failure)> ReleaseLeaseAsync(
		IDocumentDeleteLeaseView view,
		CancellationToken cancellationToken
	)
	{
		try
		{
			DocumentViewDeleteLeaseResult lease = await view.ReleaseDeleteLeaseAsync(cancellationToken).ConfigureAwait(false);
			return lease.Outcome == DocumentViewDeleteLeaseOutcome.Released ? (false, null) : (true, lease.Failure);
		}
		catch (Exception exception)
		{
			return (true, ViewSynchronizer.FailureOfCall(DocumentViewOperationFailureCodes.DeleteLeaseFailed, exception, cancellationToken));
		}
	}

	// A thrown acquisition gets the delete-lease failure code with its exception detail, so the reported issue explains the failure instead of being a
	// code-less acquisition; one that ended with the cancellation of its token carries the code of a cancellation.
	private static async ValueTask<DocumentViewDeleteLeaseResult> AcquireLeaseAsync(
		IDocumentDeleteLeaseView view,
		CancellationToken cancellationToken
	)
	{
		try
		{
			return await view.AcquireDeleteLeaseAsync(cancellationToken).ConfigureAwait(false);
		}
		catch (Exception exception)
		{
			return new DocumentViewDeleteLeaseResult(
				DocumentViewDeleteLeaseOutcome.Failed,
				ViewSynchronizer.FailureOfCall(DocumentViewOperationFailureCodes.DeleteLeaseFailed, exception, cancellationToken)
			);
		}
	}

	// Acquires the delete lease on each view. Populates acquiredLeases with the views that acquired successfully and failedLeaseIssues with the
	// views that rejected or threw, each with the failure it reported; the caller rolls the acquired leases back when any view failed. A view whose
	// acquisition ended with a cancellation goes to canceledLeaseIssues, or to failedLeaseIssues when there is no such list. Runs inside a dispatched
	// action.
	private static void Acquire(
		ViewSection section,
		IEnumerable<IDocumentView> views,
		List<IDocumentDeleteLeaseView> acquiredLeases,
		List<DocumentViewSynchronizationIssue> failedLeaseIssues,
		List<DocumentViewSynchronizationIssue>? canceledLeaseIssues
	)
	{
		foreach (IDocumentView view in views)
		{
			// A view that does not implement the lease capability is skipped: it cannot hold state that
			// a delete or folder move would lose, so there is nothing to lease.
			if (view is not IDocumentDeleteLeaseView leaseView)
				continue;

			section.Call(
				view: leaseView,
				startAsync: token => AcquireLeaseAsync(leaseView, token),

				completed: lease =>
				{
					if (lease.Outcome == DocumentViewDeleteLeaseOutcome.Acquired)
					{
						acquiredLeases.Add(leaseView);
						return;
					}

					DocumentViewSynchronizationIssue issue = DocumentViewSynchronizationIssue.FailedView(ViewIdReader.Read(view), lease.Failure);

					if (canceledLeaseIssues is not null && lease.Failure?.Code == DocumentOperationFailureCodes.Canceled)
						canceledLeaseIssues.Add(issue);
					else
						failedLeaseIssues.Add(issue);
				},

				unavailable: unavailable => new DocumentViewDeleteLeaseResult(DocumentViewDeleteLeaseOutcome.Failed, unavailable)
			);
		}
	}
}
