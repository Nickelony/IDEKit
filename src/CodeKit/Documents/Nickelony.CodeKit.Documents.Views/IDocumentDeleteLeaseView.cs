namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Represents a document view that can hold a delete lease for an in-flight delete or folder move.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The coordinator acquires the lease on every attached view that implements this interface before a file delete,
/// a folder move or a folder delete, and it releases the lease afterwards.
/// </description>
/// </item>
/// <item>
/// <description>
/// A view that implements only <see cref="IDocumentView"/> is skipped, because it cannot hold state
/// that one of those operations would lose.
/// </description>
/// </item>
/// <item>
/// <description>
/// The leases of concurrent operations nest: a folder delete and a file delete inside it can each acquire the lease
/// of one view, so a view counts the leases it holds and lifts its barrier only when the last one is released.
/// </description>
/// </item>
/// <item>
/// <description>
/// The coordinator reads the state of the views only after every acquisition completed, so the barrier must hold
/// once the task of <see cref="AcquireDeleteLeaseAsync"/> completes. Typing the view accepted before that is seen
/// by the check, and typing after it is refused.
/// </description>
/// </item>
/// </list>
/// <para>
/// Members added after 1.0 arrive as default interface members, so a view that the host wrote keeps compiling.
/// </para>
/// </remarks>
public interface IDocumentDeleteLeaseView : IDocumentView
{
	/// <summary>Acquires the view's delete lease for an in-flight file delete, folder delete, or folder move.</summary>
	/// <param name="cancellationToken">
	/// A token that can cancel the acquisition, which the coordinator cancels when it stops.
	/// </param>
	/// <returns>
	/// <see cref="DocumentViewDeleteLeaseOutcome.Acquired"/>, or <see cref="DocumentViewDeleteLeaseOutcome.Failed"/>
	/// from a view that cannot acquire the lease.
	/// </returns>
	ValueTask<DocumentViewDeleteLeaseResult> AcquireDeleteLeaseAsync(CancellationToken cancellationToken = default);

	/// <summary>Releases the view's delete lease once, after its operation completed or was abandoned.</summary>
	/// <param name="cancellationToken">
	/// A token that the coordinator cancels when it stops, and that no caller token cancels, because every lease it acquired
	/// is released once.
	/// </param>
	/// <returns>
	/// <see cref="DocumentViewDeleteLeaseOutcome.Released"/>, or <see cref="DocumentViewDeleteLeaseOutcome.Failed"/>
	/// from a view that cannot release the lease.
	/// </returns>
	/// <remarks>
	/// Releasing a lease that is not held
	/// is a no-op that reports <see cref="DocumentViewDeleteLeaseOutcome.Released"/>. The coordinator releases
	/// each lease it acquired once, whatever the outcome of its operation. A release runs to its end when its token is
	/// canceled; one that throws <see cref="OperationCanceledException"/> while its token is canceled still counts as a
	/// failed release, reported with the code <see cref="Failures.DocumentOperationFailureCodes.Canceled"/> as every
	/// canceled call is, because the code names what ended the call and the exception stays on the failure.
	/// </remarks>
	ValueTask<DocumentViewDeleteLeaseResult> ReleaseDeleteLeaseAsync(CancellationToken cancellationToken = default);
}
