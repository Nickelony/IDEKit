using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Failures;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>
/// Contains the outcome of applying a language-server edit through a <see cref="WorkspaceEditApplier"/>.
/// </summary>
/// <remarks>
/// <see cref="Outcome"/> is the one verdict, and <see cref="Succeeded"/> tests it. The other members keep the detail
/// that a host reads to say what changed and why the apply ended.
/// </remarks>
/// <param name="Plan">
/// The plan of the edit, with the targets and issues of every run of text edits that was planned.
/// When it did not succeed, an edit of text alone changed no document, and an edit with file operations kept the steps
/// before the refused run. An apply canceled before it planned carries a plan with no target and no issue.
/// </param>
/// <param name="Replacement">
/// The per-document result of the replacements, or <see langword="null"/> when the confirmation refused the edit,
/// or when the plan did not succeed and no run of text edits was replaced before the refused one. A canceled apply
/// reports <see cref="DocumentReplacementOutcome.Canceled"/> when no document changed.
/// </param>
/// <param name="ViewSynchronization">
/// The view synchronization of each document the coordinator replaced or its views blocked, keyed by document URI:
/// a blocked document names the views that held edits, and an unsynchronized one names the views that did not follow
/// the replacement.
/// </param>
public sealed record WorkspaceEditApplyResult(
	WorkspaceEditPlan Plan,
	DocumentReplacementResult? Replacement,
	IReadOnlyDictionary<DocumentUri, DocumentViewSynchronizationResult> ViewSynchronization
)
{
	/// <summary>How the apply ended, so a host reads one member for its answer to the server or the user.</summary>
	/// <remarks>
	/// The applier sets it from the detail members in the order the apply can end: the confirmation, then the file
	/// operation that failed, then a plan with an issue, then the replacement. The saves of
	/// <see cref="WorkspaceEditApplierOptions.SaveUnattachedDocuments"/> are no part of it, because
	/// <see cref="FailedSaves"/> and <see cref="NotSavedDocuments"/> report them, and neither are the closes after
	/// them, which <see cref="NotClosedDocuments"/> reports. A result that no applier built reports
	/// <see cref="WorkspaceEditApplyOutcome.Unknown"/>.
	/// </remarks>
	public WorkspaceEditApplyOutcome Outcome { get; init; }

	/// <summary>
	/// Explains how the apply ended when it ended on a failure: the failed file operation for
	/// <see cref="WorkspaceEditApplyOutcome.ResourceOperationFailed"/>, and the failure of the replacement or of the
	/// canceled step for <see cref="WorkspaceEditApplyOutcome.PartiallyApplied"/> and
	/// <see cref="WorkspaceEditApplyOutcome.Canceled"/>; otherwise, <see langword="null"/>.
	/// </summary>
	/// <remarks>
	/// A declined or refused edit has no failure of its own: <see cref="Confirmation"/> says which it was, and
	/// <see cref="Plan"/> lists the issues of a refused plan.
	/// </remarks>
	public DocumentOperationFailure? Failure { get; init; }

	/// <summary>
	/// Whether every step of the edit completed: <see cref="Outcome"/> is
	/// <see cref="WorkspaceEditApplyOutcome.Applied"/>.
	/// </summary>
	public bool Succeeded => Outcome == WorkspaceEditApplyOutcome.Applied;

	/// <summary>
	/// How the confirmation of an edit with change annotations ended;
	/// <see cref="WorkspaceEditConfirmationOutcome.NotRequired"/> for any other edit.
	/// </summary>
	/// <remarks>
	/// An edit that was declined, or that needed confirmation with no hook to ask, comes back with an empty
	/// <see cref="Plan"/> and no <see cref="Replacement"/>, and no document or file changed.
	/// </remarks>
	public WorkspaceEditConfirmationOutcome Confirmation { get; init; } = WorkspaceEditConfirmationOutcome.NotRequired;

	/// <summary>The file operations the apply ran, in the order of the edit; empty for an edit of text alone.</summary>
	/// <remarks>
	/// The apply stops at the first operation that failed, so that one is the last entry and the steps
	/// after it did not run. For an edit with file operations, <see cref="Plan"/> lists the targets and issues
	/// of every run of text edits that was planned and <see cref="Replacement"/> the confirmed replacements of the runs
	/// that were applied, so a plan with an issue can come with the replacement of the steps before it. An edit of file
	/// operations alone reports a completed replacement of no document.
	/// </remarks>
	public IReadOnlyList<ResourceOperationResult> ResourceOperations { get; init; } = [];

	/// <summary>
	/// The documents that the text steps of the apply opened because the store did not track them, in the order
	/// they opened.
	/// </summary>
	/// <remarks>
	/// The apply leaves these tracked,
	/// a canceled or partial apply included, so a host that wants the store to forget what the apply loaded closes
	/// the ones it saved or discarded through <see cref="IDocumentViewCoordinator.CloseAsync"/>, or sets
	/// <see cref="WorkspaceEditApplierOptions.CloseSavedOpenedDocuments"/> to have the apply close the ones it saved. A
	/// document the store tracked before the apply is never listed, so it stays tracked for whatever else holds it. A
	/// file operation opens the documents it needs as well, but it closes them once its file is written or moved, so it
	/// lists none.
	/// </remarks>
	public IReadOnlyList<DocumentUri> OpenedDocuments { get; init; } = [];

	/// <summary>
	/// The documents that <see cref="WorkspaceEditApplierOptions.SaveUnattachedDocuments"/> saved, in the order
	/// of their replacement, each as the snapshot the save left; empty when the option is off or no document
	/// was saved.
	/// </summary>
	/// <remarks>
	/// These are the changed
	/// documents that no view showed and that a completed replacement left, unlike <see cref="Replacement"/>,
	/// which lists every document the apply changed. A saved document is clean, so the host
	/// closes it through <see cref="IDocumentViewCoordinator.CloseAsync"/> with the identity in its snapshot
	/// when <see cref="OpenedDocuments"/> names it, unless
	/// <see cref="WorkspaceEditApplierOptions.CloseSavedOpenedDocuments"/> had the apply close it.
	/// </remarks>
	public IReadOnlyList<DocumentSnapshot> SavedDocuments { get; init; } = [];

	/// <summary>
	/// The changed documents that no view showed and that the apply left unsaved without trying a save.
	/// </summary>
	/// <remarks>
	/// <para>
	/// They stay unsaved because the replacement did not complete or the token was canceled first. The list is empty
	/// when the option is off or every such document was saved or failed its save.
	/// </para>
	/// <para>
	/// Each is the snapshot of the document with its replacement, so the host
	/// saves it through <see cref="IDocumentViewCoordinator.SaveAsync"/> or discards the change, and the files hold
	/// the text from before the apply meanwhile.
	/// </para>
	/// </remarks>
	public IReadOnlyList<DocumentSnapshot> NotSavedDocuments { get; init; } = [];

	/// <summary>
	/// The saves that did not write their file, keyed by document URI; empty when the option
	/// is off or every save succeeded.
	/// </summary>
	/// <remarks>
	/// A failed save leaves its replacement in the store, so the document stays changed and unsaved,
	/// and it does not undo the replacement or the save of any other document.
	/// </remarks>
	public IReadOnlyDictionary<DocumentUri, DocumentSaveResult> FailedSaves { get; init; } = new Dictionary<DocumentUri, DocumentSaveResult>();

	/// <summary>
	/// The saved documents that <see cref="WorkspaceEditApplierOptions.CloseSavedOpenedDocuments"/> could not close, in
	/// the order of their replacement; empty when the option is off or every close succeeded.
	/// </summary>
	/// <remarks>
	/// A close does not happen when another operation holds the document
	/// (<see cref="DocumentCloseOutcome.OperationInProgress"/>), a view attached meanwhile, or the token was canceled,
	/// and the document stays tracked. The host closes it again through
	/// <see cref="IDocumentViewCoordinator.CloseAsync"/>. A close that fails is no part of <see cref="Outcome"/>.
	/// </remarks>
	public IReadOnlyList<DocumentUri> NotClosedDocuments { get; init; } = [];
}
