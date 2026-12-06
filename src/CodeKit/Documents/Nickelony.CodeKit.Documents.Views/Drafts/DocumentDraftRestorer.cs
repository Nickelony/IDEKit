using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Documents.Drafts;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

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
/// would overwrite the other change without a word. A host that asked the user and heard yes sets
/// <see cref="DocumentDraftRestorerOptions.RestoreOverChangedFile"/>, and the restore then replaces the text anyway
/// and reports <see cref="DocumentDraftRestoreOutcome.RestoredOverChangedFile"/>.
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
	private readonly bool _restoresOverChangedFile;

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
	[SuppressMessage(
		"ApiDesign",
		"RS0027:API with optional parameter(s) should have the most parameters among its public overloads",
		Justification = "The overload with the options record takes it as a required parameter, so a call with one argument binds only here."
	)]
	public DocumentDraftRestorer(IDocumentViewCoordinator coordinator, DocumentOpenOptions? openOptions = null)
		: this(coordinator, new DocumentDraftRestorerOptions { OpenOptions = openOptions }) { }

	/// <param name="coordinator">
	/// The coordinator whose store holds the documents and whose views follow the restored text.
	/// </param>
	/// <param name="options">
	/// The open choice and whether the restore goes over a file that changed since the draft was typed.
	/// </param>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="coordinator"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	public DocumentDraftRestorer(IDocumentViewCoordinator coordinator, DocumentDraftRestorerOptions options)
	{
		ArgumentNullException.ThrowIfNull(coordinator);
		ArgumentNullException.ThrowIfNull(options);

		_coordinator = coordinator;
		_openOptions = options.OpenOptions;
		_restoresOverChangedFile = options.RestoreOverChangedFile;
	}

	/// <summary>
	/// Opens the file of a draft if the store does not track it, and replaces its text with the text of the draft.
	/// </summary>
	/// <param name="draft">The draft to restore.</param>
	/// <param name="cancellationToken">A token that can cancel the restore.</param>
	/// <returns>
	/// The outcome, the snapshot of the document after the restore or as it was left alone, and the failure of an open
	/// or a replacement that did not happen.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="draft"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="draft"/> belongs to an untitled document, which the caller tests with
	/// <see cref="DocumentDraft.IsUntitled"/> before the call.
	/// </exception>
	/// <remarks>
	/// A document that already holds
	/// unsaved changes is left alone and reported as <see cref="DocumentDraftRestoreOutcome.UnsavedChanges"/>,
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
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.UnsavedChanges, snapshot);

		if (snapshot.Content == draft.Content && snapshot.FileFormat == draft.FileFormat)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.AlreadySaved, snapshot);

		bool fileChanged = snapshot.OnDiskStamp != draft.BaseStamp;

		if (fileChanged && !_restoresOverChangedFile)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.FileChanged, snapshot);

		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced = await _coordinator
			.ReplaceAsync(new DocumentReplaceRequest(snapshot.Identity, draft.Content, draft.FileFormat), cancellationToken)
			.ConfigureAwait(false);

		if (replaced.StoreResult is { Applied: true, Snapshot: { } restored })
		{
			return new DocumentDraftRestoreResult(
				fileChanged ? DocumentDraftRestoreOutcome.RestoredOverChangedFile : DocumentDraftRestoreOutcome.Restored,
				restored
			);
		}

		DocumentSnapshot left = replaced.StoreResult?.Snapshot ?? replaced.BlockedSnapshot ?? snapshot;

		if (cancellationToken.IsCancellationRequested)
			return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.Canceled, left);

		return new DocumentDraftRestoreResult(DocumentDraftRestoreOutcome.ReplaceFailed, left, DescribeRefusal(replaced, snapshot.DocumentUri));
	}

	// The store reports its answer as an outcome with no failure of its own, so the failure names that answer; a view that holds edits blocks
	// the replacement before the store is reached, and the failure names the views.
	private static DocumentOperationFailure DescribeRefusal(
		DocumentViewCoordinatorDocumentResult<DocumentMutationResult> replaced,
		DocumentUri documentUri
	)
	{
		if (replaced.StoreResult is { } storeResult)
		{
			return new DocumentOperationFailure(
				DocumentReplacementFailureCodes.TargetNotChanged,
				$"The store answered {storeResult.Outcome}, so the draft of '{documentUri}' was not restored."
			);
		}

		string viewIds = string.Join(", ", replaced.ViewSynchronization.Issues.Select(issue => issue.ViewId));

		return new DocumentOperationFailure(
			DocumentViewOperationFailureCodes.ViewHoldsPendingEdits,
			$"The views {viewIds} of '{documentUri}' hold edits the store does not have, so the draft was not restored over them."
		);
	}
}
