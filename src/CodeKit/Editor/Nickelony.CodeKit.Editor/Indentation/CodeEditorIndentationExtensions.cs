using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>Detects the indentation of an editor's document and converts it between spaces and tabs.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Each conversion replaces only the leading whitespace of the lines that change, as one batch in one undo step,
/// so the editor's own anchors keep the caret, the selection (a rectangle too), and the scroll position on their text.
/// </description>
/// </item>
/// <item>
/// <description>
/// A position inside a replaced indentation lands where the engine maps it, at an end of the new indentation,
/// unless the call asks for <see cref="IndentationCaretMode.VisualColumn"/>, which keeps its column.
/// </description>
/// </item>
/// <item>
/// <description>
/// The conversion then sets <see cref="CodeEditor.InsertSpaces"/> to match the text,
/// and a resize also sets <see cref="CodeEditor.IndentationSize"/>. The options are not part of the undo step,
/// so undoing a conversion restores the text and keeps the options.
/// </description>
/// </item>
/// <item>
/// <description>
/// A conversion that changes nothing leaves the document and its undo stack untouched but still sets the options.
/// </description>
/// </item>
/// <item>
/// <description>
/// An optional edit target routes the batch through a host-owned <see cref="ITextEditTarget"/> that holds
/// the same content as the editor.
/// </description>
/// </item>
/// <item>
/// <description>
/// These conversions rewrite every line, so a text with a multi-line string
/// converts through <see cref="CodeEditorIndentationConversionExtensions"/>, which leaves the text of the literal.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class CodeEditorIndentationExtensions
{
	/// <summary>Converts the leading tabs of every line to spaces, and makes the editor indent with spaces.</summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="caretMode">
	/// Where the caret and the selection go when they sit inside an indentation that the conversion replaces.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Each tab advances to the next tab stop of <see cref="CodeEditor.IndentationSize"/> columns,
	/// so the indentation keeps its width, and a tab after the first other character of a line stays.
	/// The rules are those of <see cref="WhitespaceOperations.ConvertIndentationToSpaces"/>.
	/// </para>
	/// <para>
	/// <see cref="IndentationCaretMode.VisualColumn"/> keeps the visual column of a caret or a selection end
	/// that sits in a replaced indentation, by the rules of <see cref="IndentationCaretMapper"/>. It sets the selection
	/// after the edit, so a supplied target must apply the edit before it returns; a rectangular selection stays
	/// as the engine's anchors leave it.
	/// </para>
	/// </remarks>
	public static bool ConvertIndentationToSpaces(
		this CodeEditor editor,
		IndentationCaretMode caretMode = IndentationCaretMode.Anchored,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		bool changed = ApplyConversion(
			editor,
			plan: snapshot => IndentationConversionPlanner.PlanToSpaces(snapshot, editor.IndentationSize),
			caretMode,
			editTarget
		);

		editor.InsertSpaces = true;

		return changed;
	}

	/// <summary>
	/// Converts the leading groups of spaces that fill a tab stop of every line to tabs, and makes the editor indent
	/// with tabs.
	/// </summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="caretMode">
	/// Where the caret and the selection go when they sit inside an indentation that the conversion replaces.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The tab stops are <see cref="CodeEditor.IndentationSize"/> columns apart,
	/// and the rules are those of <see cref="WhitespaceOperations.ConvertIndentationToTabs"/>. The caret rules
	/// are those of <see cref="ConvertIndentationToSpaces(CodeEditor, IndentationCaretMode, ITextEditTarget?)"/>.
	/// </remarks>
	public static bool ConvertIndentationToTabs(
		this CodeEditor editor,
		IndentationCaretMode caretMode = IndentationCaretMode.Anchored,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		bool changed = ApplyConversion(
			editor,
			plan: snapshot => IndentationConversionPlanner.PlanToTabs(snapshot, editor.IndentationSize),
			caretMode,
			editTarget
		);

		editor.InsertSpaces = false;

		return changed;
	}

	/// <summary>
	/// Gives the space indentation of every line a new number of columns per level, and makes the editor indent
	/// with that many spaces.
	/// </summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="currentSize">The number of spaces of one level in the document.</param>
	/// <param name="newSize">
	/// The number of spaces of one level after the conversion, which becomes the editor's indentation size.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="currentSize"/> or <paramref name="newSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The rules are those of <see cref="WhitespaceOperations.ResizeIndentation"/>: a line with a tab
	/// in its indentation stays, and a remainder that is not a whole level is kept.
	/// </remarks>
	public static bool ResizeIndentation(this CodeEditor editor, int currentSize, int newSize, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);

		bool changed = CodeEditorEditApplier.ApplyPlan(editor, snapshot => IndentationConversionPlanner.PlanResize(snapshot, currentSize, newSize), editTarget);

		editor.InsertSpaces = true;
		editor.IndentationSize = newSize;

		return changed;
	}

	/// <summary>Detects the indentation that the document uses and sets the editor's options to it.</summary>
	/// <param name="editor">The editor whose document is inspected and whose options are set.</param>
	/// <param name="defaultInsertSpaces">The style to use when the document does not show one.</param>
	/// <param name="defaultSize">The size to use when the document does not show one.</param>
	/// <returns>
	/// What the document showed, with a flag for each half that it did not show and the default supplied.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="defaultSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// The call copies the lines that <see cref="IndentationDetector"/> reads,
	/// up to <see cref="IndentationDetector.MaxScannedLines"/>, and not the rest of the document.
	/// It sets <see cref="CodeEditor.InsertSpaces"/> and <see cref="CodeEditor.IndentationSize"/> and leaves
	/// the text alone.
	/// </remarks>
	public static IndentationDetection ApplyDetectedIndentation(this CodeEditor editor, bool defaultInsertSpaces, int defaultSize)
	{
		ArgumentNullException.ThrowIfNull(editor);

		CodeEditorValidation.ValidateDocument(editor);

		int end =
			editor.LineCount > IndentationDetector.MaxScannedLines
				? editor.GetLineOffset(IndentationDetector.MaxScannedLines + 1)
				: editor.TextLength;

		IndentationDetection detection = IndentationDetector.Detect(editor.GetText(0, end), defaultInsertSpaces, defaultSize);

		editor.InsertSpaces = detection.InsertSpaces;
		editor.IndentationSize = detection.Size;

		return detection;
	}

	internal static bool ApplyConversion(
		CodeEditor editor,
		Func<ITextSnapshot, IReadOnlyList<TextIncrementalEdit>> plan,
		IndentationCaretMode caretMode,
		ITextEditTarget? editTarget
	)
	{
		if (!Enum.IsDefined(caretMode))
			throw new ArgumentOutOfRangeException(nameof(caretMode), caretMode, "The caret mode is not a member of IndentationCaretMode.");

		if (caretMode == IndentationCaretMode.Anchored || editor.IsRectangularSelection)
			return CodeEditorEditApplier.ApplyPlan(editor, plan, editTarget);

		int size = editor.IndentationSize;
		int caret = editor.CaretOffset;
		int selectionStart = editor.Selection.Offset;
		int selectionEnd = editor.Selection.EndOffset;

		(double Horizontal, double Vertical) scrollOffset = editor.ScrollOffset;

		return CodeEditorEditApplier.ApplyPlan(
			editor,
			plan,
			editTarget,

			afterApply: (snapshot, edits) =>
			{
				int start = IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: selectionStart, indentationSize: size);
				int end = IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: selectionEnd, indentationSize: size);

				// SetSelection puts the caret at the end of the selection, so a selection made backwards gets its caret back afterwards.
				editor.SetSelection(start, end - start);
				editor.CaretOffset = IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: caret, indentationSize: size);

				editor.ScrollOffset = scrollOffset;
			}
		);
	}
}
