using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>An entry that sets the whole text of one document, in both directions.</summary>
/// <remarks>
/// The checks of a step all run before its first entry does, so an entry that compares the text of a document needs to know
/// what the entries before it will leave there. The entry of <see cref="DocumentHistoryTracker.CreateTextEntry"/> is one,
/// and so is that of the recorder of an editor binding. A host whose own entries change the text of a document
/// implements it on them when they can stand in one group with these. Members added after 1.0 arrive as default
/// interface members.
/// </remarks>
public interface IDocumentTextChange : IUndoEntry
{
	/// <summary>The history of the document.</summary>
	UndoHistory History { get; }

	/// <summary>The text that an undo leaves.</summary>
	string BeforeText { get; }

	/// <summary>The text that a redo leaves.</summary>
	string AfterText { get; }
}
