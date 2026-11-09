using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Describes a document identity change acknowledged by a view.</summary>
/// <param name="OldDocumentKey">The document instance the view was attached to before the change.</param>
/// <param name="OldDocumentId">The normalized document id the view was attached to before the change.</param>
/// <param name="Snapshot">The snapshot after the change; it carries the new path, content, and version.</param>
/// <remarks>
/// <see cref="OldDocumentId"/> identifies the view's document before a rename or directory move;
/// <see cref="Snapshot"/> carries the new path, content, version, and preserved document key.
/// </remarks>
public sealed record DocumentViewIdentityChange(DocumentKey OldDocumentKey, string OldDocumentId, DocumentSnapshot Snapshot);

/// <summary>Contains the outcome of updating a view's document identity.</summary>
/// <param name="Outcome">The identity update outcome.</param>
/// <param name="Failure">Explains a failed identity update, when one occurred.</param>
/// <remarks>
/// A failed result causes the coordinator to retain the view's prior registration and mark it unsynchronized; a successful result updates
/// the registration and clears that state.
/// </remarks>
public sealed record DocumentViewIdentityResult(DocumentViewIdentityOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of updating a view's document identity.</summary>
/// <remarks>
/// The set is closed because an identity update either succeeds or fails, and <see cref="DocumentViewIdentityResult.Failure"/> carries the detail
/// of a failure, so a <see langword="switch"/> over the outcome needs no default branch.
/// </remarks>
public enum DocumentViewIdentityOutcome
{
	/// <summary>No outcome was recorded; a default-constructed result does not describe a completed operation.</summary>
	Unknown = 0,

	Updated = 1,

	/// <summary>The view rejected the identity change or could not apply it.</summary>
	Failed = 2,
}
