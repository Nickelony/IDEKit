using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Formatting;

/// <summary>Runs the pass before a save over an editor's document.</summary>
public static class CodeEditorFormattingExtensions
{
	/// <summary>Brings the editor's document to the form that the options ask for, as one undo step.</summary>
	/// <param name="editor">The editor whose document is changed.</param>
	/// <param name="options">What the pass changes.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the pass changed the text; otherwise, <see langword="false"/>, and the document
	/// and its undo stack are untouched.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="editor"/> or <paramref name="options"/> is <see langword="null"/>.
	/// </exception>
	/// <exception cref="ArgumentException">
	/// <see cref="SavePassOptions.LineTerminator"/> is <see cref="LineTerminatorStyle.Mixed"/>
	/// or <see cref="LineTerminatorStyle.None"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The line of the caret and the lines that the selection
	/// ends on keep their trailing whitespace, and the caret and the selection stay on their text, also when the pass
	/// inserts the final newline behind the caret. A final newline in a text with no terminator takes the style
	/// that <see cref="CodeEditor.ChosenLineTerminator"/> names.
	/// </para>
	/// <para>
	/// A host calls the method right before it reads the text to save, so the file is written with the result.
	/// </para>
	/// </remarks>
	public static bool ApplySavePass(this CodeEditor editor, SavePassOptions options, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		ArgumentNullException.ThrowIfNull(options);

		CodeEditorValidation.ValidateDocument(editor);

		TextRange selection = editor.Selection;
		int caret = editor.CaretOffset;
		int[] carets = selection.Length == 0 ? [caret] : [caret, selection.Offset, selection.EndOffset];
		EditorSelection after = default;

		bool changed = CodeEditorEditApplier.ApplyPlan(
			editor,

			plan: snapshot =>
				SavePassPlanner.Plan(
					new SavePassRequest(snapshot, options) { CaretOffsets = carets, FallbackLineTerminator = editor.ChosenLineTerminator }
				),

			editTarget,

			afterApply: (_, prepared) =>
			{
				int[] mapped = prepared.MapOffsets(carets);
				int length = editor.TextLength;

				after = new EditorSelection(
					Math.Min(mapped[0], length),

					selection.Length == 0
						? new TextRange(Math.Min(mapped[0], length), 0)
						: TextRange.FromBounds(Math.Min(mapped[1], length), Math.Min(mapped[2], length))
				);
			}
		);

		if (!changed)
			return false;

		editor.SetSelection(after.Selection.Offset, after.Selection.Length);
		editor.CaretOffset = after.CaretOffset;

		return true;
	}
}
