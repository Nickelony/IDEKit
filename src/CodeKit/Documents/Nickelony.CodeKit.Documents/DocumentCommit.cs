using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests persistence of the current logical document content.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The on-disk stamp that must still match before writing.</param>
public sealed record DocumentCommitRequest(DocumentRequestIdentity Identity, FileStamp ExpectedOnDiskStamp);

/// <summary>Describes the outcome of persisting a document.</summary>
public enum DocumentCommitOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The captured logical content and format were installed as the persisted baseline; a clean existing document
	/// commits as a no-op.
	/// </summary>
	Committed = 1,

	StaleDocument = 2,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleDocumentInstance = 3,

	DocumentNotFound = 4,

	OperationInProgress = 5,

	/// <summary>
	/// The stamp expected by the commit disagrees with the store's state: it is validated against a fresh capture
	/// when the commit writes, or against the tracked stamp for a clean no-op.
	/// </summary>
	ExternalFileConflict = 6,

	/// <summary>
	/// The write did not complete because of an unexpected error; the tracked stamp stays the one the text
	/// was read from.
	/// </summary>
	WriteFailed = 7,

	/// <summary>
	/// The write may have completed; the store installs the stamp it observed, and the next explicit save recovers.
	/// </summary>
	ReplacementStateUnknown = 8,

	Canceled = 9,

	/// <summary>
	/// The document has no file, as an untitled document has none, so there is nothing to write;
	/// save it as a file first.
	/// </summary>
	NotOnDisk = 10,
}

/// <summary>Contains the outcome of persisting a document.</summary>
/// <param name="Outcome">The commit outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">The current tracked state; <see langword="null"/> when the document was not found.</param>
/// <param name="ObservedOnDiskStamp">
/// The stamp
/// that closes the operation. After a successful write it is the resulting on-disk stamp, reported by the replacement
/// or re-captured when the file system does not report one; a completed replacement whose stamp
/// cannot be established reports <see cref="DocumentCommitOutcome.ReplacementStateUnknown"/>. Otherwise, it is the stamp
/// observed when a conflict or failure was detected, and <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record DocumentCommitResult(
	DocumentCommitOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
);
