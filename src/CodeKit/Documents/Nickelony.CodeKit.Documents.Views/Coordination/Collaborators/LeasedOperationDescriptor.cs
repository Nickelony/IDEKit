using Nickelony.CodeKit.Documents;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>The steps of one leased coordinator operation that differ from the others.</summary>
/// <typeparam name="TStoreResult">The result type of the store operation.</typeparam>
/// <typeparam name="TResult">The result type of the coordinator operation.</typeparam>
internal sealed class LeasedOperationDescriptor<TStoreResult, TResult>
{
	/// <summary>The views whose delete lease the operation acquires.</summary>
	internal required IEnumerable<IDocumentView> Views { get; init; }

	/// <summary>
	/// Starts the checks of the views whose state may block the operation and adds each blocking view to the list.
	/// </summary>
	/// <remarks>
	/// The checks run in the dispatched action that acquires the leases, after they are acquired.
	/// <see langword="null"/> for an operation that no view state blocks.
	/// </remarks>
	internal Action<ViewSection, List<DocumentViewSynchronizationIssue>>? CollectBlockingIssues { get; init; }

	/// <summary>Runs the store operation once every lease is acquired.</summary>
	internal required Func<Task<TStoreResult>> RunStoreAsync { get; init; }

	/// <summary>Reports whether the store operation took effect, so the views are updated, not only released.</summary>
	internal required Func<TStoreResult, bool> IsApplied { get; init; }

	/// <summary>
	/// Updates the views after an applied store operation; runs inside a dispatched action of the section it receives.
	/// </summary>
	/// <remarks>
	/// Receives the section that continues after a view call that completes later, the store result and the list
	/// that collects the views whose update failed.
	/// </remarks>
	internal required Action<ViewSection, TStoreResult, List<DocumentViewSynchronizationIssue>> UpdateViews { get; init; }

	/// <summary>Selects whether the leases are released before or after <see cref="UpdateViews"/>.</summary>
	internal required DeleteLeaseReleaseMode Release { get; init; }

	/// <summary>Builds the result for an operation that a view's rejected lease or its state blocked.</summary>
	internal required Func<IReadOnlyList<DocumentViewSynchronizationIssue>, TResult> CreateBlocked { get; init; }

	/// <summary>
	/// Builds the canceled result of an operation whose lease acquisition the stop of the coordinator canceled: the
	/// store was not reached, and the leases were rolled back.
	/// </summary>
	/// <remarks>
	/// Receives the views that failed for their own reasons, which includes a lease that did not roll back; the
	/// canceled acquisition itself is no failure of the view.
	/// </remarks>
	internal required Func<IReadOnlyList<DocumentViewSynchronizationIssue>, TResult> CreateCanceled { get; init; }

	/// <summary>Builds the result from the store result and the views that stayed unsynchronized.</summary>
	internal required Func<TStoreResult, IReadOnlyList<DocumentViewSynchronizationIssue>, TResult> CreateResult { get; init; }
}

/// <summary>Selects when a leased operation releases the leases it acquired after an applied store operation.</summary>
internal enum DeleteLeaseReleaseMode
{
	/// <summary>
	/// Before the views update, for views that close afterwards, so a release failure is reported without recording
	/// state on a view about to detach.
	/// </summary>
	BeforeViewUpdates,

	/// <summary>
	/// After the views update, for views that stay attached, so a release failure is recorded as unsynchronized
	/// view state.
	/// </summary>
	AfterViewUpdates,
}
