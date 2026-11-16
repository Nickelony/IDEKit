namespace Nickelony.CodeKit.Documents.Views;

/// <summary>
/// Represents a document view that can hold a delete lease for an in-flight delete or directory move.
/// </summary>
/// <remarks>
/// <para>
/// The coordinator enters the lease on every attached view that implements this interface
/// before a file delete, a directory move, or a directory delete, and releases it afterwards. A view that implements
/// only <see cref="IDocumentView"/> is skipped: it cannot hold state that one of those operations would lose,
/// so it has nothing to lease.
/// </para>
/// <para>
/// The leases of concurrent operations nest: a directory delete and a file delete inside it can each enter the lease
/// of one view, so a view counts its entries and lifts its barrier only when the last one is released.
/// </para>
/// <para>
/// The coordinator reads the state of the views only after every entry completed, so the barrier must hold
/// once the task of <see cref="EnterDeleteLeaseAsync"/> completes: typing the view accepted before that is seen
/// by the check, and typing after it is refused.
/// </para>
/// </remarks>
public interface IDocumentDeleteLeaseView : IDocumentView
{
	/// <summary>
	/// Enters the view's delete lease for an in-flight file delete, directory delete, or directory move.
	/// </summary>
	/// <param name="cancellationToken">
	/// A token that can cancel the entry, which the coordinator cancels when it stops.
	/// </param>
	/// <returns>
	/// <see cref="DocumentViewDeleteLeaseOutcome.Entered"/>, or <see cref="DocumentViewDeleteLeaseOutcome.Failed"/>
	/// from a view that cannot enter the lease.
	/// </returns>
	ValueTask<DocumentViewDeleteLeaseResult> EnterDeleteLeaseAsync(CancellationToken cancellationToken = default);

	/// <summary>Releases one entry of the view's delete lease after its operation completed or was abandoned.</summary>
	/// <param name="cancellationToken">
	/// A token that the coordinator cancels when it stops, and that no caller token cancels, because every entry
	/// is released once.
	/// </param>
	/// <returns>
	/// <see cref="DocumentViewDeleteLeaseOutcome.Released"/>, or <see cref="DocumentViewDeleteLeaseOutcome.Failed"/>
	/// from a view that cannot release the lease.
	/// </returns>
	/// <remarks>
	/// Releasing a lease that is not held
	/// is a no-op that reports <see cref="DocumentViewDeleteLeaseOutcome.Released"/>. The coordinator releases
	/// each entry once, whatever the outcome of its operation.
	/// </remarks>
	ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync(CancellationToken cancellationToken = default);
}
