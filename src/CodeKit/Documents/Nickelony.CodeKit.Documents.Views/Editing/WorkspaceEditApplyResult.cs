using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>
/// Contains the outcome of applying a language-server edit through a <see cref="WorkspaceEditApplier"/>.
/// </summary>
/// <param name="Plan">
/// The plan of the edit; when it did not succeed, no document changed. An apply canceled before it planned carries
/// a plan with no target and no issue.
/// </param>
/// <param name="Replacement">
/// The per-document result of the replacements, or <see langword="null"/> when the plan did not succeed
/// or the confirmation refused the edit. A canceled apply reports <see cref="DocumentReplacementOutcome.Canceled"/>
/// when no document changed.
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
	/// a canceled or partial apply included, so a host that wants the store to forget what the apply loaded releases
	/// the ones it saved or discarded through <see cref="IDocumentViewCoordinator.ReleaseAsync"/>. A document the store
	/// tracked before the apply is never listed, so it stays tracked for whatever else holds it. A file operation opens
	/// the documents it needs as well, but it releases them once its file is written or moved, so it lists none.
	/// </remarks>
	public IReadOnlyList<DocumentUri> OpenedDocuments { get; init; } = [];

	/// <summary>
	/// The documents that <see cref="WorkspaceEditApplierOptions.CommitsUnattachedDocuments"/> committed, in the order
	/// of their replacement, each as the snapshot the commit left; empty when the option is off or no document
	/// was committed.
	/// </summary>
	/// <remarks>
	/// These are the changed
	/// documents that no view showed and that a completed replacement left, unlike <see cref="Replacement"/>,
	/// which lists every document the apply changed. A committed document is clean, so the host
	/// releases it through <see cref="IDocumentViewCoordinator.ReleaseAsync"/> with the identity in its snapshot
	/// when <see cref="OpenedDocuments"/> names it.
	/// </remarks>
	public IReadOnlyList<DocumentSnapshot> CommittedDocuments { get; init; } = [];

	/// <summary>
	/// The changed documents that no view showed and that the apply left unsaved without trying a commit.
	/// </summary>
	/// <remarks>
	/// <para>
	/// They stay unsaved because the replacement did not complete or the token was canceled first. The list is empty
	/// when the option is off or every such document was committed or failed its commit.
	/// </para>
	/// <para>
	/// Each is the snapshot of the document with its replacement, so the host
	/// saves it through <see cref="IDocumentViewCoordinator.CommitAsync"/> or discards the change, and the files hold
	/// the text from before the apply meanwhile.
	/// </para>
	/// </remarks>
	public IReadOnlyList<DocumentSnapshot> UncommittedDocuments { get; init; } = [];

	/// <summary>
	/// The commits that did not write their file, keyed by document URI; empty when the option
	/// is off or every commit succeeded.
	/// </summary>
	/// <remarks>
	/// A failed commit leaves its replacement in the store, so the document stays changed and unsaved,
	/// and it does not undo the replacement or the commit of any other document.
	/// </remarks>
	public IReadOnlyDictionary<DocumentUri, DocumentCommitResult> FailedCommits { get; init; } = new Dictionary<DocumentUri, DocumentCommitResult>();
}
