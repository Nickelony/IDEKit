using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Views.Coordination;

// One change of a workspace edit that an undo takes back, in the form the undo needs: what the text was before, where a file was created or moved.
// Every path is the local path of a file or folder, because the undo reaches nothing else.
internal abstract record WorkspaceEditAction
{
	private protected WorkspaceEditAction() { }
}

// A document whose text the edit replaced. WasCommitted says the apply wrote the document to its file, so the undo writes it again.
internal sealed record TextChangeAction(string FilePath, string BeforeContent, string AfterContent, TextFileFormat? BeforeFormat, bool WasCommitted)
	: WorkspaceEditAction;

internal sealed record FileCreationAction(string FilePath) : WorkspaceEditAction;

internal sealed record FileRenameAction(string OldPath, string NewPath, bool IsFolder) : WorkspaceEditAction;

// A text file that the edit deleted, with the text and the format it held, so the undo can write it again.
internal sealed record FileDeletionAction(string FilePath, string Content, TextFileFormat Format) : WorkspaceEditAction;
