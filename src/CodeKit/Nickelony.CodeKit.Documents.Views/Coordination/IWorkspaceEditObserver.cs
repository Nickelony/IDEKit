namespace Nickelony.CodeKit.Documents.Views.Coordination;

// Sees each step of an apply when it ends: a run of text edits as the replacement left it, and a file operation as it ran. The steps arrive in the
// order of the edit, and the observer runs on the thread that ended the step.
internal interface IWorkspaceEditObserver
{
	void TextEditsApplied(WorkspaceEditApplyResult result);
	void ResourceOperationRan(ResourceOperationResult result);
}
