using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.LineEditing;

/// <summary>Applies a line command of <see cref="LineEditKind"/> to an editor's selection.</summary>
/// <remarks>
/// <para>
/// The rules are those of <see cref="LineEditPlanner"/>. A command is one undo step, and the editor's own anchors
/// keep the folds, bookmarks and markers of the text that stays in place. A collapsed fold of the editor's folding
/// manager counts as one line.
/// </para>
/// <para>
/// The command acts on the stream selection; the caret and the selection come
/// back as the planner placed them, and the view scrolls to the caret.
/// </para>
/// </remarks>
public static class CodeEditorLineEditingExtensions
{
	/// <summary>Applies a line command to the editor's selection and caret.</summary>
	/// <param name="editor">The editor whose document is edited.</param>
	/// <param name="kind">The command to apply.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <param name="indentationPolicy">
	/// The policy that indents a line that <see cref="LineEditKind.InsertLineBelow"/>
	/// or <see cref="LineEditKind.InsertLineAbove"/> starts, or <see langword="null"/> to give the new line
	/// the indentation of the line beside it. The indentation settings of the editor give the unit.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the command changed the text; otherwise, <see langword="false"/>, and the document
	/// and its undo stack are untouched.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="kind"/> is not a member of <see cref="LineEditKind"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The caret and the selection are restored after the edit, so a supplied target must apply the edit synchronously
	/// within the call.
	/// </remarks>
	public static bool ApplyLineEdit(
		this CodeEditor editor,
		LineEditKind kind,
		ITextEditTarget? editTarget = null,
		IIndentationPolicy? indentationPolicy = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		CodeEditorValidation.RequireDocument(editor);

		var before = new EditorSelection(editor.CaretOffset, editor.Selection);

		IReadOnlyList<TextRange> folds = editor.FoldedRanges;
		EditorSelection after = default;

		bool changed = CodeEditorEditApplier.ApplyPlan(
			editor,

			snapshot =>
			{
				var request = new LineEditRequest(snapshot, before, kind)
				{
					FoldedRanges = folds,
					FallbackTerminator = editor.ChosenLineTerminator,
					IndentationPolicy = indentationPolicy,
					IndentationUnit = IndentationOperations.CreateIndentationUnit(convertTabsToSpaces: editor.InsertSpaces, editor.IndentationSize),
				};

				if (!LineEditPlanner.TryPlan(request, out LineEditPlan plan))
					return [];

				after = plan.Selection;

				return plan.Edits;
			},

			editTarget
		);

		if (!changed)
			return false;

		int length = editor.TextLength;
		int start = Math.Clamp(after.Selection.Offset, 0, length);

		editor.SetSelection(start, Math.Clamp(after.Selection.Length, 0, length - start));
		editor.CaretOffset = Math.Clamp(after.CaretOffset, 0, length);
		editor.RevealCaret();

		return true;
	}
}
