using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// One change of a workspace edit that can be taken back, with the state of its file before and after it.
/// </summary>
/// <remarks>
/// Every path is the local path of a file or folder at the time of the change, because the undo reaches nothing else.
/// </remarks>
internal abstract record WorkspaceEditAction
{
	private protected WorkspaceEditAction() { }

	/// <summary>Makes the change that takes this one back, so an undo runs like a redo of the inverse changes.</summary>
	internal abstract WorkspaceEditAction Invert();
}

/// <summary>A document whose text the edit replaced.</summary>
/// <param name="WasSaved">Whether the apply wrote the document to its file, so the undo writes it again.</param>
internal sealed record TextChangeAction(
	string FilePath,
	string BeforeContent,
	string AfterContent,
	TextFileFormat? BeforeFormat,
	TextFileFormat? AfterFormat,
	bool WasSaved
) : WorkspaceEditAction
{
	/// <summary>Whether the apply wrote the document to its file, which it does after all texts changed.</summary>
	internal bool WasSaved { get; set; } = WasSaved;

	internal override WorkspaceEditAction Invert() => this with
	{
		BeforeContent = AfterContent,
		AfterContent = BeforeContent,
		BeforeFormat = AfterFormat,
		AfterFormat = BeforeFormat,
	};
}

/// <summary>A text file that a change made, which is empty when the edit created it.</summary>
/// <param name="Format">The format of the file, or <see langword="null"/> for that of a new file.</param>
internal sealed record FileCreationAction(string FilePath, string Content, TextFileFormat? Format) : WorkspaceEditAction
{
	internal override WorkspaceEditAction Invert() => new FileDeletionAction(FilePath, Content, Format);
}

internal sealed record FileRenameAction(string OldPath, string NewPath, bool IsFolder) : WorkspaceEditAction
{
	internal override WorkspaceEditAction Invert() => new FileRenameAction(NewPath, OldPath, IsFolder);
}

/// <summary>A folder that the edit made for a file, unless there is one.</summary>
internal sealed record FolderCreationAction(string FolderPath) : WorkspaceEditAction
{
	internal override WorkspaceEditAction Invert() => new FolderDeletionAction(FolderPath);
}

/// <summary>A folder that goes when nothing is left in it, and that stays otherwise.</summary>
internal sealed record FolderDeletionAction(string FolderPath) : WorkspaceEditAction
{
	internal override WorkspaceEditAction Invert() => new FolderCreationAction(FolderPath);
}

/// <summary>A text file that a change deleted, with the text and the format it held, so it can be written again.</summary>
internal sealed record FileDeletionAction(string FilePath, string Content, TextFileFormat? Format) : WorkspaceEditAction
{
	internal override WorkspaceEditAction Invert() => new FileCreationAction(FilePath, Content, Format);
}
