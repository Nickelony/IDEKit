namespace Nickelony.CodeKit.Documents.Views.Editing;

/// <summary>Describes how the apply of a language-server edit ended.</summary>
/// <remarks>
/// <para>
/// The applier sets it from the detail members of the <see cref="WorkspaceEditApplyResult"/>, so a host that
/// answers the server or tells the user needs no other member to learn whether the edit applied. The saves of the
/// documents that no view shows stay out of it: <see cref="WorkspaceEditApplyResult.FailedSaves"/> and
/// <see cref="WorkspaceEditApplyResult.NotSavedDocuments"/> report them, and
/// <see cref="WorkspaceEditApplyResult.NotClosedDocuments"/> the closes after them. So does the follow of the views: a
/// document that the store holds replaced counts as applied, and
/// <see cref="WorkspaceEditApplyResult.ViewSynchronization"/> says which views did not follow.
/// </para>
/// <para>
/// The set can grow in a minor release, so a <see langword="switch"/> over it keeps a default branch, and a member
/// it does not know counts as not applied.
/// </para>
/// </remarks>
public enum WorkspaceEditApplyOutcome
{
	/// <summary>No outcome was recorded; the applier never returns it.</summary>
	Unknown = 0,

	/// <summary>Every step completed: the documents hold the new text and the file operations ran.</summary>
	Applied = 1,

	/// <summary>
	/// The edit has a change annotation that needs confirmation, and the host declined it or the applier has no hook
	/// to ask, so no document and no file changed.
	/// </summary>
	/// <remarks>
	/// <see cref="WorkspaceEditApplyResult.Confirmation"/> says which of the two it was.
	/// </remarks>
	NotConfirmed = 2,

	/// <summary>
	/// The plan of a run of text edits has an issue, such as an invalid range or a view that did not publish its
	/// text, so that run changed no document and the apply ended there.
	/// </summary>
	/// <remarks>
	/// <see cref="WorkspaceEditApplyResult.Plan"/> lists the issues. An edit with file operations keeps the steps
	/// before the refused run, so <see cref="WorkspaceEditApplyResult.ResourceOperations"/> and
	/// <see cref="WorkspaceEditApplyResult.Replacement"/> say what they changed. An edit with a
	/// <see cref="WorkspaceEditPlanIssueKind.ChangeInProgress"/> issue is refused before its first step.
	/// </remarks>
	PlanRefused = 3,

	/// <summary>
	/// A file operation failed, so the apply ended there and kept the steps before it;
	/// <see cref="WorkspaceEditApplyResult.Failure"/> is the failure of that step.
	/// </summary>
	ResourceOperationFailed = 4,

	/// <summary>
	/// The edit did not complete: a replacement was not applied, or the token was canceled after a change;
	/// <see cref="WorkspaceEditApplyResult.Failure"/> explains why it ended.
	/// </summary>
	/// <remarks>
	/// <see cref="WorkspaceEditApplyResult.Replacement"/> reports each document and
	/// <see cref="WorkspaceEditApplyResult.ResourceOperations"/> each file operation that ran. No document changed
	/// when the first replacement failed, so the outcome does not promise a change.
	/// </remarks>
	PartiallyApplied = 5,

	/// <summary>
	/// The caller canceled the token before the apply changed any document or file;
	/// <see cref="WorkspaceEditApplyResult.Failure"/> says where the cancellation ended it.
	/// </summary>
	Canceled = 6,
}
