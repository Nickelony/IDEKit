using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests deletion of a document.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The on-disk stamp that must still match before deletion.</param>
/// <remarks>
/// Deletion uses the file system supplied to the store, so it follows the policy
/// on <see cref="IDocumentFileSystem.DeleteAsync"/>.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentDeleteRequest(DocumentRequestIdentity Identity, FileStamp ExpectedOnDiskStamp);

/// <summary>Describes the outcome of deleting a document.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentDeleteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The file was deleted, and the document stopped being tracked.</summary>
	Deleted = 1,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 2,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 3,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 4,

	/// <summary>A delete or another disk operation holds the document.</summary>
	OperationInProgress = 5,

	/// <summary>The on-disk stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 6,

	/// <summary>The delete did not complete because of an unexpected error.</summary>
	DeleteFailed = 7,

	/// <summary>
	/// The delete was canceled, so the file was not deleted: the caller canceled its token, or the coordinator of the
	/// views stopped while it acquired their delete leases.
	/// </summary>
	Canceled = 8,

	/// <summary>
	/// The document has no file, as an untitled document has none, so there is nothing to delete; close it instead.
	/// </summary>
	NotOnDisk = 9,
}

/// <summary>Contains the outcome of deleting a document.</summary>
/// <param name="Outcome">The delete outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">
/// The current tracked state; for a successful delete, the state immediately before removal.
/// <see langword="null"/> when the document was not found.
/// </param>
/// <param name="ObservedOnDiskStamp">
/// The stamp that closes the delete: the one the file system reports after a successful delete, or the stamp observed
/// in a conflict or failure; <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <remarks>
/// The local file system (<see cref="LocalDocumentFileSystem"/>) reports no stamp after a successful delete.
/// </remarks>
public sealed record DocumentDeleteResult(
	DocumentDeleteOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the outcome is <see cref="DocumentDeleteOutcome.Deleted"/>, and the snapshot
	/// holds the state immediately before the removal.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome == DocumentDeleteOutcome.Deleted;
}
