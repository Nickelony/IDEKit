using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests deletion of a folder and the tracked documents it contains.</summary>
/// <remarks>
/// The folder operation itself can remove untracked files as part of the recursive delete. Every tracked descendant
/// of the folder is part of the operation: each descendant's file stamp is validated against the stamp
/// the store currently tracks, and a descendant whose file changed since the store last observed it stops
/// the operation with <see cref="DocumentFolderDeleteOutcome.ExternalFileConflict"/>. Deletion follows the policy
/// on <see cref="IDocumentFileSystem.DeleteAsync"/>.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentFolderDeleteRequest(string FolderPath)
{
	/// <summary>
	/// The tracked documents below the folder that the caller agreed to delete, each with its version, or
	/// <see langword="null"/> to delete whatever the store tracks there; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// With a list, a tracked document below the folder that is not in it or has another version stops the delete with
	/// <see cref="DocumentFolderDeleteOutcome.StaleVersion"/>, so a text that arrived after the caller decided is not lost.
	/// A document of the list that is no longer tracked below the folder does not matter.
	/// </remarks>
	public IReadOnlyList<DocumentRequestIdentity>? ExpectedDocuments { get; init; }

	/// <summary>
	/// A check that runs once every document below the folder is held and directly before the delete, or
	/// <see langword="null"/> for none; defaults to <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The store knows nothing of the files that no document tracks, and the delete can wait for a view or a document. A
	/// caller that agreed to lose certain files compares them here. When the check answers <see langword="false"/>, nothing
	/// is deleted and the outcome is <see cref="DocumentFolderDeleteOutcome.ExternalFileConflict"/>. An exception that it
	/// throws ends the delete as <see cref="DocumentFolderDeleteOutcome.DeleteFailed"/>.
	/// </para>
	/// <para>
	/// It runs on a pool thread, or on the calling thread when nothing before it yielded, and calls no member of the store
	/// that changes a document below the folder, because that call would find the document held.
	/// </para>
	/// </remarks>
	public Func<CancellationToken, Task<bool>>? CheckPreconditionAsync { get; init; }
}

/// <summary>Describes the outcome of deleting a folder and its tracked documents.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentFolderDeleteOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The folder was recursively deleted and the tracked descendants were removed.</summary>
	Deleted = 1,

	/// <summary>The folder path is blank or cannot be normalized.</summary>
	InvalidPath = 2,

	/// <summary>A document under the folder is held by another operation, so nothing was deleted.</summary>
	OperationInProgress = 3,

	/// <summary>
	/// A tracked descendant's file stamp changed before the folder deletion, or
	/// <see cref="DocumentFolderDeleteRequest.CheckPreconditionAsync"/> declined it. Nothing was deleted.
	/// </summary>
	ExternalFileConflict = 4,

	/// <summary>The delete did not complete because of an unexpected error.</summary>
	DeleteFailed = 5,

	/// <summary>
	/// The delete was canceled, so the folder was not deleted: the caller canceled its token, or the coordinator of the
	/// views stopped while it acquired their delete leases.
	/// </summary>
	Canceled = 6,

	/// <summary>
	/// A tracked document below the folder is not among the <see cref="DocumentFolderDeleteRequest.ExpectedDocuments"/>
	/// with its present version, so nothing was deleted.
	/// </summary>
	StaleVersion = 7,
}

/// <summary>Contains the outcome of deleting a folder and its tracked documents.</summary>
/// <param name="Outcome">The folder delete outcome.</param>
/// <param name="FolderPath">The folder path supplied with the request.</param>
/// <param name="Snapshots">
/// The current snapshots of the affected tracked descendants; for a successful delete, built from the state immediately
/// before removal from tracking; empty when the path is invalid.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record DocumentFolderDeleteResult(
	DocumentFolderDeleteOutcome Outcome,
	string FolderPath,
	IReadOnlyList<DocumentSnapshot> Snapshots,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the folder was deleted (<see cref="DocumentFolderDeleteOutcome.Deleted"/>).
	/// </summary>
	public bool Succeeded => Outcome == DocumentFolderDeleteOutcome.Deleted;
}
