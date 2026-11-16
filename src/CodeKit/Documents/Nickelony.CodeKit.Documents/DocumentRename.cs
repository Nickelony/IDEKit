using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that a document move to a new path.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The source stamp that must still match before the move.</param>
/// <param name="DestinationPath">The path that receives the moved file.</param>
/// <param name="ReplaceExisting">
/// Whether a file that exists at the destination is replaced by the move, so the document follows the file onto a path
/// that an overwrite replaces; defaults to <see langword="false"/>.
/// </param>
/// <remarks>
/// <para>
/// The expected source stamp protects the move from an external source-file change.
/// A request whose expected stamp is missing retargets the document identity without a file-system
/// move and keeps the missing stamp, so a later commit creates the file at the new path. The source is re-checked
/// before the retarget, reporting <see cref="DocumentRenameOutcome.ExternalFileConflict"/> for a file
/// or directory that appeared and <see cref="DocumentRenameOutcome.DestinationExists"/> for an existing destination,
/// even with <paramref name="ReplaceExisting"/>.
/// </para>
/// <para>
/// A replacing rename
/// sets the destination file aside only after the source file proved current, moves the source, and deletes the aside
/// copy after the move succeeded, clearing the read-only attribute first when that is what refuses the delete.
/// A copy that cannot be deleted stays beside the destination under a temporary name,
/// the rename still succeeds, and <see cref="DocumentRenameResult.LeftoverPath"/> names the copy.
/// A failed move puts the destination back, so it survives; when that fails too, or the move
/// leaves its own state unknown, the outcome is <see cref="DocumentRenameOutcome.MoveStateUnknown"/>
/// and the failure names the path that holds the replaced file. A destination that a tracked
/// document shows reports <see cref="DocumentRenameOutcome.DestinationInUse"/>, and a destination
/// directory reports <see cref="DocumentRenameOutcome.DestinationExists"/>, because neither is replaced silently.
/// </para>
/// </remarks>
public sealed record DocumentRenameRequest(
	DocumentRequestIdentity Identity,
	FileStamp ExpectedOnDiskStamp,
	string DestinationPath,
	bool ReplaceExisting = false
);

/// <summary>Describes the outcome of renaming a document.</summary>
public enum DocumentRenameOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The document rename landed; a rename whose source file was missing retargets the identity to the destination
	/// without a file-system move.
	/// </summary>
	Renamed = 1,

	/// <summary>
	/// The destination path is identical to the document's path after normalization; a case-only difference
	/// is a real rename.
	/// </summary>
	NoChange = 2,

	InvalidPath = 3,

	StaleDocument = 4,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleDocumentInstance = 5,

	DocumentNotFound = 6,

	OperationInProgress = 7,

	/// <summary>The source file stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 8,

	DestinationExists = 9,

	/// <summary>A tracked document already occupies the destination path.</summary>
	DestinationInUse = 10,

	/// <summary>
	/// The destination path is reserved by another operation: a file move or save-as destination reservation,
	/// or a directory whose rename or recursive delete is in flight.
	/// </summary>
	DestinationBusy = 11,

	/// <summary>The move did not complete because of an unexpected error.</summary>
	MoveFailed = 12,

	/// <summary>
	/// The move failed and its final state could not be established; for example, a case-only move whose rollback
	/// move also failed, or a replaced file that could not be put back.
	/// </summary>
	MoveStateUnknown = 13,

	Canceled = 14,

	/// <summary>
	/// The document has no file, as an untitled document has none, so there is nothing to move;
	/// save it as a file instead.
	/// </summary>
	NotOnDisk = 15,
}

/// <summary>Contains the outcome of renaming a document.</summary>
/// <param name="Outcome">The rename outcome.</param>
/// <param name="RequestedIdentity">
/// The document instance, URI, and version supplied with the request: the identity before the rename.
/// The renamed identity is in <see cref="Snapshot"/>.
/// </param>
/// <param name="Snapshot">
/// The current document state; <see langword="null"/> when the document was not found or the request path was invalid.
/// </param>
/// <param name="ObservedOnDiskStamp">
/// The stamp that closes the rename. After a successful move it is the stamp
/// of the moved file (captured at the destination when the file system reports none, and the request's expected stamp
/// when that capture fails; <see cref="FileStamp.Missing"/> when a missing source was retargeted). When a conflict
/// or failure was detected it is the stamp observed then. It is <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <param name="LeftoverPath">
/// The path that still holds the replaced file when a replacing rename took place but the delete
/// of the replaced copy failed; <see langword="null"/> when nothing was left behind.
/// </param>
public sealed record DocumentRenameResult(
	DocumentRenameOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null,
	string? LeftoverPath = null
);
