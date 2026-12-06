using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests persistence of the current logical document content.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The on-disk stamp that must still match before writing.</param>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentSaveRequest(DocumentRequestIdentity Identity, FileStamp ExpectedOnDiskStamp);

/// <summary>Describes the outcome of persisting a document.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentSaveOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The captured logical content and format were installed as the saved text; a clean existing document
	/// saves as a no-op.
	/// </summary>
	Saved = 1,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 2,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 3,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 4,

	/// <summary>A delete or another disk operation holds the document.</summary>
	OperationInProgress = 5,

	/// <summary>
	/// The expected stamp disagrees with the store's state; a write checks it against a fresh capture of the file,
	/// and a clean no-op against the tracked stamp.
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

	/// <summary>The save was canceled, so the file was not written.</summary>
	Canceled = 9,

	/// <summary>
	/// The document has no file, as an untitled document has none, so there is nothing to write;
	/// save it as a file first.
	/// </summary>
	NotOnDisk = 10,
}

/// <summary>Contains the outcome of persisting a document.</summary>
/// <param name="Outcome">The save outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">The current tracked state; <see langword="null"/> when the document was not found.</param>
/// <param name="ObservedOnDiskStamp">
/// The stamp that closes the operation: the stamp of a completed write, or the stamp observed in a conflict or failure;
/// <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <remarks>
/// After a successful write, the stamp is the one the replacement reports,
/// or a fresh capture when the file system reports none. A completed write whose stamp cannot be captured
/// reports <see cref="DocumentSaveOutcome.ReplacementStateUnknown"/>.
/// </remarks>
public sealed record DocumentSaveResult(
	DocumentSaveOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the outcome is <see cref="DocumentSaveOutcome.Saved"/>, which carries the
	/// snapshot.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome == DocumentSaveOutcome.Saved;
}
