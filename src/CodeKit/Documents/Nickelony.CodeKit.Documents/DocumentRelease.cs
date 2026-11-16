namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that the store stop tracking a document.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <remarks>
/// The release drops the document and its text from memory and writes nothing to disk. The store releases
/// only a document without unsaved changes, so the caller commits or discards them first.
/// </remarks>
public sealed record DocumentReleaseRequest(DocumentRequestIdentity Identity);

/// <summary>Describes how releasing a document ended.</summary>
public enum DocumentReleaseOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The store stopped tracking the document.</summary>
	Released = 1,

	/// <summary>The document has unsaved changes, so the store still tracks it.</summary>
	UnsavedChanges = 2,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleDocument = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleDocumentInstance = 4,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 5,

	/// <summary>
	/// A file operation holds the document: a commit, a reload, a rename, a save-as, a delete, or a folder operation
	/// that covers it.
	/// </summary>
	OperationInProgress = 6,

	/// <summary>
	/// The caller's token was canceled before the release reached the store, so the document stays tracked.
	/// </summary>
	/// <remarks>
	/// Only the asynchronous member of the view coordinator reports it; the synchronous member of the store never does.
	/// </remarks>
	Canceled = 7,
}

/// <summary>Contains the outcome of releasing a document.</summary>
/// <param name="Outcome">The release outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">
/// The current tracked state; for a released document, the state immediately before removal.
/// <see langword="null"/> when the document was not found.
/// </param>
public sealed record DocumentReleaseResult(DocumentReleaseOutcome Outcome, DocumentRequestIdentity RequestedIdentity, DocumentSnapshot? Snapshot);
