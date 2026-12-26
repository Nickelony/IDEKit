using Nickelony.CodeKit.Documents.Views.History;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Editing;

// Sees each step of an apply. The steps arrive in the order of the edit, and the observer runs on the thread that made the step.
internal interface IWorkspaceEditObserver
{
	// Takes the documents of a confirmed edit before its first step, and returns an issue for each one that another change in progress holds.
	IReadOnlyList<WorkspaceEditPlanIssue> TakePlaces(WorkspaceEdit edit);

	// Runs before the store takes a text. The caller disposes the change after the observer saw how it ended.
	DocumentTextChange BeginTextChange(DocumentUri documentUri, string text);

	void TextChanged(DocumentTextChange change, DocumentSnapshot after);

	// Sees a run of text edits as the replacement left it and the saves after it.
	void TextEditsApplied(WorkspaceEditApplyResult result);

	void ResourceOperationRan(ResourceOperationResult result, DocumentTextChange? change);
}
