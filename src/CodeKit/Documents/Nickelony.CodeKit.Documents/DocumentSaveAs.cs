using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that a document be persisted at a destination path.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The source stamp that must still match before the write.</param>
/// <param name="DestinationPath">The path that receives the written copy.</param>
/// <remarks>
/// The source file is retained; the tracked document is retargeted to the destination on success.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentSaveAsRequest(DocumentRequestIdentity Identity, FileStamp ExpectedOnDiskStamp, string DestinationPath);

/// <summary>Describes the outcome of saving a document at a destination path.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentSaveAsOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The document was saved at the destination path; a destination that resolves to the document's own file is saved
	/// in place.
	/// </summary>
	SavedAs = 1,

	/// <summary>The destination path is blank or cannot be normalized.</summary>
	InvalidPath = 2,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 4,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 5,

	/// <summary>A delete or another file operation holds the document.</summary>
	OperationInProgress = 6,

	/// <summary>The destination path already holds a file or a folder.</summary>
	DestinationExists = 7,

	/// <summary>
	/// A tracked document already occupies the destination path. The document issuing the save is excluded:
	/// saving onto its own file is a save in place and reports <see cref="DocumentSaveAsOutcome.SavedAs"/>.
	/// </summary>
	DestinationTracked = 8,

	/// <summary>
	/// The destination path is reserved by another operation: a file move or save-as destination reservation,
	/// or a folder whose rename or recursive delete is in flight.
	/// </summary>
	DestinationBusy = 9,

	/// <summary>The source file stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 10,

	/// <summary>The write did not complete because of an unexpected error.</summary>
	WriteFailed = 11,

	/// <summary>The write may have completed, and its final state is unknown.</summary>
	ReplacementStateUnknown = 12,

	/// <summary>The save-as was canceled, so the destination was not written.</summary>
	Canceled = 13,
}

/// <summary>Contains the outcome of saving a document at a destination path.</summary>
/// <param name="Outcome">The save-as outcome.</param>
/// <param name="RequestedIdentity">
/// The document instance, URI, and version supplied with the request: the identity before the save-as.
/// The retargeted identity is in <see cref="Snapshot"/>.
/// </param>
/// <param name="Snapshot">
/// The current document state; <see langword="null"/> when the document was not found or the request path was invalid.
/// </param>
/// <param name="ObservedOnDiskStamp">
/// The stamp that closes the write: the resulting destination stamp after a successful save-as, or the stamp observed
/// when a conflict or destination collision was detected; <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record DocumentSaveAsResult(
	DocumentSaveAsOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the outcome is <see cref="DocumentSaveAsOutcome.SavedAs"/>, which carries the
	/// snapshot.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome == DocumentSaveAsOutcome.SavedAs;
}
