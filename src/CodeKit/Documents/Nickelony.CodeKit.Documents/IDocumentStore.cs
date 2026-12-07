using Nickelony.CodeKit.Documents.FileSystem;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents;

/// <summary>Owns logical documents and their persisted file-system state.</summary>
/// <remarks>
/// Requests use a <see cref="DocumentUri"/>, a <see cref="DocumentKey"/>, and an expected
/// <c>Version</c> for optimistic concurrency, so an operation reports an expected-state failure instead of applying
/// to a different document state. A started operation reports its <c>Canceled</c> outcome when the store is disposed;
/// only a member invoked after disposal throws <see cref="ObjectDisposedException"/>.
/// A host consumes this interface, and <see cref="DocumentStore"/> is its one implementation. Members added after 1.0
/// arrive as default interface members, so a test fake or a decorator keeps compiling.
/// </remarks>
public interface IDocumentStore : IAsyncDisposable, IDocumentReader
{
	/// <summary>
	/// Opens a document and loads its content from disk, or creates an empty logical document for a missing path.
	/// </summary>
	/// <param name="filePath">
	/// The path to open; a <see langword="null"/>, blank, or unnormalizable path
	/// reports <see cref="DocumentOpenOutcome.InvalidPath"/>.
	/// </param>
	/// <param name="options">
	/// The encoding and new-file format defaults for the load,
	/// or <see langword="null"/> for <see cref="DocumentStoreOptions.OpenDefaults"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	/// <returns>
	/// The open outcome with a snapshot for a successful or already-open document, or a failure outcome
	/// without a snapshot.
	/// </returns>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The path becomes the <c>file</c> <see cref="DocumentUri"/>
	/// of the document while the supplied path is retained as <see cref="DocumentSnapshot.DisplayName"/>,
	/// and only a fully qualified path is accepted: a relative path would bind
	/// document identity to the process current directory. The open waits for any in-flight operation that covers
	/// the path - a delete, a folder rename or recursive delete, a destination reservation, or an earlier open -
	/// and then re-evaluates it. A missing path uses <see cref="DocumentOpenOptions.NewFileFormat"/>,
	/// a folder is rejected with <see cref="DocumentOpenOutcome.IsDirectory"/>, and a started call that observes
	/// the store's disposal reports <see cref="DocumentOpenOutcome.Canceled"/>.
	/// </remarks>
	Task<DocumentOpenResult> OpenAsync(string? filePath, DocumentOpenOptions? options = null, CancellationToken cancellationToken = default);

	/// <summary>Creates a document that has no file and tracks it under the lowest free untitled name.</summary>
	/// <param name="initialText">
	/// The text the document starts with, which is also its saved text, so the document starts clean.
	/// </param>
	/// <param name="options">
	/// The new-file format and encoding
	/// candidates of the document, or <see langword="null"/> for <see cref="DocumentStoreOptions.OpenDefaults"/>.
	/// <see cref="DocumentOpenOptions.CreateIfMissing"/> has no effect.
	/// </param>
	/// <returns>
	/// The <see cref="DocumentOpenOutcome.Opened"/> outcome with the snapshot of the new document: it returns
	/// <see cref="DocumentOpenOutcome.Opened"/> today, so <see cref="DocumentOpenResult.Succeeded"/> is
	/// <see langword="true"/> and the snapshot is set.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="initialText"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The document is named <c>untitled:Untitled-1</c>, <c>untitled:Untitled-2</c> and so on, and takes the lowest
	/// number that no tracked document holds, so a document that was saved or closed frees
	/// its number for the next untitled document. A host's state keyed by the <c>untitled</c> URI outlives its document
	/// unless the host drops it when the document leaves the store, and the <see cref="DocumentKey"/> tells
	/// two documents of one URI apart. The snapshot carries the name as its <see cref="DocumentSnapshot.DisplayName"/>
	/// and the missing stamp, and an operation that needs a file reports its <c>NotOnDisk</c> outcome.
	/// A <see cref="SaveAsAsync"/> to a path gives the document its file and keeps its <see cref="DocumentKey"/>. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#untitled-documents">document store guide</see>
	/// describes the operations of an untitled document.
	/// </remarks>
	DocumentOpenResult CreateUntitled(string initialText = "", DocumentOpenOptions? options = null);

	/// <summary>Conditionally saves a tracked document's captured logical content and format to disk.</summary>
	/// <param name="request">The save request.</param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>The save outcome with the current snapshot when the document is still tracked.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, or it names no document URI.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The expected on-disk stamp is the caller's precondition, validated against the conditional
	/// replacement's own capture of the destination so the file is read once; a request rejected by the document, key,
	/// or version check returns before any file access. A clean existing document saves as a no-op
	/// without touching disk, validating the expected stamp against the tracked stamp instead. A later logical
	/// edit made while the save runs stays dirty in the returned snapshot, while the captured version becomes
	/// the saved text.
	/// </remarks>
	Task<DocumentSaveResult> SaveAsync(DocumentSaveRequest request, CancellationToken cancellationToken = default);

	/// <summary>Reloads a tracked document from disk, preserving unsaved logical content.</summary>
	/// <param name="request">The reload request.</param>
	/// <param name="cancellationToken">A token that can cancel the reload.</param>
	/// <returns>The reload outcome with the current snapshot when the document is still tracked.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, or it names no document URI.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// <para>
	/// A dirty document is never overwritten. The reload reports
	/// <see cref="DocumentReloadOutcome.ExternalFileConflict"/> when the disk stamp differs from the tracked
	/// stamp and <see cref="DocumentReloadOutcome.Unchanged"/> when it matches, and a request that asks for an encoding
	/// reports <see cref="DocumentReloadOutcome.UnsavedChanges"/> instead.
	/// </para>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A clean document adopts a changed stamp as <see cref="DocumentReloadOutcome.Reloaded"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A clean document whose file is missing keeps its text, records the missing stamp,
	/// and reports <see cref="DocumentReloadOutcome.FileMissing"/>.
	/// </description>
	/// </item>
	/// <item><description>A folder fails with <see cref="DocumentReloadOutcome.ReadFailed"/>.</description></item>
	/// <item>
	/// <description>
	/// Bytes that no candidate encoding decodes fail with <see cref="DocumentReloadOutcome.ReadFailed"/>
	/// and the <c>InvalidEncoding</c> failure code, and an encoding the process cannot resolve fails
	/// with the <c>EncodingUnavailable</c> failure code. Either leaves the document as it was.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A plain reload of a file whose stamp the store tracks reports <see cref="DocumentReloadOutcome.Unchanged"/>
	/// without decoding.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// A reload and every other file
	/// operation on the document, a delete included, exclude one another, so the one that arrives second
	/// reports <see cref="DocumentReloadOutcome.OperationInProgress"/>.
	/// </para>
	/// </remarks>
	Task<DocumentReloadResult> ReloadAsync(DocumentReloadRequest request, CancellationToken cancellationToken = default);

	/// <summary>Resolves an external file conflict by choosing disk content or logical content.</summary>
	/// <param name="request">The conflict-resolution request.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>The resolution outcome with the current snapshot when the document is still tracked.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, or it names no document URI.
	/// </exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The request's conflict resolution choice is <see cref="DocumentConflictResolutionMode.Unknown"/> or not a defined value.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// <see cref="DocumentConflictResolutionMode.ResolveWithLogical"/> writes
	/// the logical snapshot; <see cref="DocumentConflictResolutionMode.ResolveWithDisk"/> reads and adopts
	/// the disk content. The supplied stamp is revalidated first,
	/// so a disk that changed again reports <see cref="DocumentConflictResolutionOutcome.ExternalFileConflict"/>
	/// instead of overwriting or adopting newer state. A missing file resolves as empty content
	/// under <see cref="DocumentConflictResolutionMode.ResolveWithDisk"/> and is created from the logical content
	/// under <see cref="DocumentConflictResolutionMode.ResolveWithLogical"/>.
	/// </remarks>
	Task<DocumentConflictResolutionResult> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Replaces the logical content and format of a tracked document without writing to disk.</summary>
	/// <returns>
	/// The mutation outcome; a request that matches the tracked content and format
	/// reports <see cref="DocumentMutationOutcome.Unchanged"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/>, its document URI,
	/// or <see cref="DocumentReplaceRequest.Content"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// The request's file format asks for a byte-order mark that its encoding has none of.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The request is accepted only when its identity matches the current snapshot and no delete operation is active;
	/// a replacement cannot interleave with a delete. A replacement does not take the per-document disk gate,
	/// so it can interleave with an in-flight save, reload, rename, or save-as by design: the disk operation
	/// completes against its captured snapshot, and a later logical edit remains dirty against the installed saved
	/// text.
	/// </remarks>
	DocumentMutationResult Replace(DocumentReplaceRequest request);

	/// <summary>Discards unsaved logical content and format changes by restoring the saved text.</summary>
	/// <returns>
	/// The mutation outcome; a clean document reports <see cref="DocumentMutationOutcome.Unchanged"/>.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, or it names no document URI.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// This is a synchronous logical mutation; it does not write to disk. A discard does not race a disk operation:
	/// it reports <see cref="DocumentMutationOutcome.OperationInProgress"/> while another operation holds
	/// the document's disk gate, and while a delete is active.
	/// </remarks>
	DocumentMutationResult Discard(DocumentDiscardRequest request);

	/// <summary>
	/// Stops tracking a document that has no unsaved changes, or whose request sets
	/// <see cref="DocumentCloseRequest.DiscardUnsavedChanges"/>, and drops its text from memory.
	/// </summary>
	/// <returns>
	/// The close outcome; a closed document's result carries the snapshot captured before the removal.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, or it names no document URI.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// A document with unsaved changes stays tracked and reports <see cref="DocumentCloseOutcome.UnsavedChanges"/>,
	/// so the caller saves or discards first, unless the request sets
	/// <see cref="DocumentCloseRequest.DiscardUnsavedChanges"/>, which drops them in the same step. A document that a
	/// file operation holds reports <see cref="DocumentCloseOutcome.OperationInProgress"/>. The store does not know the
	/// views of a document, so a host that attaches views through a view coordinator closes through the coordinator.
	/// The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#close">document store guide</see>
	/// describes the close and what follows it.
	/// </remarks>
	DocumentCloseResult Close(DocumentCloseRequest request);

	/// <summary>Renames a tracked document: moves its file to a new path and updates its document URI.</summary>
	/// <param name="request">The rename request; its destination path becomes the document URI.</param>
	/// <param name="cancellationToken">A token that can cancel the rename.</param>
	/// <returns>The rename outcome with the current snapshot when the document is still tracked.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, it names no document URI, or its
	/// <see cref="DocumentRenameRequest.DestinationPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The logical document key is preserved; attached-view synchronization belongs to the view layer above the store.
	/// A rename whose expected source stamp is missing retargets the document identity without a file-system
	/// move and keeps the missing stamp, so a not-yet-written document can be renamed and later saved at the new path.
	/// In that case, the source is re-checked first, and a file or folder that appeared since the caller's snapshot
	/// reports <see cref="DocumentRenameOutcome.ExternalFileConflict"/>.
	/// </remarks>
	Task<DocumentRenameResult> RenameAsync(DocumentRenameRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Writes a tracked document at a destination path and retargets the tracked document to that path.
	/// </summary>
	/// <param name="request">The save-as request; its destination path becomes the document URI.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>The save-as outcome with the current snapshot when the document is still tracked.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, it names no document URI, or its
	/// <see cref="DocumentSaveAsRequest.DestinationPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// The original file is not deleted. A destination that resolves to the document's
	/// own file is saved in place and reports <see cref="DocumentSaveAsOutcome.SavedAs"/>. The logical document
	/// key is preserved, also when the document was untitled, where the document URI changes from the untitled URI
	/// to the <c>file</c> URI. A save-as that meets several failures reports the first of these: a source whose stamp
	/// differs from the request's (<see cref="DocumentSaveAsOutcome.ExternalFileConflict"/>), a second path
	/// that already exists (<see cref="DocumentSaveAsOutcome.DestinationExists"/>), and content that the target
	/// encoding cannot hold (<see cref="DocumentSaveAsOutcome.WriteFailed"/> with the <c>InvalidEncoding</c>
	/// failure code).
	/// </remarks>
	Task<DocumentSaveAsResult> SaveAsAsync(DocumentSaveAsRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Deletes a tracked document's file and removes the document from the store after a successful delete.
	/// </summary>
	/// <param name="request">The delete request.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>The delete outcome; a successful result carries the snapshot captured before removal.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> is <see langword="null"/>, or it names no document URI.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// Deletion uses the file system supplied to the store, so it follows the policy
	/// on <see cref="IDocumentFileSystem.DeleteAsync"/>.
	/// </remarks>
	Task<DocumentDeleteResult> DeleteAsync(DocumentDeleteRequest request, CancellationToken cancellationToken = default);

	/// <summary>
	/// Renames a folder: moves it and updates the document identities of the tracked documents below it.
	/// </summary>
	/// <param name="request">The folder-rename request.</param>
	/// <param name="cancellationToken">A token that can cancel the rename.</param>
	/// <returns>The rename outcome with the current snapshots of the tracked descendants.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/>, its <see cref="DocumentFolderRenameRequest.SourceFolderPath"/> or its
	/// <see cref="DocumentFolderRenameRequest.DestinationFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// Every tracked
	/// descendant is validated against the tracked stamp before the move and rebased onto the destination afterwards.
	/// When the source folder does not exist and at least one tracked descendant is below it, none of which has a file,
	/// the documents are retargeted without a move, as a file rename of a document that has no file
	/// is, and anything at the destination reports <see cref="DocumentFolderRenameOutcome.DestinationExists"/>.
	/// While the move runs, the source and destination subtrees are reserved,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#folder-operations">document store guide</see>
	/// describes.
	/// </remarks>
	Task<DocumentFolderRenameResult> RenameFolderAsync(DocumentFolderRenameRequest request, CancellationToken cancellationToken = default);

	/// <summary>Recursively deletes a folder and removes the tracked documents below it after success.</summary>
	/// <param name="request">The folder-delete request.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>The delete outcome with the snapshots of the removed tracked descendants.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its <see cref="DocumentFolderDeleteRequest.FolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The store has been disposed.</exception>
	/// <remarks>
	/// Every tracked
	/// descendant is validated before deletion and removed from tracking after success. Deletion uses the supplied
	/// file system (see <see cref="IDocumentFileSystem"/>). While the delete runs, the folder subtree is reserved,
	/// as the
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentStoreGuide.md#folder-operations">document store guide</see>
	/// describes.
	/// </remarks>
	Task<DocumentFolderDeleteResult> DeleteFolderAsync(DocumentFolderDeleteRequest request, CancellationToken cancellationToken = default);
}
