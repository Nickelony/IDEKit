using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Describes the outcome of moving a file or folder after validating the source when applicable.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum FileMoveOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The file or folder is at the destination, and the source path does not hold it.</summary>
	Moved = 1,

	/// <summary>A file or folder occupies the destination, so the source was not moved.</summary>
	DestinationExists = 2,

	/// <summary>The source stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 3,

	/// <summary>The move did not complete because of an unexpected error.</summary>
	MoveFailed = 4,

	/// <summary>
	/// The move failed and its final state could not be established; for example, a case-only move whose rollback move
	/// also failed.
	/// </summary>
	MoveStateUnknown = 5,

	/// <summary>The token was canceled before the move changed the file or folder.</summary>
	Canceled = 6,
}

/// <summary>Contains the outcome of moving a file or folder.</summary>
/// <param name="Outcome">The move outcome.</param>
/// <param name="ObservedOnDiskStamp">
/// The source stamp observed when a conflict was detected, or the resulting destination stamp after a successful move,
/// when available.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record FileMoveResult(FileMoveOutcome Outcome, FileStamp? ObservedOnDiskStamp = null, DocumentOperationFailure? Failure = null);
