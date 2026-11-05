using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that a document be reloaded from disk.</summary>
/// <param name="Identity">The document instance, id, and version expected by the caller.</param>
/// <param name="Encoding">
/// The encoding to decode the file's bytes with, or <see langword="null"/> to decode them with the candidates that the document currently has.
/// </param>
/// <remarks>
/// An <paramref name="Encoding"/>
/// re-reads a clean document whose file did not change, so a host can reopen a file with another encoding. A document with unsaved
/// changes is never re-read, so its reload with an <paramref name="Encoding"/> reports <see cref="DocumentReloadOutcome.UnsavedChanges"/>.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#encoding">document store guide</see> describes
/// how the encoding interacts with the byte-order mark and the candidates of the open.
/// </remarks>
public sealed record DocumentReloadRequest(DocumentRequestIdentity Identity, TextEncoding? Encoding = null);

/// <summary>Describes the outcome of reloading a document.</summary>
public enum DocumentReloadOutcome
{
	/// <summary>The logical content and persisted baseline were replaced with the current disk content.</summary>
	Reloaded,

	Unchanged,

	StaleDocument,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleDocumentInstance,

	DocumentNotFound,

	/// <summary>Another operation is in progress, including a delete in flight.</summary>
	OperationInProgress,

	/// <summary>The logical document is dirty and the disk changed since the store last observed it.</summary>
	ExternalFileConflict,

	/// <summary>The file could not be read or decoded; <see cref="DocumentReloadResult.Failure"/> says why.</summary>
	ReadFailed,

	Canceled,

	/// <summary>The logical document has unsaved changes and the request asked for an encoding, so the file was not re-read.</summary>
	UnsavedChanges,
}

/// <summary>Contains the outcome of reloading a document.</summary>
/// <param name="Outcome">The reload outcome.</param>
/// <param name="RequestedIdentity">The document instance, id, and version supplied with the request.</param>
/// <param name="Snapshot">The current tracked state; <see langword="null"/> only when the document was not found.</param>
/// <param name="ObservedOnDiskStamp">The stamp obtained during the operation, when available.</param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record DocumentReloadResult(
	DocumentReloadOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
);
