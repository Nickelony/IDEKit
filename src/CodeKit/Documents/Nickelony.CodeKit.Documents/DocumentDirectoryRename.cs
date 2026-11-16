using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests a directory move and the document identity updates it implies.</summary>
/// <param name="SourceDirectoryPath">The directory path that is moved.</param>
/// <param name="DestinationDirectoryPath">The path that receives the moved directory.</param>
/// <param name="ReplaceExisting">
/// Whether a directory that exists at the destination is replaced with everything below it by the move,
/// so the documents follow the folder onto a path that an overwrite replaces; defaults to <see langword="false"/>.
/// </param>
/// <remarks>
/// <para>
/// Every tracked descendant of the source directory is part
/// of the operation: the directory move applies to the complete directory on disk, so each descendant's identity path
/// is rebased onto the destination and each descendant's file stamp is validated against the stamp the store currently
/// tracks before the move starts. A descendant whose file changed since the store last observed it stops the operation
/// with <see cref="DocumentDirectoryRenameOutcome.ExternalFileConflict"/>.
/// </para>
/// <para>
/// A replacing
/// rename requires the source to be an existing directory, sets the destination directory aside, moves the source,
/// and deletes the aside copy after the move succeeded, clearing the read-only attributes below it first
/// when they refuse the delete. A copy that cannot be deleted stays beside the destination under a hidden name,
/// the rename still succeeds, and <see cref="DocumentDirectoryRenameResult.LeftoverPath"/> names the copy.
/// A failed move puts the destination back, so it survives; when that fails too, or the move
/// leaves its own state unknown, the outcome is <see cref="DocumentDirectoryRenameOutcome.MoveStateUnknown"/>
/// and the failure names the path that holds the replaced directory. A tracked document
/// at or below the destination reports <see cref="DocumentDirectoryRenameOutcome.DestinationInUse"/>, and a destination
/// that contains the source or lies inside it reports <see cref="DocumentDirectoryRenameOutcome.DestinationExists"/>,
/// because replacing it would take the source with it. A rename that only changes the case of the directory
/// replaces nothing.
/// </para>
/// </remarks>
public sealed record DocumentDirectoryRenameRequest(string SourceDirectoryPath, string DestinationDirectoryPath, bool ReplaceExisting = false);

/// <summary>Describes the outcome of renaming a directory and its tracked documents.</summary>
public enum DocumentDirectoryRenameOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The directory rename landed and the tracked descendants were rebased onto the destination.</summary>
	Renamed = 1,

	/// <summary>
	/// The destination path is identical to the source path after normalization; a case-only difference
	/// is a real rename.
	/// </summary>
	NoChange = 2,

	InvalidPath = 3,

	OperationInProgress = 4,

	/// <summary>A tracked descendant's file stamp changed before the directory move.</summary>
	ExternalFileConflict = 5,

	DestinationExists = 6,

	/// <summary>
	/// A tracked document already uses a destination identity, or two moving documents would take the same one.
	/// </summary>
	DestinationInUse = 7,

	/// <summary>
	/// Another operation reserves one of the destination identity paths, an in-flight directory rename or recursive
	/// delete covers the destination, or a load or write is in flight below it.
	/// </summary>
	DestinationBusy = 8,

	/// <summary>The move did not complete because of an unexpected error.</summary>
	MoveFailed = 9,

	/// <summary>
	/// The move failed and its final state could not be established, or a replaced directory
	/// could not be put back; the tracked descendants keep their previous identities.
	/// </summary>
	MoveStateUnknown = 10,

	Canceled = 11,
}

/// <summary>Contains the outcome of renaming a directory and its tracked documents.</summary>
/// <param name="Outcome">The directory rename outcome.</param>
/// <param name="SourceDirectoryPath">The source directory path supplied with the request.</param>
/// <param name="DestinationDirectoryPath">The destination directory path supplied with the request.</param>
/// <param name="Snapshots">
/// The current snapshots of the affected tracked descendants; empty when the path is invalid.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <param name="LeftoverPath">
/// The path that still holds the replaced directory when a replacing rename took place but the delete
/// of the replaced copy failed; <see langword="null"/> when nothing was left behind.
/// </param>
public sealed record DocumentDirectoryRenameResult(
	DocumentDirectoryRenameOutcome Outcome,
	string SourceDirectoryPath,
	string DestinationDirectoryPath,
	IReadOnlyList<DocumentSnapshot> Snapshots,
	DocumentOperationFailure? Failure = null,
	string? LeftoverPath = null
);
