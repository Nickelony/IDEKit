using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents;

/// <summary>Requests that a document be reloaded from disk.</summary>
/// <param name="Identity">The document instance, URI, and version expected by the caller.</param>
/// <param name="Encoding">
/// The encoding to decode the file's bytes with, or <see langword="null"/> to decode them with the candidates
/// that the document currently has.
/// </param>
/// <remarks>
/// An <paramref name="Encoding"/> re-reads a clean document whose file
/// did not change, so a host can reopen a file with another encoding. A document with unsaved changes is never re-read,
/// so its reload with an <paramref name="Encoding"/> reports <see cref="DocumentReloadOutcome.UnsavedChanges"/>. The
/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreFileSystemGuide.md#encoding">document store file systems guide</see>
/// describes how the encoding interacts with the byte-order mark and the candidates of the open.
/// A later member arrives as an optional init-only property beside the positional ones, so positional
/// construction and deconstruction keep compiling.
/// </remarks>
public sealed record DocumentReloadRequest(DocumentRequestIdentity Identity, TextEncoding? Encoding = null);

/// <summary>Describes the outcome of reloading a document.</summary>
/// <remarks>
/// The set can grow in a minor release, so a host that switches over it keeps a default branch,
/// and a member it does not know counts as not done.
/// </remarks>
public enum DocumentReloadOutcome
{
	/// <summary>No outcome was recorded; no operation returns it.</summary>
	Unknown = 0,

	/// <summary>The logical content and saved text were replaced with the current disk content.</summary>
	Reloaded = 1,

	/// <summary>
	/// The file matches the tracked stamp, or the requested encoding decodes the same text, so nothing was adopted.
	/// </summary>
	Unchanged = 2,

	/// <summary>The tracked document's version differs from the request's version.</summary>
	StaleVersion = 3,

	/// <summary>The tracked document instance does not match the request's document key.</summary>
	StaleInstance = 4,

	/// <summary>No document is tracked at the request's URI.</summary>
	DocumentNotFound = 5,

	/// <summary>Another operation is in progress, including a delete in flight.</summary>
	OperationInProgress = 6,

	/// <summary>The document has unsaved changes and the disk changed since the store last observed it.</summary>
	ExternalFileConflict = 7,

	/// <summary>The file could not be read or decoded; <see cref="DocumentReloadResult.Failure"/> says why.</summary>
	ReadFailed = 8,

	/// <summary>The reload was canceled before the document changed.</summary>
	Canceled = 9,

	/// <summary>
	/// The logical document has unsaved changes and the request asked for an encoding, so the file was not re-read.
	/// </summary>
	UnsavedChanges = 10,

	/// <summary>The document has no file, as an untitled document has none, so there is nothing to read.</summary>
	NotOnDisk = 11,

	/// <summary>
	/// The file of the clean document is gone, so the reload kept its text and recorded the missing file.
	/// </summary>
	/// <remarks>
	/// A later save writes the file again. A document with unsaved changes never reports it: such a reload
	/// reports <see cref="ExternalFileConflict"/> or <see cref="Unchanged"/> by the same stamp comparison
	/// as any other dirty reload.
	/// </remarks>
	FileMissing = 12,

	/// <summary>
	/// A view of the document holds edits it could not publish or a conflict, so the reload did not reach the store.
	/// </summary>
	/// <remarks>
	/// The store never returns it; the reload hooks of <c>Nickelony.CodeKit.Documents.Views</c> do, and the document is as it was.
	/// </remarks>
	BlockedByViews = 13,
}

/// <summary>Contains the outcome of reloading a document.</summary>
/// <param name="Outcome">The reload outcome.</param>
/// <param name="RequestedIdentity">The document instance, URI, and version supplied with the request.</param>
/// <param name="Snapshot">
/// The current tracked state; <see langword="null"/> only when the document was not found.
/// </param>
/// <param name="ObservedOnDiskStamp">
/// The stamp that the reload observed; <see langword="null"/> when it observed none.
/// </param>
/// <param name="Failure">Explains a failed operation, when one occurred.</param>
public sealed record DocumentReloadResult(
	DocumentReloadOutcome Outcome,
	DocumentRequestIdentity RequestedIdentity,
	DocumentSnapshot? Snapshot,
	FileStamp? ObservedOnDiskStamp = null,
	DocumentOperationFailure? Failure = null
)
{
	/// <summary>
	/// Whether the operation succeeded: the document follows the file: it was reloaded (<see cref="DocumentReloadOutcome.Reloaded"/>) or already matched it (<see cref="DocumentReloadOutcome.Unchanged"/>), and the snapshot is set. <see cref="DocumentReloadOutcome.FileMissing"/> is no success, though a reload pass does not report it as a failure.
	/// </summary>
	[MemberNotNullWhen(true, nameof(Snapshot))]
	public bool Succeeded => Outcome is DocumentReloadOutcome.Reloaded or DocumentReloadOutcome.Unchanged;
}
