using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Views.Coordination;

namespace Nickelony.CodeKit.Documents.Views.Drafts;

/// <summary>
/// Puts the text of a draft back into its document, unless that would hide a change made to the file since.
/// </summary>
/// <remarks>
/// <para>
/// The restore changes the text of the document in the store and nothing on disk, so the document
/// comes back with unsaved changes, which the user saves or not. It restores only over the file that the draft
/// was typed over.
/// </para>
/// <list type="bullet">
/// <item>
/// <description>
/// When the file differs from the stamp that the draft recorded, the restore changes
/// nothing and reports <see cref="DocumentDraftRestoreOutcome.FileChanged"/>, because a later save of the restored text
/// would overwrite the other change without a word.
/// </description>
/// </item>
/// <item>
/// <description>
/// The restorer never deletes a draft. The synchronizer deletes it once the document is saved or clean, and a host
/// that gives up on a draft deletes it through <see cref="DocumentDraftStore.DeleteAsync"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// A draft of an untitled document has no file to restore over, so the host creates an untitled document that holds
/// <see cref="DocumentDraft.Content"/> instead.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DocumentDraftRestorer
{
	private readonly IDocumentViewCoordinator _coordinator;
	private readonly DocumentOpenOptions? _openOptions;

	/// <param name="coordinator">
	/// The coordinator whose store holds the documents and whose views follow the restored text.
	/// </param>
	/// <param name="openOptions">
	/// The options that open a document
	/// the store does not track yet, or <see langword="null"/> for <see cref="DocumentOpenOptions.Default"/>.
	/// The restore sets <see cref="DocumentOpenOptions.CreateIfMissing"/> itself: a draft typed over a file opens
	/// only a file that exists, and a draft typed over a path with no file opens the new document.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="coordinator"/> is <see langword="null"/>.</exception>
	public DocumentDraftRestorer(IDocumentViewCoordinator coordinator, DocumentOpenOptions? openOptions = null)
	{
		ArgumentNullException.ThrowIfNull(coordinator);

		_coordinator = coordinator;
		_openOptions = openOptions;
	}

	/// <summary>
	/// Opens the file of a draft if the store does not track it, and replaces its text with the text of the draft.
	/// </summary>
	/// <param name="draft">The draft to restore.</param>
	/// <param name="cancellationToken">A token that can cancel the restore.</param>
	/// <returns>
	/// The outcome, and the snapshot of the document after the restore or the reason it was left alone.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="draft"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException"><paramref name="draft"/> belongs to an untitled document.</exception>
	/// <remarks>
	/// A document that already holds
	/// unsaved changes is left alone and reported as <see cref="DocumentDraftRestoreOutcome.DocumentHasChanges"/>,
	/// so a restore never discards typing. A document whose text already equals
	/// the draft reports <see cref="DocumentDraftRestoreOutcome.AlreadySaved"/>, which is what a crash between a save
	/// and the delete of the draft leaves.
	/// </remarks>
	public async Task<DocumentDraftRestoreResult> RestoreAsync(DocumentDraft draft, CancellationToken cancellationToken = default)
	{
		ArgumentNullException.ThrowIfNull(draft);

		if (draft.DocumentUri.LocalPath is not { } filePath)
			throw new ArgumentException("A draft of an untitled document has no file to restore over.", nameof(draft));

		DocumentOpenOptions openOptions = (_openOptions ?? DocumentOpenOptions.Default) with { CreateIfMissing = !draft.BaseStamp.Exists };

		DocumentViewCoordinatorOpenResult opened = await _coordinator.OpenAsync(filePath, openOptions, cancellationToken).ConfigureAwait(false);

		if (opened.Outcome == DocumentViewCoordinatorOpenOutcome.Canceled)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.Canceled, null);

		if (opened.Snapshot is not { } snapshot)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.OpenFailed, null, opened.Failure ?? opened.StoreResult?.Failure);

		if (snapshot.IsDirty)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.DocumentHasChanges, snapshot);

		if (snapshot.Content == draft.Content && snapshot.FileFormat == draft.FileFormat)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.AlreadySaved, snapshot);

		if (snapshot.OnDiskStamp != draft.BaseStamp)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.FileChanged, snapshot);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, draft.Content, draft.FileFormat), cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is { Applied: true, Snapshot: { } restored })
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.Restored, restored);

		bool canceled = cancellationToken.IsCancellationRequested;

		return new DocumentDraftRestoreResult(
			canceled ? DocumentDraftRestoreOutcome.Canceled : DocumentDraftRestoreOutcome.ReplaceFailed,
			replaced.StoreResult?.Snapshot ?? replaced.BlockedSnapshot ?? snapshot
		);
	}
}
