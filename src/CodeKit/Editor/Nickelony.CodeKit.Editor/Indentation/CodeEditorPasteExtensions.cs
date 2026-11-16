using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Re-indents text that was pasted into an editor.</summary>
public static class CodeEditorPasteExtensions
{
	/// <summary>Moves a pasted block of lines to the indentation of the place it was pasted at.</summary>
	/// <param name="editor">The editor whose document holds the pasted text.</param>
	/// <param name="pasted">
	/// The range of the document that the paste inserted; a range past the text is clamped to it.
	/// </param>
	/// <param name="indentationPolicy">
	/// The policy that decides the indentation of the line the paste starts on, or <see langword="null"/> for none.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the indentation of a line changed; otherwise, <see langword="false"/>,
	/// and the document and its undo stack are untouched.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The rules are those of <see cref="PasteReindentPlanner"/>, and the editor's indentation settings give
	/// the unit and the tab size. The edit is one batch, and the caret and the selection stay on their text, so a caret
	/// that ended behind the pasted text stays behind it.
	/// </para>
	/// <para>
	/// A host with its own paste command calls the method right after it inserted the text. Where the editor binding
	/// offers a subscription to the paste of the engine, it calls the method inside the undo step of the paste.
	/// </para>
	/// </remarks>
	public static bool ReindentPastedText(
		this CodeEditor editor,
		TextRange pasted,
		IIndentationPolicy? indentationPolicy = null,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		CodeEditorValidation.RequireDocument(editor);

		TextRange selection = editor.Selection;
		int caret = editor.CaretOffset;

		int[] offsets = [caret, selection.Offset, selection.EndOffset];
		int[] mapped = offsets;

		bool changed = CodeEditorEditApplier.ApplyPlan(
			editor,

			plan: snapshot =>
				PasteReindentPlanner.Plan(
					new PasteReindentRequest(
						snapshot,
						pasted,

						IndentationUnit: IndentationOperations.CreateIndentationUnit(
							convertTabsToSpaces: editor.InsertSpaces,
							editor.IndentationSize
						),

						TabSize: Math.Clamp(editor.IndentationSize, 1, IndentationOperations.MaxSize)
					)
					{
						IndentationPolicy = indentationPolicy,
					}
				),

			editTarget,
			afterApply: (_, prepared) => mapped = prepared.MapOffsets(offsets)
		);

		if (!changed)
			return false;

		int length = editor.TextLength;
		int start = Math.Min(mapped[1], length);

		editor.SetSelection(start, Math.Min(mapped[2], length) - start);
		editor.CaretOffset = Math.Min(mapped[0], length);

		return true;
	}
}
