namespace Nickelony.CodeKit.LanguageFeatures.Editing;

/// <summary>
/// Represents one step of a <see cref="WorkspaceEdit"/>: the text edits of a document, or a file operation.
/// </summary>
/// <remarks>
/// The steps of an edit apply in the order the edit lists them, because a later step can address
/// the file an earlier step created or moved. The cases are <see cref="TextDocumentEdit"/>, <see cref="CreateFile"/>,
/// <see cref="RenameFile"/> and <see cref="DeleteFile"/>, so a <see langword="switch"/> over a step needs no branch
/// for a case outside them.
/// </remarks>
public abstract record WorkspaceChange
{
	private protected WorkspaceChange() { }
}
