#if AVALONIA
using AvaloniaEdit.Document;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using ICSharpCode.AvalonEdit.Document;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// The operation that a recorder pushes into the undo group of one update, so a playback of the group tells which step
/// of the history it played.
/// </summary>
/// <remarks>
/// The engine undoes and redoes the operations of a group, and the marker records which of the two it saw last.
/// A group that the engine discarded because the update changed no text, or evicted because of its size limit,
/// never flips its marker.
/// </remarks>
internal sealed class EditorUndoStep(EditorUndoRecorder recorder, long sequence) : IUndoableOperation
{
	/// <summary>
	/// The position of the marker among the markers of its recorder, which orders the groups of the engine stack
	/// from the oldest.
	/// </summary>
	internal long Sequence { get; } = sequence;

	/// <summary>
	/// Whether the engine undid the group last, which is the state of a marker that a redo has not played yet.
	/// </summary>
	internal bool IsUndone { get; private set; }

	void IUndoableOperation.Undo()
	{
		IsUndone = true;
		recorder.NoteFlipped(this);
	}

	void IUndoableOperation.Redo()
	{
		IsUndone = false;
		recorder.NoteFlipped(this);
	}
}
