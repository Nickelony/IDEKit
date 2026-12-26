using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>Holds the open, version and replacement choices of a <see cref="WorkspaceEditApplier"/>.</summary>
public sealed record WorkspaceEditApplierOptions
{
	private readonly DocumentReplacementApplierOptions _replacementOptions = DocumentReplacementApplierOptions.Default;

	private string _undoDescription = "Workspace edit";
	private long _maxKeptContentBytes = 1024 * 1024;

	/// <summary>
	/// The options that plan only the tracked documents, refuse an edit that addresses an older version
	/// of its document, and stop at the first document that is not replaced.
	/// </summary>
	public static WorkspaceEditApplierOptions Default { get; } = new();

	/// <summary>
	/// Whether a document whose store version differs from the version an edit states
	/// is a <see cref="WorkspaceEditPlanIssueKind.DocumentChanged"/> issue; <see langword="true"/> by default.
	/// </summary>
	/// <remarks>
	/// The edit states the version of the text it addresses in <see cref="TextDocumentEdit.Version"/>,
	/// so a refused edit would have addressed older text than the document holds. An edit that states no version
	/// is planned whatever this is, and one that states <see cref="TextDocumentEdit.UnknownVersion"/> addresses a text
	/// whose version the provider lost, so it is refused as well. With <see langword="false"/> a stated version is
	/// ignored, and the edit is planned against the text the document holds.
	/// </remarks>
	public bool CheckDocumentVersions { get; init; } = true;

	/// <summary>
	/// The options that open a document the store does not track before the plan; <see langword="null"/> (the default)
	/// reports the document as <see cref="WorkspaceEditPlanIssueKind.DocumentNotTracked"/>.
	/// </summary>
	/// <remarks>
	/// With <see cref="DocumentOpenOptions.CreateIfMissing"/> set, an edit that names a missing file opens
	/// it as a new empty document; a failed open is a <see cref="WorkspaceEditPlanIssueKind.DocumentNotTracked"/> issue
	/// that carries the open result. The file operations of an edit open the files they act on with these options,
	/// apart from <see cref="DocumentOpenOptions.CreateIfMissing"/>, which each operation decides itself.
	/// </remarks>
	public DocumentOpenOptions? OpenOptions { get; init; }

	/// <summary>
	/// Whether the apply saves each document that no view shows and that the replacement changed, so the change
	/// reaches the file; <see langword="false"/> by default.
	/// </summary>
	/// <remarks>
	/// <para>
	/// When the apply does not save such a document, it stays changed in the store and unsaved.
	/// </para>
	/// <para>
	/// The apply saves only after a replacement that completed, so a partial or canceled replacement never writes
	/// half an edit: the result lists those documents as <see cref="WorkspaceEditApplyResult.NotSavedDocuments"/>
	/// for the host to save or discard. A document that a view shows keeps its change unsaved, because the user
	/// who sees it decides whether to save.
	/// </para>
	/// <para>
	/// The result names the documents that were saved and the saves that failed. A saved document is clean,
	/// so the host closes it through <see cref="Coordination.IDocumentViewCoordinator.CloseAsync"/>
	/// when <see cref="WorkspaceEditApplyResult.OpenedDocuments"/> names it, or sets
	/// <see cref="CloseSavedOpenedDocuments"/> to have the apply do so.
	/// </para>
	/// </remarks>
	public bool SaveUnattachedDocuments { get; init; }

	/// <summary>
	/// Whether the apply closes each document that it opened and saved, so the store does not keep the text of a file
	/// that the apply loaded only to change it; <see langword="false"/> by default.
	/// </summary>
	/// <remarks>
	/// <para>
	/// After the saves, the apply closes each document of <see cref="WorkspaceEditApplyResult.SavedDocuments"/> that
	/// <see cref="WorkspaceEditApplyResult.OpenedDocuments"/> names. A close that did not happen, such as one that
	/// another operation holds back with <see cref="DocumentCloseOutcome.OperationInProgress"/>, leaves the document
	/// tracked and lists it in <see cref="WorkspaceEditApplyResult.NotClosedDocuments"/>.
	/// </para>
	/// <para>
	/// A document that the store tracked before the apply, one that a view shows, and one whose save failed or that
	/// stayed unsaved is never closed. The option closes what the saves left clean, so it does nothing unless
	/// <see cref="SaveUnattachedDocuments"/> is set. A host that sets neither closes the documents itself, as
	/// <see cref="WorkspaceEditApplyResult.OpenedDocuments"/> describes.
	/// </para>
	/// </remarks>
	public bool CloseSavedOpenedDocuments { get; init; }

	/// <summary>
	/// The hook that asks the user before an edit with a change annotation that needs confirmation is applied,
	/// or <see langword="null"/> (the default), which refuses such an edit.
	/// </summary>
	/// <remarks>
	/// <para>
	/// The hook gets the annotated changes of the edit grouped by label, with the documents each group touches,
	/// and answers <see langword="true"/> to apply the whole edit or <see langword="false"/> to leave every document
	/// and file as it is. The apply asks once, before it opens, publishes or changes anything, and only for an edit
	/// with an annotation that needs confirmation. A canceled token ends the apply without an answer.
	/// </para>
	/// <para>
	/// The hook runs on the thread that called <c>ApplyAsync</c>, before the apply first awaits,
	/// so it can show a window. Two applies at once can run the hook at once, because the applier does not serialize
	/// it, so the hook must be reentrant. An exception of the hook ends the apply with that exception, and no document
	/// changed. A host that sets this also sets <c>LanguageServerFeatureProviderOptions.ConfirmAnnotatedEdits</c>,
	/// which tells the server that annotations are welcome.
	/// </para>
	/// </remarks>
	public Func<IReadOnlyList<ChangeAnnotationGroup>, CancellationToken, Task<bool>>? ConfirmAnnotatedEditAsync { get; init; }

	/// <summary>
	/// The tracker whose histories record the changes of an apply as one undo step,
	/// or <see langword="null"/> (the default) to record nothing.
	/// </summary>
	/// <remarks>
	/// The apply joins the group that the calling flow opened,
	/// such as the group of a command run, and otherwise opens one named <see cref="UndoDescription"/>.
	/// A recorder of the view of a document records the change of that document, and one entry
	/// records the change of the files that no recorder carries, with the created files and the renames. An edit of a
	/// document that an undo, a redo or another edit changes at this moment is refused with a
	/// <see cref="WorkspaceEditPlanIssueKind.ChangeInProgress"/> issue. The
	/// <see href="https://github.com/Nickelony/Toolkit/blob/main/docs/DocumentViewsEditsGuide.md#undoing-an-edit-across-files">undoing an edit across files</see>
	/// section owns the rules.
	/// </remarks>
	public DocumentHistoryTracker? Histories { get; init; }

	/// <summary>
	/// The name of the undo step of an apply that no group of the calling flow named; <c>Workspace edit</c> by default.
	/// </summary>
	/// <exception cref="ArgumentException">The value is <see langword="null"/>, empty or whitespace-only.</exception>
	public string UndoDescription
	{
		get => _undoDescription;
		init
		{
			ArgumentException.ThrowIfNullOrWhiteSpace(value);
			_undoDescription = value;
		}
	}

	/// <summary>
	/// Names whoever makes the edit of an apply, or <see langword="null"/> for the author of the group that the calling
	/// flow has open, or else for the author that has no name.
	/// </summary>
	/// <remarks>
	/// An apply inside a group of the same author joins that group, and one inside the group of another author is a
	/// step of its own, as <see cref="UndoTracker.BeginGroup"/> describes. A host with several authors passes the function
	/// that it gives its undo commands. The apply asks it once, in the flow of the caller, before it opens or changes
	/// anything. A blank name is a defect of the host, which ends the apply with an <see cref="ArgumentException"/>.
	/// </remarks>
	public Func<string?>? ResolveAuthor { get; init; }

	/// <summary>
	/// The largest text, in bytes of UTF-8, of a deleted file that the undo step keeps so the undo can write
	/// the file again; one megabyte by default.
	/// </summary>
	/// <exception cref="ArgumentOutOfRangeException">The value is negative.</exception>
	/// <remarks>
	/// A deleted file above the limit, a deleted folder and a file that a rename replaced record a barrier
	/// in the histories of the files they deleted or overwrote, because no undo can bring their content back.
	/// </remarks>
	public long MaxKeptContentBytes
	{
		get => _maxKeptContentBytes;
		init
		{
			ArgumentOutOfRangeException.ThrowIfNegative(value);
			_maxKeptContentBytes = value;
		}
	}

	/// <summary>
	/// The choices of the replacement, such as whether it continues past a document that is not replaced.
	/// </summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DocumentReplacementApplierOptions ReplacementOptions
	{
		get => _replacementOptions;
		init
		{
			ArgumentNullException.ThrowIfNull(value);
			_replacementOptions = value;
		}
	}
}
