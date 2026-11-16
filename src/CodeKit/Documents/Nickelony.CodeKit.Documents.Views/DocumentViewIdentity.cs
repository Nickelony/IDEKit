using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views;

/// <summary>Describes a document identity change acknowledged by a view.</summary>
/// <param name="OldDocumentKey">The document instance the view was attached to before the change.</param>
/// <param name="OldDocumentUri">The document URI the view was attached to before the change.</param>
/// <param name="Snapshot">The snapshot after the change; it carries the new path, content, and version.</param>
/// <remarks>
/// <see cref="OldDocumentUri"/> identifies the view's document before a rename or folder move;
/// <see cref="Snapshot"/> carries the new path, content, version, and preserved document key.
/// </remarks>
public sealed record DocumentViewIdentityChange(DocumentKey OldDocumentKey, DocumentUri OldDocumentUri, DocumentSnapshot Snapshot);

/// <summary>Contains the outcome of updating a view's document identity.</summary>
/// <param name="Outcome">The identity update outcome.</param>
/// <param name="Failure">Explains a failed identity update, when one occurred.</param>
/// <remarks>
/// A failed result causes the coordinator to retain the view's prior registration and mark it unsynchronized;
/// a successful result updates the registration and clears that state.
/// </remarks>
public sealed record DocumentViewIdentityResult(DocumentViewIdentityOutcome Outcome, DocumentOperationFailure? Failure = null);

/// <summary>Describes the outcome of updating a view's document identity.</summary>
/// <remarks>
/// The set is closed: a view reports <see cref="Updated"/> or <see cref="Failed"/>,
/// and <see cref="DocumentViewIdentityResult.Failure"/> carries the detail
/// of a failure. A <see langword="switch"/> over the outcome treats <see cref="Unknown"/> as a failure and needs
/// no other default branch.
/// </remarks>
public enum DocumentViewIdentityOutcome
{
	/// <summary>No outcome was recorded; a view never returns it, and the coordinator treats it as a failure.</summary>
	Unknown = 0,

	/// <summary>The view applied the identity change.</summary>
	Updated = 1,

	/// <summary>The view rejected the identity change or could not apply it.</summary>
	Failed = 2,
}
