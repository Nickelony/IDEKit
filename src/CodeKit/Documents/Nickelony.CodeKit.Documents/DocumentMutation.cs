using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests replacement of the logical content and file format of a document.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="Content">The new logical content.</param>
/// <param name="FileFormat">The format associated with the new content.</param>
/// <remarks>
/// The request does not write to disk;
/// persistence is performed by <see cref="IDocumentStore.SaveAsync(DocumentSaveRequest, CancellationToken)"/>.
/// The supplied format is stored as-is: <see cref="TextFileFormat.LineTerminatorStyle"/> is never recomputed to match
/// the new content.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentReplaceRequest(DocumentRequestIdentity Identity, string Content, TextFileFormat FileFormat);

/// <summary>Requests that a document discard its unsaved logical changes.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <remarks>
/// The document is restored to its last saved content and format if it is dirty.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentDiscardRequest(DocumentRequestIdentity Identity);

/// <summary>Describes how a logical document mutation ended.</summary>
/// <remarks>
/// These outcomes describe logical mutations; none of them writes to disk.
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentMutationOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>
	/// The content or format differed, so the mutation changed the document and advanced its version.
	/// </summary>
	Changed = 1,

	/// <summary>The document already held the request's content and format, so nothing changed.</summary>
	Unchanged = 2,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 4,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 5,

	/// <summary>A file operation holds the document, so the mutation was refused.</summary>
	OperationInProgress = 6,

	/// <summary>
	/// The caller's token was canceled before the mutation reached the store, so the document did not change.
	/// </summary>
	/// <remarks>
	/// Only the asynchronous members of the view coordinator report it; the synchronous members of the store never do.
	/// </remarks>
	Canceled = 7,
}

/// <summary>Contains the outcome of a logical document mutation.</summary>
/// <param name="Outcome">The mutation outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">The current tracked state; <see langword="null"/> when the document was not found.</param>
public sealed record DocumentMutationResult(DocumentMutationOutcome Outcome, DocumentRequestIdentity RequestedIdentity, DocumentSnapshot? Snapshot)
{
	/// <summary>
	/// Whether the document holds the requested state,
	/// because the mutation changed it (<see cref="DocumentMutationOutcome.Changed"/>) or it already held
	/// it (<see cref="DocumentMutationOutcome.Unchanged"/>).
	/// </summary>
	public bool Applied => Outcome is DocumentMutationOutcome.Changed or DocumentMutationOutcome.Unchanged;
}
