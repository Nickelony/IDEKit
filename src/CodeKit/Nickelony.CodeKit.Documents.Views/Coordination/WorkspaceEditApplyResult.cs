using Nickelony.CodeKit.Documents;
using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Contains the outcome of applying a language-server edit through a <see cref="WorkspaceEditApplier"/>.</summary>
/// <param name="Plan">
/// The plan of the edit; when it did not succeed, no document changed. An apply canceled before it planned carries a plan with no target
/// and no issue.
/// </param>
/// <param name="Replacement">
/// The per-document result of the replacements, or <see langword="null"/> when the plan did not succeed. A canceled apply reports
/// <see cref="DocumentReplacementOutcome.Canceled"/> when no document changed.
/// </param>
/// <param name="ViewSynchronization">
/// The view synchronization of each document the coordinator replaced or its views blocked, keyed by document URI: a blocked document names the views
/// that held edits, and an unsynchronized one names the views that did not follow the replacement.
/// </param>
public sealed record WorkspaceEditApplyResult(
	WorkspaceEditPlan Plan,
	DocumentReplacementResult? Replacement,
	IReadOnlyDictionary<DocumentUri, DocumentViewSynchronizationResult> ViewSynchronization
)
{
	/// <summary>The file operations the apply ran, in the order of the edit; empty for an edit of text alone.</summary>
	/// <remarks>
	/// The apply stops at the first operation that failed, so that one is the last entry and the steps after it did not run.
	/// For an edit with file operations, <see cref="Plan"/> lists the targets and issues of every run of text edits that was planned
	/// and <see cref="Replacement"/> the confirmed replacements of the runs that were applied, so a plan with an issue can come with the replacement
	/// of the steps before it. An edit of file operations alone reports a completed replacement of no document.
	/// </remarks>
	public IReadOnlyList<ResourceOperationResult> ResourceOperations { get; init; } = [];

	/// <summary>
	/// The documents that <see cref="WorkspaceEditApplierOptions.CommitsUnattachedDocuments"/> committed, in the order of their replacement,
	/// each as the snapshot the commit left; empty when the option is off or no document was committed.
	/// </summary>
	/// <remarks>
	/// These are the changed documents that no view showed, apart from <see cref="Replacement"/>, which lists every document the apply changed.
	/// A committed document is clean, so the host releases it through <see cref="IDocumentViewCoordinator.ReleaseAsync"/> with the identity
	/// in its snapshot.
	/// </remarks>
	public IReadOnlyList<DocumentSnapshot> CommittedDocuments { get; init; } = [];

	/// <summary>The commits that did not write their file, keyed by document URI; empty when the option is off or every commit succeeded.</summary>
	/// <remarks>
	/// A failed commit leaves its replacement in the store, so the document stays changed and unsaved, and it does not undo the replacement
	/// or the commit of any other document.
	/// </remarks>
	public IReadOnlyDictionary<DocumentUri, DocumentCommitResult> FailedCommits { get; init; } = new Dictionary<DocumentUri, DocumentCommitResult>();
}
