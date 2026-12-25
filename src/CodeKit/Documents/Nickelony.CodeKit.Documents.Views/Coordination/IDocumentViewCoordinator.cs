using Nickelony.CodeKit.Documents;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Coordinates the document store with registered views.</summary>
/// <remarks>
/// Operations that coordinate views report the document store's result and the view-synchronization result separately:
/// the store result describes the document, and <see cref="DocumentViewSynchronizationResult"/> reports
/// whether attached views blocked the operation or stayed unsynchronized.
/// The <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md">document views guide</see>
/// owns the result shape and the blocking rule of each operation.
/// Members added after 1.0 arrive as default interface members, so an implementation keeps compiling.
/// </remarks>
public interface IDocumentViewCoordinator : IAsyncDisposable
{
	/// <summary>Opens a document through the document store without attaching a view.</summary>
	/// <param name="filePath">
	/// The path to open; a <see langword="null"/>, blank, or unnormalizable path
	/// reports <see cref="DocumentViewCoordinatorOpenOutcome.InvalidPath"/>.
	/// </param>
	/// <param name="options">
	/// The encoding and new-file format defaults for the load,
	/// or <see langword="null"/> for <see cref="DocumentStoreOptions.OpenDefaults"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the load.</param>
	/// <returns>The open outcome with a snapshot for a successful or already-open document.</returns>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// No view is attached, so the view-specific outcomes never occur,
	/// and <see cref="DocumentViewCoordinatorOpenResult.StoreResult"/> holds the store's open result.
	/// </remarks>
	Task<DocumentViewCoordinatorOpenResult> OpenAsync(
		string? filePath,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	);

	/// <summary>The read-side view of the document store this coordinator coordinates.</summary>
	/// <remarks>
	/// Read-only consumers query tracked documents through this reader, which is the coordinator's underlying store.
	/// </remarks>
	IDocumentReader Documents { get; }

	/// <summary>
	/// Raised when a document gains its first attached view, changes its text or its id, is saved, or loses its last
	/// attached view.
	/// </summary>
	/// <remarks>
	/// It is also raised when a document is edited
	/// in a view that holds its edits back. The coordinator raises the changes on its dispatcher, one at a time
	/// and in the order the operations made them, and a handler fault never changes the outcome of an operation. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsEditsGuide.md#mirroring-documents-to-a-language-server">mirroring documents to a language server</see>
	/// section describes the kinds and the timing of the raise.
	/// </remarks>
	event EventHandler<AttachedDocumentChangedEventArgs>? AttachedDocumentChanged;

	/// <summary>
	/// Raised right after a file or a folder moved, by a rename of the coordinator or by a caller of <see cref="ReportMove"/>.
	/// </summary>
	/// <remarks>
	/// It tells of every such move, whether or not a document of the file is tracked, so state that a host keeps under a path
	/// can follow. It is raised before the operation goes on, on the thread that ended the move and not on the dispatcher, and
	/// before <see cref="AttachedDocumentChanged"/> tells of the documents that moved along. A handler fault never changes the
	/// outcome of an operation. A save-as moves no file, so it is not raised for one.
	/// </remarks>
	event EventHandler<PathMovedEventArgs>? PathMoved;

	/// <summary>The newest snapshot of each document that has at least one attached view.</summary>
	/// <remarks>
	/// A host that mirrors
	/// the documents subscribes to <see cref="AttachedDocumentChanged"/> first and then reads this list, so a document
	/// that opens in between is not missed. A snapshot can already hold a change that the event raises later,
	/// with the same version or an older one, so the host skips an <see cref="AttachedDocumentChangeKind.Opened"/>
	/// change of a document it holds and a <see cref="AttachedDocumentChangeKind.ContentChanged"/>
	/// or <see cref="AttachedDocumentChangeKind.Renamed"/> change that is not newer than the text it holds.
	/// </remarks>
	IReadOnlyList<DocumentSnapshot> AttachedDocuments { get; }

	/// <summary>The views attached to the document tracked for a URI, in the order they attached.</summary>
	/// <param name="documentUri">
	/// The URI of the document; any spelling that the identity policy of the store treats as the same document
	/// reaches its views. A <see langword="null"/> URI returns an empty list.
	/// </param>
	/// <returns>The attached views, or an empty list when the URI is untracked or no view is attached to it.</returns>
	/// <remarks>
	/// The list is a point-in-time copy, and no view member is read to build it. A coordinator that was stopped
	/// holds no views, so it returns an empty list.
	/// </remarks>
	IReadOnlyList<IDocumentView> GetAttachedViews(DocumentUri? documentUri);

	/// <summary>Determines whether a view is attached to a document of this coordinator.</summary>
	/// <param name="view">The view to look for; the lookup compares instances.</param>
	/// <returns>
	/// <see langword="true"/> when the view is attached; otherwise, <see langword="false"/>,
	/// as after <see cref="DetachView"/> or a stop.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="view"/> is <see langword="null"/>.</exception>
	bool IsViewAttached(IDocumentView view);

	/// <summary>Opens a document and attaches a view to it.</summary>
	/// <param name="filePath">The path to open.</param>
	/// <param name="view">The view to attach to the opened document.</param>
	/// <param name="options">
	/// The encoding and new-file format defaults for the load,
	/// or <see langword="null"/> for <see cref="DocumentStoreOptions.OpenDefaults"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the open and attachment.</param>
	/// <returns>The open outcome; a failed attachment carries the loaded snapshot and the attachment failure.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="view"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// <list type="bullet">
	/// <item>
	/// <description>
	/// A view that is already registered is reported as <see cref="DocumentViewCoordinatorOpenOutcome.AlreadyOpen"/>
	/// without a second attachment.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A different view that duplicates a registered view id is reported
	/// as <see cref="DocumentViewCoordinatorOpenOutcome.ViewInUse"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A view that already has a document, pending edits or a conflict is reported
	/// as <see cref="DocumentViewCoordinatorOpenOutcome.ViewUnavailable"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A document that a close, a delete or a move removed from the store before the view attached refuses
	/// the attach as <see cref="DocumentViewCoordinatorOpenOutcome.OpenFailed"/>, and the view stays unregistered.
	/// The exception is a store that had answered <see cref="DocumentOpenOutcome.AlreadyOpen"/>: the call then opens
	/// the path once more and attaches the view to that document.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A token canceled while the view is still opening ends the call
	/// at once with <see cref="DocumentViewCoordinatorOpenOutcome.Canceled"/>.
	/// </description>
	/// </item>
	/// <item>
	/// <description>
	/// A call that loaded the document and ends without an attached view closes it again, unless another view shows
	/// it or a caller without a view opened it meanwhile.
	/// </description>
	/// </item>
	/// </list>
	/// <para>
	/// A document that the store tracked before the call stays tracked. A missing view throws synchronously. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#reuse-and-closure">document views lifecycle guide</see>
	/// lists the outcomes.
	/// </para>
	/// </remarks>
	Task<DocumentViewCoordinatorOpenResult> OpenWithViewAsync(
		string? filePath,
		IDocumentView view,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	);

	/// <summary>Creates an untitled document and attaches a view to it.</summary>
	/// <param name="initialText">The text the document starts with.</param>
	/// <param name="view">The view to attach to the new document.</param>
	/// <param name="options">
	/// The new-file format and the encoding candidates of the document,
	/// or <see langword="null"/> for <see cref="DocumentStoreOptions.OpenDefaults"/>.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the creation and attachment.</param>
	/// <returns>
	/// The open outcome; a view that refused the document carries the snapshot of the document the call closed,
	/// and the attachment failure.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="initialText"/> or <paramref name="view"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// The view is checked before the document exists, so a view that is registered, in use,
	/// or unavailable creates nothing, with the outcomes of <see cref="OpenWithViewAsync"/>.
	/// A call that ends without the view
	/// attached closes the document it created, whether the view refused it, failed to open it, or was attached
	/// by a concurrent call, so no outcome other than <see cref="DocumentViewCoordinatorOpenOutcome.Opened"/> leaves
	/// a document tracked that no view shows. The save, reload, rename and delete of the document, and the resolution
	/// of an external conflict, report their <c>NotOnDisk</c> outcome, and a <see cref="SaveAsAsync"/> gives it a file
	/// and raises <see cref="AttachedDocumentChangeKind.Renamed"/>.
	/// </remarks>
	Task<DocumentViewCoordinatorOpenResult> CreateUntitledWithViewAsync(
		string initialText,
		IDocumentView view,
		DocumentOpenOptions? options = null,
		CancellationToken cancellationToken = default
	);

	/// <summary>Attaches a view to a document that is already tracked.</summary>
	/// <param name="documentUri">
	/// The URI of the tracked document; any spelling that the identity policy of the store treats as the same document
	/// reaches it.
	/// </param>
	/// <param name="view">The view to attach to the document.</param>
	/// <param name="cancellationToken">A token that can cancel the attachment.</param>
	/// <returns>
	/// The open outcome with the snapshot the view adopted,
	/// or <see cref="DocumentViewCoordinatorOpenOutcome.NotFound"/> when the store tracks no document for the URI.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="documentUri"/> or <paramref name="view"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// A second view of an untitled
	/// document attaches through this member, because <see cref="OpenWithViewAsync"/> takes a path. The view is checked
	/// as <see cref="OpenWithViewAsync"/> checks it, so a view that is registered, in use or unavailable
	/// is not attached.
	/// </remarks>
	Task<DocumentViewCoordinatorOpenResult> AttachViewAsync(
		DocumentUri documentUri,
		IDocumentView view,
		CancellationToken cancellationToken = default
	);

	/// <summary>
	/// Resolves an external change conflict for a tracked document and refreshes attached views when possible.
	/// </summary>
	/// <param name="request">The conflict-resolution request.</param>
	/// <param name="cancellationToken">A token that can cancel the resolution.</param>
	/// <returns>The resolution outcome with the view-synchronization result and the current snapshot.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// The request's choice is <see cref="DocumentConflictResolutionMode.Unknown"/> or not a defined value.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// A view with pending edits
	/// or a conflict blocks the resolution, because it replaces the state the view holds. A view whose only outstanding
	/// state is a prior synchronization failure does not block, and the refresh after the resolution retries it. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#blocking-policy">document views guide</see>
	/// describes the policy.
	/// </remarks>
	Task<DocumentViewCoordinatorDocumentResult<DocumentConflictResolutionResult>> ResolveExternalConflictAsync(
		DocumentConflictResolutionRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>
	/// Replaces the text of a document in the store, never writing its file; a view that holds edits the replacement
	/// would overwrite blocks it, and the result says so.
	/// </summary>
	/// <param name="request">The replacement request.</param>
	/// <param name="cancellationToken">A token that can cancel the replacement before it reaches the store.</param>
	/// <returns>
	/// The mutation outcome with the view-synchronization result and the current snapshot,
	/// which is <see cref="DocumentMutationOutcome.Canceled"/> when <paramref name="cancellationToken"/> was canceled
	/// before the replacement reached the store; or a blocked result that names the views that hold edits.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">
	/// The coordinator or its store has been stopped or disposed, before the store changed the document.
	/// </exception>
	/// <remarks>
	/// A view that holds pending edits or a conflict, or whose state probe throws, blocks the replacement,
	/// and the issues name each such view with the exception of a throwing probe. A view's own publication
	/// through <see cref="IDocumentView.ApplyRequested"/> does not take this path and is never blocked. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsGuide.md#blocking-policy">document views guide</see>
	/// describes the policy.
	/// </remarks>
	Task<DocumentViewCoordinatorDocumentResult<DocumentMutationResult>> ReplaceAsync(
		DocumentReplaceRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>
	/// Discards unsaved logical changes and asks attached views to acknowledge the restored snapshot.
	/// </summary>
	/// <param name="request">The discard request.</param>
	/// <param name="cancellationToken">A token that can cancel the discard before it reaches the store.</param>
	/// <returns>
	/// The mutation outcome with the view-synchronization result and the restored snapshot,
	/// which is <see cref="DocumentMutationOutcome.Canceled"/> when <paramref name="cancellationToken"/> was canceled
	/// before the discard reached the store.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// Discard deliberately overrides attached view state, including pending edits and conflicts,
	/// because the caller already decided that the changes are abandoned. Every attached view is asked
	/// to acknowledge the restored snapshot, which clears its pending state; a view that cannot acknowledge is retained
	/// as unsynchronized view state and reported on the result.
	/// </remarks>
	Task<DocumentViewCoordinatorUnblockedResult<DocumentMutationResult>> DiscardAsync(
		DocumentDiscardRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Renames a tracked document and updates attached views.</summary>
	/// <param name="request">The rename request.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>The rename outcome with the view-synchronization result and the current snapshot.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its <see cref="DocumentRenameRequest.DestinationPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// Attached view state does not block the operation: the move cannot lose view edits,
	/// and the identity change is acknowledged afterwards. A view that cannot accept the new identity is reported
	/// through <see cref="DocumentViewSynchronizationOutcome.Unsynchronized"/> on the result.
	/// </remarks>
	Task<DocumentViewCoordinatorUnblockedResult<DocumentRenameResult>> RenameAsync(
		DocumentRenameRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Saves a tracked document at a destination path and updates attached views.</summary>
	/// <param name="request">The save-as request.</param>
	/// <param name="cancellationToken">A token that can cancel the write.</param>
	/// <returns>The save-as outcome with the view-synchronization result and the current snapshot.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its <see cref="DocumentSaveAsRequest.DestinationPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// The source file is retained. Attached view state does not block the operation: the write cannot lose view edits,
	/// and the identity change is acknowledged afterwards. A view that cannot accept the new identity is reported
	/// through <see cref="DocumentViewSynchronizationOutcome.Unsynchronized"/> on the result. An attached document
	/// raises <see cref="AttachedDocumentChangeKind.Renamed"/> and no <see cref="AttachedDocumentChangeKind.Saved"/>.
	/// </remarks>
	Task<DocumentViewCoordinatorUnblockedResult<DocumentSaveAsResult>> SaveAsAsync(
		DocumentSaveAsRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Deletes a tracked document and updates attached views.</summary>
	/// <param name="request">The delete request.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>The delete outcome with the view-synchronization result and the pre-removal snapshot.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// A view with pending edits, a conflict, or an unsynchronized failure blocks the delete, because the delete
	/// destroys state the view still holds. Attached views that implement <see cref="IDocumentDeleteLeaseView"/>
	/// must accept its delete lease before deletion; successful deletion then closes and detaches the attached views.
	/// </remarks>
	Task<DocumentViewCoordinatorDocumentResult<DocumentDeleteResult>> DeleteAsync(
		DocumentDeleteRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Renames a folder and updates the identities of tracked documents below it.</summary>
	/// <param name="request">The folder-rename request.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>The rename outcome with the view-synchronization result and the current snapshots.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/>, its <see cref="DocumentFolderRenameRequest.SourceFolderPath"/> or its
	/// <see cref="DocumentFolderRenameRequest.DestinationFolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// Attached views are leased before the move and acknowledge their new identities afterward;
	/// their state does not block the move, but a view that cannot acquire its delete lease does. A view that attached
	/// while the move was in flight is acknowledged as well, matched to its moved document by its document key.
	/// </remarks>
	Task<DocumentViewCoordinatorFolderResult<DocumentFolderRenameResult>> RenameFolderAsync(
		DocumentFolderRenameRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Raises <see cref="PathMoved"/> for a move that the caller made without the coordinator.</summary>
	/// <param name="oldPath">The path the file or the folder had.</param>
	/// <param name="newPath">The path it has now.</param>
	/// <param name="isFolder">Whether it is a folder, so every file below it moved along.</param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="oldPath"/> or <paramref name="newPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException"><paramref name="oldPath"/> or <paramref name="newPath"/> is empty.</exception>
	/// <remarks>
	/// A host that moves a file that no document tracks calls it right after the move, so an undo history follows the file and
	/// changes no other file that takes the old name. The file system of
	/// <c>Nickelony.CodeKit.Documents.Views.FileOperations</c> does it for the operations of a file tree.
	/// </remarks>
	void ReportMove(string oldPath, string newPath, bool isFolder);

	/// <summary>Deletes a folder and its tracked documents.</summary>
	/// <param name="request">The folder-delete request.</param>
	/// <param name="cancellationToken">A token that can cancel the delete.</param>
	/// <returns>The delete outcome with the view-synchronization result and the current snapshots.</returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="request"/> or its <see cref="DocumentFolderDeleteRequest.FolderPath"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// A view with pending edits, a conflict, or an unsynchronized failure blocks the delete. Attached views are leased
	/// before recursive deletion and closed afterward.
	/// </remarks>
	Task<DocumentViewCoordinatorFolderResult<DocumentFolderDeleteResult>> DeleteFolderAsync(
		DocumentFolderDeleteRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>
	/// Stops tracking a document that no view is attached to and that has no unsaved changes, or whose request sets
	/// <see cref="DocumentCloseRequest.DiscardUnsavedChanges"/>.
	/// </summary>
	/// <param name="request">The close request.</param>
	/// <param name="cancellationToken">A token that can cancel the close before it reaches the store.</param>
	/// <returns>
	/// The close outcome with the view-synchronization result and the snapshot,
	/// which is <see cref="DocumentCloseOutcome.Canceled"/> when <paramref name="cancellationToken"/> was canceled
	/// before the close reached the store; or a blocked result that names the attached views.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// Any attached view blocks the close,
	/// whatever its state, because the view shows the document, so the host detaches or closes the views first.
	/// <see cref="DocumentCloseRequest.DiscardUnsavedChanges"/> drops the unsaved text of the document in the same step
	/// as the close, under the store lock. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#closing-documents">document views lifecycle guide</see>
	/// describes the close.
	/// </remarks>
	Task<DocumentViewCoordinatorDocumentResult<DocumentCloseResult>> CloseAsync(
		DocumentCloseRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Saves a tracked document to disk and refreshes attached views.</summary>
	/// <param name="request">The save request.</param>
	/// <param name="cancellationToken">A token that can cancel the save.</param>
	/// <returns>The save outcome with the view-synchronization result and the current snapshot.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// Views with pending edits or conflicts block
	/// the save and report <see cref="DocumentViewSynchronizationOutcome.Blocked"/>. A view whose only outstanding
	/// state is a prior synchronization failure does not block the save: the coordinator performs the save,
	/// retries the view synchronization, and reports <see cref="DocumentViewSynchronizationOutcome.Unsynchronized"/>
	/// when that retry fails again. A save that writes the file of an attached document
	/// raises <see cref="AttachedDocumentChangeKind.Saved"/>.
	/// </remarks>
	Task<DocumentViewCoordinatorDocumentResult<DocumentSaveResult>> SaveAsync(
		DocumentSaveRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>Reloads a tracked document from disk and refreshes attached views when content changes.</summary>
	/// <param name="request">The reload request.</param>
	/// <param name="cancellationToken">A token that can cancel the reload.</param>
	/// <returns>The reload outcome with the view-synchronization result and the current snapshot.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="request"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// Blocking view state is reported before the reload: a view with pending edits or a conflict can lose that state
	/// when the document content is replaced from disk, so it blocks the operation. A view whose only outstanding
	/// state is a prior synchronization failure does not block: the reload retries the failed synchronization.
	/// Dirty documents are handled by the store as conflicts and are not overwritten.
	/// </remarks>
	Task<DocumentViewCoordinatorDocumentResult<DocumentReloadResult>> ReloadAsync(
		DocumentReloadRequest request,
		CancellationToken cancellationToken = default
	);

	/// <summary>
	/// Has every attached view of a document publish the edits it holds back, and waits until the store applied them.
	/// </summary>
	/// <param name="documentUri">
	/// The URI of the document whose views publish; any spelling that the store's identity policy treats
	/// as the same document reaches its views.
	/// </param>
	/// <param name="cancellationToken">A token that can cancel the publication before its final check.</param>
	/// <returns>
	/// A synchronized result with the snapshot that the final check of the views read,
	/// when no view holds pending edits, a conflict or a failed synchronization afterwards. A blocked result names
	/// the views that do. A <see cref="DocumentViewSynchronizationOutcome.Canceled"/> result without a snapshot reports
	/// that <paramref name="cancellationToken"/> was canceled before the final check.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="documentUri"/> is <see langword="null"/>.</exception>
	/// <exception cref="ObjectDisposedException">The coordinator has been stopped or disposed.</exception>
	/// <remarks>
	/// A host calls it before an operation that must see the text the user sees. Only a view that implements
	/// <see cref="IDocumentPublishingView"/> can publish; another view with pending edits is reported. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#publishing-held-back-edits">document views lifecycle guide</see>
	/// describes the publication, its cancellation and the snapshot.
	/// </remarks>
	Task<DocumentViewCoordinatorPublicationResult> PublishPendingEditsAsync(DocumentUri documentUri, CancellationToken cancellationToken = default);

	/// <summary>Removes a view from the coordinator.</summary>
	/// <param name="view">The view to remove; a view that is not attached is ignored.</param>
	/// <exception cref="ArgumentNullException"><paramref name="view"/> is <see langword="null"/>.</exception>
	/// <remarks>
	/// This member removes the registration and event subscription;
	/// it does not call <see cref="IDocumentView.CloseAsync"/>. The owner calls this member and
	/// <see cref="IDocumentView.CloseAsync"/>, in either order, and then disposes the view; the coordinator does both
	/// itself for a view of a document that a delete removes. The last view of a document closes
	/// the document for <see cref="AttachedDocumentChanged"/>. The subscription is removed on the calling thread;
	/// a throwing event accessor is ignored (the view is already detached, so later raises are ignored as well).
	/// </remarks>
	void DetachView(IDocumentView view);

	/// <summary>Stops new operations, waits for active operations to finish, and closes registered views.</summary>
	/// <returns>
	/// A task that completes when the coordinator has stopped; repeated calls observe the same completion.
	/// </returns>
	/// <exception cref="InvalidOperationException">
	/// The call runs inside an active operation, such as a view member, a dispatch action,
	/// the dispatcher itself, or a file-system callback the operation reaches.
	/// </exception>
	/// <remarks>
	/// Repeated calls return the same completion task, and <c>DisposeAsync</c> delegates to this member.
	/// The completion waits for active operations to finish before the dispatcher closes the registered views. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsLifecycleGuide.md#reuse-and-closure">document views lifecycle guide</see>
	/// describes a stop requested from inside an operation and a dispatcher that faults.
	/// </remarks>
	Task StopAsync();
}
