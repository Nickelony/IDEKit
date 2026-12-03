using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Editing;

/// <summary>
/// Applies prepared edits to an editor and keeps its caret, selection and scroll position where the edits leave
/// them intact.
/// </summary>
/// <remarks>
/// <see cref="Apply"/> moves the caret to the end of its line where an edit replaced the caret
/// or the selection, because no exact position exists then. A rectangular selection has no offset range to restore,
/// and neither does a batch of several edits, whose offset change map lets the engine move the caret and the ends
/// of the selection past each edit, so the engine's own mapping stands for both.
/// </remarks>
internal static class ViewPreservingEditApplier
{
	internal static void Apply(CodeEditor editor, PreparedTextEdits preparedEdits, ITextEditTarget? editTarget)
	{
		var before = new EditorSelection(editor.CaretOffset, editor.Selection);
		int caretLineNumber = editor.GetLineNumber(before.CaretOffset);

		(double Horizontal, double Vertical) scrollOffset = editor.ScrollOffset;
		bool isRectangle = editor.IsRectangularSelection;

		CodeEditorEditApplier.ApplyPreparedEdits(editor, preparedEdits, editTarget);

		// SetSelection would replace a rectangle with a stream selection, so the corners the engine moved stay. A batch of several
		// edits keeps the selection whole when an edit lies inside it, which the mapper would take for a replaced selection.
		if (!isRectangle && preparedEdits.Operations.Count == 1)
		{
			EditorSelection after = EditorSelectionMapper.Map(edits: preparedEdits, before, caretLineNumber, editedText: editor.CaptureSnapshot());

			editor.SetSelection(after.Selection.Offset, after.Selection.Length);
			editor.CaretOffset = after.CaretOffset;
		}

		editor.ScrollOffset = scrollOffset;
	}
}
