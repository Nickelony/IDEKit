namespace Nickelony.CodeKit.Documents.Views.Coordination;

/// <summary>Classifies a change of a document that has an attached view.</summary>
/// <remarks>
/// The set can grow as the coordinator reports another change of an attached document, so a <see langword="switch"/>
/// over it keeps a default branch.
/// </remarks>
public enum AttachedDocumentChangeKind
{
	/// <summary>The first view of the document attached.</summary>
	Opened,

	/// <summary>An operation changed the text or the file format of the document.</summary>
	ContentChanged,

	/// <summary>A rename, a save-as or a folder rename gave the document another id.</summary>
	Renamed,

	/// <summary>The last view of the document detached or closed, or a delete or a stop closed it.</summary>
	Closed,

	/// <summary>A save or a conflict resolution wrote the text of the document to its file.</summary>
	/// <remarks>
	/// The snapshot is clean: its text is the text the file holds, and a content change announced that text
	/// before the save. A save that wrote nothing, because the document had no unsaved changes, raises no <see cref="Saved"/> change.
	/// A save-as raises <see cref="Renamed"/> and no save, so a server learns of its file as a rename.
	/// </remarks>
	Saved,

	/// <summary>The user changed the text of a view that holds its edits back.</summary>
	/// <remarks>
	/// The snapshot is the one the store holds, which does not carry the edit yet, and it is clean when the view holds
	/// the only copy of the typing. A collaborator that judges the document after the views published arms on it.
	/// </remarks>
	Edited,
}
