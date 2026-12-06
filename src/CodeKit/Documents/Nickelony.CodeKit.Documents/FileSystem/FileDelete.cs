using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Describes the outcome of deleting a file or folder.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum FileDeleteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The file or folder is absent after the delete operation.</summary>
	Deleted = 1,

	/// <summary>The expected stamp did not match for a delete operation that validates a stamp.</summary>
	ExternalFileConflict = 2,

	/// <summary>The delete did not complete because of an unexpected error.</summary>
	DeleteFailed = 3,

	/// <summary>The token was canceled before the delete changed the file.</summary>
	Canceled = 4,
}

/// <summary>Contains the outcome of deleting a file or folder.</summary>
/// <param name="Outcome">The delete outcome.</param>
/// <param name="ObservedOnDiskStamp">
/// The stamp observed when a conflict or failure was detected, when available.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record FileDeleteResult(FileDeleteOutcome Outcome, FileStamp? ObservedOnDiskStamp = null, DocumentOperationFailure? Failure = null);
