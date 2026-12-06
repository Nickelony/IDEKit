using System.Diagnostics.CodeAnalysis;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that the store stop tracking a document.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <remarks>
/// The close drops the document and its text from memory and writes nothing to disk. The store closes
/// only a document without unsaved changes, so the caller saves or discards them first, unless the request sets
/// <see cref="DiscardUnsavedChanges"/>.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentCloseRequest(DocumentRequestIdentity Identity)
{
	/// <summary>
	/// Whether the close drops the unsaved changes of a dirty document, so a close without saving takes one call and
	/// no edit can land between a discard and the close; defaults to <see langword="false"/>.
	/// </summary>
	/// <remarks>
	/// The close still checks the identity of the request: an edit that landed after the caller read the snapshot
	/// advanced the version, and the close reports <see cref="DocumentCloseOutcome.StaleVersion"/> instead of dropping
	/// text that the caller never saw. A document that a file operation holds is not closed either. The default keeps
	/// the refusal with <see cref="DocumentCloseOutcome.UnsavedChanges"/>.
	/// </remarks>
	public bool DiscardUnsavedChanges { get; init; }
}

/// <summary>Describes how closing a document ended.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentCloseOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The store stopped tracking the document.</summary>
	Closed = 1,

	/// <summary>
	/// The document has unsaved changes and the request did not set
	/// <see cref="DocumentCloseRequest.DiscardUnsavedChanges"/>, so the store still tracks it.
	/// </summary>
	UnsavedChanges = 2,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 4,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 5,

	/// <summary>
	/// A file operation holds the document: a save, a reload, a rename, a save-as, a delete, or a folder operation
	/// that covers it.
	/// </summary>
	OperationInProgress = 6,

	/// <summary>
	/// The caller's token was canceled before the close reached the store, so the document stays tracked.
	/// </summary>
	/// <remarks>
	/// Only the asynchronous member of the view coordinator reports it; the synchronous member of the store never does.
	/// </remarks>
	Canceled = 7,
}

/// <summary>Contains the outcome of closing a document.</summary>
/// <param name="Outcome">The close outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">
/// The current tracked state; for a closed document, the state immediately before removal.
/// <see langword="null"/> when the document was not found.
/// </param>
public sealed record DocumentCloseResult(DocumentCloseOutcome Outcome, DocumentRequestIdentity RequestedIdentity, DocumentSnapshot? Snapshot)
{
	/// <summary>
	/// Whether the operation succeeded: the store stopped
	/// tracking the document (<see cref="DocumentCloseOutcome.Closed"/>), and the snapshot holds the state immediately
	/// before the removal.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome == DocumentCloseOutcome.Closed;
}
