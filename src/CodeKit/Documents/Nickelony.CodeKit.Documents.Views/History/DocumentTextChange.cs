using Nickelony.Toolkit.LocalPaths;
using Nickelony.Toolkit.Undo;

namespace Nickelony.CodeKit.Documents.Views.History;

/// <summary>
/// A change of the text of a document that an edit or an entry makes now, from before the store takes the text.
/// </summary>
/// <remarks>
/// A view can open the document or close at any moment of it. The text that the change leaves is no change of another
/// program for a view that opens. The recorder of a view that shows the document records the change while the store
/// refreshes the view, and only then, so whoever makes the change asks <see cref="IsRecorded"/> afterward and records the
/// change itself when no recorder did.
/// </remarks>
internal sealed class DocumentTextChange(
	DocumentHistoryTracker histories,
	DocumentUri documentUri,
	UndoHistory? history,
	DocumentSnapshot? before,
	string text
) : IDisposable
{
	/// <summary>The history of the document, or <see langword="null"/> when it had none as the change began.</summary>
	internal UndoHistory? History => history;

	/// <summary>The document before the change, or <see langword="null"/> when the store did not track it.</summary>
	internal DocumentSnapshot? Before => before;

	/// <summary>The text that the change leaves.</summary>
	internal string Text => text;

	/// <summary>Whether the recorder of a view recorded the change.</summary>
	internal bool IsRecorded { get; set; }

	/// <summary>Notes that the store took the text, so the history knows what the document holds.</summary>
	internal void Complete() => histories.NoteText(documentUri, text);

	/// <inheritdoc/>
	public void Dispose() => histories.EndTextChange(this);
}
