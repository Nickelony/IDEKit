namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Represents a document view that can hold a delete lease for an in-flight delete or directory move.</summary>
/// <remarks>
/// <para>
/// The coordinator enters the lease on every attached view that implements this interface before a file delete, a directory move,
/// or a directory delete, and releases it afterwards. A view that implements only <see cref="IDocumentView"/> is skipped: it cannot hold
/// state that one of those operations would lose, so it has nothing to lease.
/// </para>
/// <para>
/// The leases of concurrent operations nest: a directory delete and a file delete inside it can each enter the lease of one view, so a view counts
/// its entries and lifts its barrier only when the last one is released.
/// </para>
/// </remarks>
public interface IDocumentDeleteLeaseView : IDocumentView
{
	/// <summary>Enters the view's delete lease for an in-flight file delete, directory delete, or directory move.</summary>
	/// <returns>
	/// <see cref="DocumentViewDeleteLeaseOutcome.Entered"/>, or <see cref="DocumentViewDeleteLeaseOutcome.Failed"/> from a view
	/// that cannot enter the lease.
	/// </returns>
	DocumentViewDeleteLeaseResult EnterDeleteLease();

	/// <summary>Releases one entry of the view's delete lease after its operation completed or was abandoned.</summary>
	/// <returns>
	/// <see cref="DocumentViewDeleteLeaseOutcome.Released"/>, or <see cref="DocumentViewDeleteLeaseOutcome.Failed"/> from a view
	/// that cannot release the lease.
	/// </returns>
	/// <remarks>
	/// Releasing a lease that is not held is a no-op that reports <see cref="DocumentViewDeleteLeaseOutcome.Released"/>.
	/// </remarks>
	DocumentViewDeleteLeaseResult ReleaseDeleteLease();
}
