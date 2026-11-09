using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests replacement of the logical content and file format of a document.</summary>
/// <param name="Identity">The document instance, id, and version expected by the caller.</param>
/// <param name="Content">The new logical content.</param>
/// <param name="FileFormat">The format associated with the new content.</param>
/// <remarks>
/// The request does not write to disk;
/// persistence is performed by <see cref="IDocumentStore.CommitAsync(DocumentCommitRequest, CancellationToken)"/>. The supplied format
/// is stored as-is: <see cref="TextFileFormat.LineTerminatorStyle"/> is never recomputed to match the new content.
/// </remarks>
public sealed record DocumentReplaceRequest(DocumentRequestIdentity Identity, string Content, TextFileFormat FileFormat);

/// <summary>Requests that a document discard its unsaved logical changes.</summary>
/// <param name="Identity">The document instance, id, and version expected by the caller.</param>
/// <remarks>
/// The document is restored to its last persisted content and format if it is dirty.
/// </remarks>
public sealed record DocumentDiscardRequest(DocumentRequestIdentity Identity);

/// <summary>Describes how a logical document mutation ended.</summary>
/// <remarks>
/// These outcomes describe logical mutations; none of them writes to disk.
/// </remarks>
public enum DocumentMutationOutcome
{
	/// <summary>No outcome was recorded; a default-constructed result does not describe a completed operation.</summary>
	Unknown = 0,

	Changed = 1,

	NoChange = 2,

	StaleDocument = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleDocumentInstance = 4,

	DocumentNotFound = 5,

	OperationInProgress = 6,

	/// <summary>The caller's token was canceled before the mutation reached the store, so the document did not change.</summary>
	/// <remarks>
	/// Only the asynchronous members of the view coordinator report it; the synchronous members of the store never do.
	/// </remarks>
	Canceled = 7,
}

/// <summary>Contains the outcome of a logical document mutation.</summary>
/// <param name="Outcome">The mutation outcome.</param>
/// <param name="RequestedIdentity">The document instance, id, and version supplied with the request.</param>
/// <param name="Snapshot">The current tracked state; <see langword="null"/> when the document was not found.</param>
public sealed record DocumentMutationResult(DocumentMutationOutcome Outcome, DocumentRequestIdentity RequestedIdentity, DocumentSnapshot? Snapshot)
{
	/// <summary>
	/// Indicates whether the document holds the requested state, because the mutation changed it (<see cref="DocumentMutationOutcome.Changed"/>)
	/// or it already held it (<see cref="DocumentMutationOutcome.NoChange"/>).
	/// </summary>
	public bool Applied => Outcome is DocumentMutationOutcome.Changed or DocumentMutationOutcome.NoChange;
}
