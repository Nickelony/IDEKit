using Nickelony.CodeKit.Documents.Failures;

namespace Nickelony.CodeKit.Documents.FileSystem;

/// <summary>Describes the outcome of conditionally replacing a destination file.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum FileWriteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The destination was replaced after its stamp matched the expected stamp.</summary>
	Replaced = 1,

	/// <summary>The destination stamp did not match the expected stamp.</summary>
	ExternalFileConflict = 2,

	/// <summary>
	/// A folder occupies the destination path where the replacement expected no file, so the temporary file
	/// cannot be moved onto it.
	/// </summary>
	DestinationExists = 3,

	/// <summary>The replacement may have occurred, but its final state could not be determined.</summary>
	ReplacementStateUnknown = 4,

	/// <summary>The replacement did not complete because of an unexpected error.</summary>
	WriteFailed = 5,

	/// <summary>The replacement was canceled before the destination was touched.</summary>
	Canceled = 6,
}

/// <summary>Contains the outcome of replacing a destination file.</summary>
/// <param name="Outcome">The replacement outcome.</param>
/// <param name="ObservedOnDiskStamp">
/// The stamp observed during conflict detection or after replacement, when available.
/// </param>
/// <param name="Failure">Explains a failed or indeterminate operation, when one occurred.</param>
public sealed record FileWriteResult(
	FileWriteOutcome Outcome,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
);
