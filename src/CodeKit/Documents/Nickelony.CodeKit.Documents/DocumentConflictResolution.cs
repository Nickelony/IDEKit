using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Selects the source of truth when logical content conflicts with disk content.</summary>
/// <remarks>
/// The default value, <see cref="Unknown"/>, is no choice, so a request built without a mode never discards unsaved text.
/// The store rejects it with an <see cref="ArgumentOutOfRangeException"/>, as it rejects any undefined value.
/// The set is closed because a conflict has two sides, the text on disk and the logical text.
/// </remarks>
public enum DocumentConflictResolutionMode
{
	/// <summary>No mode was chosen; the store rejects it.</summary>
	Unknown = 0,

	/// <summary>Resolve with the content currently on disk.</summary>
	ResolveWithDisk = 1,

	/// <summary>Resolve by keeping the logical document content and writing it to disk.</summary>
	ResolveWithLogical = 2,
}

/// <summary>Requests resolution of an external document conflict.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="ObservedOnDiskStamp">
/// The disk stamp that caused the conflict; it is revalidated before the resolution is applied.
/// </param>
/// <param name="Mode">The source of truth to use when resolving the conflict.</param>
/// <remarks>
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentConflictResolutionRequest(
	DocumentRequestIdentity Identity,
	FileStamp ObservedOnDiskStamp,
	DocumentConflictResolutionMode Mode
);

/// <summary>Describes the outcome of resolving an external document conflict.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentConflictResolutionOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The conflict was resolved with disk content.</summary>
	ResolvedWithDisk = 1,

	/// <summary>The conflict was resolved with logical content.</summary>
	ResolvedWithLogical = 2,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 4,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 5,

	/// <summary>A delete or another disk operation holds the document.</summary>
	OperationInProgress = 6,

	/// <summary>The disk state changed again while the conflict was being resolved.</summary>
	ExternalFileConflict = 7,

	/// <summary>The read did not complete because of an unexpected error.</summary>
	ReadFailed = 8,

	/// <summary>The write did not complete because of an unexpected error.</summary>
	WriteFailed = 9,

	/// <summary>The write may have completed, and its final state is unknown.</summary>
	ReplacementStateUnknown = 10,

	/// <summary>The resolution was canceled before it completed.</summary>
	Canceled = 11,

	/// <summary>
	/// The document has no file, as an untitled document has none, so it has no conflict with the disk to resolve.
	/// </summary>
	NotOnDisk = 12,
}

/// <summary>Contains the outcome of resolving an external document conflict.</summary>
/// <param name="Outcome">The resolution outcome.</param>
/// <param name="Mode">The source of truth carried by the request.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">The current tracked state; <see langword="null"/> when the document was not found.</param>
/// <param name="ObservedOnDiskStamp">
/// The stamp that closes the resolution:
/// the adopted disk stamp after <see cref="DocumentConflictResolutionMode.ResolveWithDisk"/>
/// (<see cref="FileStamp.Missing"/> for a missing file),
/// the resulting stamp after <see cref="DocumentConflictResolutionMode.ResolveWithLogical"/>, or the stamp observed
/// when a conflict or failure was detected.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
/// <remarks>
/// <see cref="DocumentConflictResolutionOutcome.ResolvedWithLogical"/> saves the logical snapshot;
/// <see cref="DocumentConflictResolutionOutcome.ResolvedWithDisk"/> replaces it with freshly read disk content.
/// A later logical edit can leave the returned snapshot dirty even when the resolution succeeded.
/// </remarks>
public sealed record DocumentConflictResolutionResult(
	DocumentConflictResolutionOutcome Outcome,
	DocumentConflictResolutionMode Mode,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// Whether the operation succeeded:
	/// the conflict was resolved with the disk text (<see cref="DocumentConflictResolutionOutcome.ResolvedWithDisk"/>)
	/// or with the logical text (<see cref="DocumentConflictResolutionOutcome.ResolvedWithLogical"/>), and the snapshot
	/// is set.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded =>
		Outcome is DocumentConflictResolutionOutcome.ResolvedWithDisk or DocumentConflictResolutionOutcome.ResolvedWithLogical;
}
