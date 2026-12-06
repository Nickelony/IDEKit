using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that a document move to a new path.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ExpectedOnDiskStamp">The source stamp that must still match before the move.</param>
/// <param name="DestinationPath">The path that receives the moved file.</param>
/// <remarks>
/// The expected source stamp protects the move from an external change to the source file. A request whose expected
/// stamp is missing retargets the document identity without a file-system move, and keeps the missing stamp,
/// so a later save creates the file at the new path. In that case, the source is re-checked before the retarget:
/// a file or folder that appeared reports <see cref="DocumentRenameOutcome.ExternalFileConflict"/>,
/// and an existing destination reports <see cref="DocumentRenameOutcome.DestinationExists"/>,
/// even with <see cref="Overwrite"/>.
/// A replacing rename sets the destination file aside only after the source
/// file proved current, moves the source, and deletes the aside copy after the move succeeded, clearing the read-only
/// attribute first when that refuses the delete. <see cref="DocumentRenameResult.LeftoverPath"/> names a copy
/// that the delete left, and <see cref="DocumentRenameOutcome.MoveStateUnknown"/> reports
/// a move whose final state is not known. A destination that a tracked
/// document shows reports <see cref="DocumentRenameOutcome.DestinationTracked"/>, and a destination
/// folder reports <see cref="DocumentRenameOutcome.DestinationExists"/>, because neither is replaced silently. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#document-scope">document store guide</see>
/// describes the order of those steps.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentRenameRequest(DocumentRequestIdentity Identity, FileStamp ExpectedOnDiskStamp, string DestinationPath)
{
	/// <summary>
	/// Whether a file that exists at the destination is replaced by the move, so the document follows the file onto a path
	/// that an overwrite replaces; defaults to <see langword="false"/>.
	/// </summary>
	public bool Overwrite { get; init; }
}

/// <summary>Describes the outcome of renaming a document.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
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
	Unchanged = 2,

	/// <summary>The destination path is blank or cannot be normalized.</summary>
	InvalidPath = 3,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 4,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 5,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 6,

	/// <summary>A file operation holds the document, so nothing moved.</summary>
	OperationInProgress = 7,

	/// <summary>The source file stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 8,

	/// <summary>The destination holds a file or a folder that the rename does not replace.</summary>
	DestinationExists = 9,

	/// <summary>A tracked document already occupies the destination path.</summary>
	DestinationTracked = 10,

	/// <summary>
	/// The destination path is reserved by another operation: a file move or save-as destination reservation,
	/// or a folder whose rename or recursive delete is in flight.
	/// </summary>
	DestinationBusy = 11,

	/// <summary>The move did not complete because of an unexpected error.</summary>
	MoveFailed = 12,

	/// <summary>
	/// The move failed and its final state is unknown, as when a case-only move's rollback also fails or a replaced
	/// file cannot be put back.
	/// </summary>
	MoveStateUnknown = 13,

	/// <summary>The rename was canceled before the file moved.</summary>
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
/// The stamp that closes the rename: the moved file's stamp after a successful move, or the stamp observed
/// in a conflict or failure; <see langword="null"/> when none was observed.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <param name="LeftoverPath">
/// The path that still holds the replaced file when a replacing rename took place but the delete
/// of the replaced copy failed; <see langword="null"/> when nothing was left behind.
/// </param>
/// <remarks>
/// After a successful move, the stamp is the one the file system reports, or a capture at the destination
/// when it reports none, or the request's expected stamp when that capture fails. A retarget of a missing source
/// reports <see cref="FileStamp.Missing"/>.
/// </remarks>
public sealed record DocumentRenameResult(
	DocumentRenameOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null,
	string? LeftoverPath = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the document was renamed (<see cref="DocumentRenameOutcome.Renamed"/>) or
	/// already stood at the destination (<see cref="DocumentRenameOutcome.Unchanged"/>), and the snapshot is set.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome is DocumentRenameOutcome.Renamed or DocumentRenameOutcome.Unchanged;
}
