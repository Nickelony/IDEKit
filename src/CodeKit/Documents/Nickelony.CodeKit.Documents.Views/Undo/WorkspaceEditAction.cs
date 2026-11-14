using Nickelony.CodeKit.Documents.FileSystem;

namespace Nickelony.CodeKit.Documents.Views.Undo;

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

// A change that no undo restores, such as a deleted file or an overwritten one, with the reason the undo gives.
internal sealed record UnrestorableChange(string Reason) : WorkspaceEditAction;
