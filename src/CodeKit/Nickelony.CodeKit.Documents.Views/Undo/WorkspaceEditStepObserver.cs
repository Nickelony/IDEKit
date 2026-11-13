using Nickelony.CodeKit.Documents.Replacement;
using Nickelony.CodeKit.Documents.Views.Coordination;
using Nickelony.CodeKit.LanguageFeatures.Editing;
using Nickelony.Toolkit.LocalPaths;

namespace Nickelony.CodeKit.Documents.Views.Undo;

// Turns the steps of one apply into the actions of an edit step.
internal sealed class WorkspaceEditStepObserver(WorkspaceEditStep step, DocumentUriComparer comparer) : IWorkspaceEditObserver
{
	public void TextEditsApplied(WorkspaceEditApplyResult result)
	{
		if (result.Replacement is not { } replacement)
			return;

		HashSet<DocumentUri> committed = new(result.CommittedDocuments.Select(static snapshot => snapshot.DocumentUri), comparer);

		foreach (DocumentReplacementChange change in replacement.Changes.DocumentChanges)
		{
			if (change.DocumentUri.LocalPath is not { } filePath)
			{
				step.Add(new UnrestorableChange($"The edit changed '{change.DocumentUri}', which is no file, and an undo reaches files only."));
				continue;
			}

			step.Add(
				new TextChangeAction(
					filePath,
					BeforeContent: change.BeforeContent,
					AfterContent: change.AfterContent,
					BeforeFormat: change.BeforeFileFormat,
					WasCommitted: committed.Contains(change.DocumentUri)
				)
			);
		}
	}

	public void ResourceOperationRan(ResourceOperationResult result)
	{
		if (result.Outcome != ResourceOperationOutcome.Applied)
			return;

		switch (result.Operation)
		{
			case CreateFile { Overwrite: true }:
				step.Add(new UnrestorableChange("The edit overwrote a file, and an undo cannot bring back what it held."));
				break;

			case CreateFile { DocumentUri.LocalPath: { } createdPath }:
				step.Add(new FileCreationAction(createdPath));
				break;

			case RenameFile { Overwrite: true }:
				step.Add(new UnrestorableChange("The edit renamed a file over another one, and an undo cannot bring the other one back."));
				break;

			case RenameFile { OldUri.LocalPath: { } oldPath, NewUri.LocalPath: { } newPath }:
				step.Add(new FileRenameAction(oldPath, newPath, IsFolder: Directory.Exists(newPath)));
				break;

			case DeleteFile:
				step.Add(new UnrestorableChange("The edit deleted a file, and an undo cannot bring it back."));
				break;
		}
	}
}
