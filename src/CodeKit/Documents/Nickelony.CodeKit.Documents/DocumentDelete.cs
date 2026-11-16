using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests deletion of a document.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The on-disk stamp that must still match before deletion.</param>
/// <remarks>
/// Deletion uses the file system supplied to the store, so it follows the policy
/// on <see cref="IDocumentFileSystem.DeleteAsync"/>.
/// </remarks>
public sealed record DocumentDeleteRequest(DocumentRequestIdentity Identity, FileStamp ExpectedOnDiskStamp);

/// <summary>Describes the outcome of deleting a document.</summary>
public enum DocumentDeleteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	Deleted = 1,

	StaleDocument = 2,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleDocumentInstance = 3,

	DocumentNotFound = 4,

	OperationInProgress = 5,

	/// <summary>The on-disk stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 6,

	/// <summary>The delete did not complete because of an unexpected error.</summary>
	DeleteFailed = 7,

	Canceled = 8,

	/// <summary>
	/// The document has no file, as an untitled document has none, so there is nothing to delete; release it instead.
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
/// The stamp that closes the delete: the stamp reported by the file system after a successful
/// delete (the default file system reports none), or the stamp observed when a conflict or failure was detected;
/// <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record DocumentDeleteResult(
	DocumentDeleteOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
);
