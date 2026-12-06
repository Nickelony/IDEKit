using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests a folder move and the document identity updates it implies.</summary>
/// <param name="SourceFolderPath">The folder path that is moved.</param>
/// <param name="DestinationFolderPath">The path that receives the moved folder.</param>
/// <remarks>
/// Every tracked descendant of the source folder is part of the operation: the move applies to the complete
/// folder on disk, so each descendant's identity path is rebased onto the destination, and its file stamp is validated
/// against the tracked stamp before the move starts. A descendant whose file changed since the store last observed
/// it stops the operation with <see cref="DocumentFolderRenameOutcome.ExternalFileConflict"/>. A tracked document
/// at or below the destination reports <see cref="DocumentFolderRenameOutcome.DestinationTracked"/>. A replacing rename
/// works as follows:
/// <list type="bullet">
/// <item>
/// <description>
/// It requires the source to be an existing folder,
/// and reports <see cref="DocumentFolderRenameOutcome.MoveFailed"/> otherwise, unless the source
/// folder does not exist and at least one tracked document is below it, none of which has a file:
/// the rename then retargets them without a move and replaces nothing, so anything at the destination
/// reports <see cref="DocumentFolderRenameOutcome.DestinationExists"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// It sets the destination folder aside, moves the source, and deletes the aside copy after the move succeeded,
/// clearing the read-only attributes below it first when they refuse the delete.
/// </description>
/// </item>
/// <item>
/// <description>
/// A copy that cannot be deleted stays beside the destination under a name
/// that starts with a dot, which hides it on Unix-like systems and not on Windows, the rename still succeeds,
/// and <see cref="DocumentFolderRenameResult.LeftoverPath"/> names the copy.
/// </description>
/// </item>
/// <item>
/// <description>
/// A failed move puts the destination back, so it survives. When that fails too, or the move leaves
/// its own state unknown, the outcome is <see cref="DocumentFolderRenameOutcome.MoveStateUnknown"/>, and the failure
/// names the path that holds the replaced folder.
/// </description>
/// </item>
/// <item>
/// <description>
/// A destination that contains the source or lies
/// inside it reports <see cref="DocumentFolderRenameOutcome.DestinationExists"/>, because replacing it would take
/// the source with it.
/// </description>
/// </item>
/// <item><description>A rename that only changes the case of the folder replaces nothing.</description></item>
/// </list>
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentFolderRenameRequest(string SourceFolderPath, string DestinationFolderPath)
{
	/// <summary>
	/// Whether a folder at the destination is replaced by the move, so the documents follow the folder onto a path
	/// that an overwrite replaces; defaults to <see langword="false"/>.
	/// </summary>
	public bool Overwrite { get; init; }
}

/// <summary>Describes the outcome of renaming a folder and its tracked documents.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentFolderRenameOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The folder rename landed and the tracked descendants were rebased onto the destination.</summary>
	Renamed = 1,

	/// <summary>
	/// The destination path is identical to the source path after normalization; a case-only difference
	/// is a real rename.
	/// </summary>
	Unchanged = 2,

	/// <summary>The source or destination path is blank or cannot be normalized.</summary>
	InvalidPath = 3,

	/// <summary>A file operation holds a document in the folder, so nothing moved.</summary>
	OperationInProgress = 4,

	/// <summary>A tracked descendant's file stamp changed before the folder move.</summary>
	ExternalFileConflict = 5,

	/// <summary>The destination is occupied, or it contains the source or lies inside it.</summary>
	DestinationExists = 6,

	/// <summary>
	/// A tracked document already uses a destination identity, or two moving documents would take the same one.
	/// </summary>
	DestinationTracked = 7,

	/// <summary>
	/// Another operation reserves one of the destination identity paths, an in-flight folder rename or recursive delete
	/// covers the destination, or a load or write is in flight below it.
	/// </summary>
	DestinationBusy = 8,

	/// <summary>The move did not complete because of an unexpected error.</summary>
	MoveFailed = 9,

	/// <summary>
	/// The move failed and its final state could not be established, or a replaced folder
	/// could not be put back; the tracked descendants keep their previous identities.
	/// </summary>
	MoveStateUnknown = 10,

	/// <summary>
	/// The rename was canceled before the folder moved: the caller canceled its token, or the coordinator of the views
	/// stopped while it acquired their delete leases.
	/// </summary>
	Canceled = 11,
}

/// <summary>Contains the outcome of renaming a folder and its tracked documents.</summary>
/// <param name="Outcome">The folder rename outcome.</param>
/// <param name="SourceFolderPath">The source folder path supplied with the request.</param>
/// <param name="DestinationFolderPath">The destination folder path supplied with the request.</param>
/// <param name="Snapshots">
/// The current snapshots of the affected tracked descendants; empty when the path is invalid.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <param name="LeftoverPath">
/// The path that still holds the replaced folder when a replacing rename took place but the delete
/// of the replaced copy failed; <see langword="null"/> when nothing was left behind.
/// </param>
public sealed record DocumentFolderRenameResult(
	DocumentFolderRenameOutcome Outcome,
	string SourceFolderPath,
	string DestinationFolderPath,
	IReadOnlyList<DocumentSnapshot> Snapshots,
	DocumentOperationFailure? Failure = null,
	string? LeftoverPath = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the folder was renamed (<see cref="DocumentFolderRenameOutcome.Renamed"/>) or
	/// already stood at the destination (<see cref="DocumentFolderRenameOutcome.Unchanged"/>).
	/// </summary>
	public bool Succeeded => Outcome is DocumentFolderRenameOutcome.Renamed or DocumentFolderRenameOutcome.Unchanged;
}
