using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using Avalonia;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using System.Windows;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif

/// <summary>Detects the indentation of an editor's document and converts it between spaces and tabs.</summary>
/// <remarks>
/// <para>
/// Each conversion replaces only the leading whitespace of the lines that change, as one batch in one undo step, so the editor's
/// own anchors keep the caret, the selection (a rectangle too) and the scroll position on their text. A position inside a replaced indentation
/// lands where the engine maps it, at an end of the new indentation, unless the call asks for <see cref="IndentationCaretMode.VisualColumn"/>,
/// which keeps its column. The conversion then sets <see cref="TextEditorOptions.ConvertTabsToSpaces"/> to match the text, and a resize
/// also sets <see cref="TextEditorOptions.IndentationSize"/>. The options are not part of the undo step, so undoing a conversion restores the text
/// and keeps the options.
/// </para>
/// <para>
/// A conversion that changes nothing leaves the document and its undo stack untouched but still sets the options. An optional edit target routes
/// the batch through a host-owned <see cref="ITextEditTarget"/> that holds the same content as the editor.
/// </para>
/// </remarks>
public static class TextEditorIndentationExtensions
{
	/// <summary>Converts the leading tabs of every line to spaces, and makes the editor indent with spaces.</summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// Each tab advances to the next tab stop of <see cref="TextEditorOptions.IndentationSize"/> columns,
	/// so the indentation keeps its width, and a tab after the first other character of a line stays.
	/// The rules are those of <see cref="WhitespaceOperations.ConvertIndentationToSpaces"/>.
	/// </remarks>
	public static bool ConvertIndentationToSpaces(this TextEditor textEditor, ITextEditTarget? editTarget) =>
		ConvertIndentationToSpaces(textEditor, IndentationCaretMode.Anchored, editTarget);

	/// <inheritdoc cref="ConvertIndentationToSpaces(TextEditor, ITextEditTarget?)"/>
	public static bool ConvertIndentationToSpaces(this TextEditor textEditor) => ConvertIndentationToSpaces(textEditor, editTarget: null);

	/// <summary>Converts the leading tabs of every line to spaces, and makes the editor indent with spaces, placing the caret as asked.</summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="caretMode">Where the caret and the selection go when they sit inside an indentation that the conversion replaces.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// <see cref="IndentationCaretMode.VisualColumn"/> keeps the visual column of a caret or a selection end that sits in a replaced indentation,
	/// by the rules of <see cref="IndentationCaretMapper"/>. It sets the selection after the edit, so a supplied target must apply the edit
	/// before it returns; a rectangular selection stays as the engine's anchors leave it. The rules of the conversion are those of the overload
	/// that takes no mode.
	/// </remarks>
	public static bool ConvertIndentationToSpaces(this TextEditor textEditor, IndentationCaretMode caretMode, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(textEditor);

		bool changed = ApplyConversion(
			textEditor,
			plan: snapshot => IndentationPlanner.PlanToSpaces(snapshot, textEditor.Options.IndentationSize),
			caretMode,
			editTarget
		);

		textEditor.Options.ConvertTabsToSpaces = true;

		return changed;
	}

	/// <summary>Converts the leading groups of spaces that fill a tab stop of every line to tabs, and makes the editor indent with tabs.</summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The tab stops are <see cref="TextEditorOptions.IndentationSize"/> columns apart, and the rules
	/// are those of <see cref="WhitespaceOperations.ConvertIndentationToTabs"/>.
	/// </remarks>
	public static bool ConvertIndentationToTabs(this TextEditor textEditor, ITextEditTarget? editTarget) =>
		ConvertIndentationToTabs(textEditor, IndentationCaretMode.Anchored, editTarget);

	/// <inheritdoc cref="ConvertIndentationToTabs(TextEditor, ITextEditTarget?)"/>
	public static bool ConvertIndentationToTabs(this TextEditor textEditor) => ConvertIndentationToTabs(textEditor, editTarget: null);

	/// <summary>
	/// Converts the leading groups of spaces that fill a tab stop of every line to tabs, and makes the editor indent with tabs, placing the caret
	/// as asked.
	/// </summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="caretMode">Where the caret and the selection go when they sit inside an indentation that the conversion replaces.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The caret rules are those of <see cref="ConvertIndentationToSpaces(TextEditor, IndentationCaretMode, ITextEditTarget?)"/>, and the conversion
	/// rules are those of the overload that takes no mode.
	/// </remarks>
	public static bool ConvertIndentationToTabs(this TextEditor textEditor, IndentationCaretMode caretMode, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(textEditor);

		bool changed = ApplyConversion(
			textEditor,
			plan: snapshot => IndentationPlanner.PlanToTabs(snapshot, textEditor.Options.IndentationSize),
			caretMode,
			editTarget
		);

		textEditor.Options.ConvertTabsToSpaces = false;

		return changed;
	}

	/// <summary>
	/// Gives the space indentation of every line a new number of columns per level, and makes the editor indent with that many spaces.
	/// </summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="currentSize">The number of spaces of one level in the document.</param>
	/// <param name="newSize">The number of spaces of one level after the conversion, which becomes the editor's indentation size.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns><see langword="true"/> when any line changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="currentSize"/> or <paramref name="newSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The rules are those of <see cref="WhitespaceOperations.ResizeIndentation"/>: a line with a tab in its indentation stays, and a remainder
	/// that is not a whole level is kept.
	/// </remarks>
	public static bool ResizeIndentation(this TextEditor textEditor, int currentSize, int newSize, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(textEditor);

		bool changed = TextEditorEditApplier.ApplyPlan(
			textEditor,
			snapshot => IndentationPlanner.PlanResize(snapshot, currentSize, newSize),
			editTarget
		);

		textEditor.Options.ConvertTabsToSpaces = true;
		textEditor.Options.IndentationSize = newSize;

		return changed;
	}

	/// <summary>Detects the indentation that the document uses and sets the editor's options to it.</summary>
	/// <param name="textEditor">The editor whose document is inspected and whose options are set.</param>
	/// <param name="defaultInsertSpaces">The style to use when the document does not show one.</param>
	/// <param name="defaultSize">The size to use when the document does not show one.</param>
	/// <returns>What the document showed, with a flag for each half that it did not show and the default supplied.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="defaultSize"/> is less than or equal to zero or greater than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">The editor has no document assigned.</exception>
	/// <remarks>
	/// The call copies the lines that <see cref="IndentationDetector"/> reads, up to <see cref="IndentationDetector.MaxScannedLineCount"/>,
	/// and not the rest of the document. It sets <see cref="TextEditorOptions.ConvertTabsToSpaces"/>
	/// and <see cref="TextEditorOptions.IndentationSize"/> and leaves the text alone.
	/// </remarks>
	public static IndentationDetection DetectIndentation(this TextEditor textEditor, bool defaultInsertSpaces, int defaultSize)
	{
		ArgumentNullException.ThrowIfNull(textEditor);

		TextDocument document = TextEditorValidation.RequireDocument(textEditor);

		int end =
			document.LineCount > IndentationDetector.MaxScannedLineCount
				? document.GetLineByNumber(IndentationDetector.MaxScannedLineCount + 1).Offset
				: document.TextLength;

		IndentationDetection detection = IndentationDetector.Detect(document.GetText(0, end), defaultInsertSpaces, defaultSize);

		textEditor.Options.ConvertTabsToSpaces = detection.InsertSpaces;
		textEditor.Options.IndentationSize = detection.Size;

		return detection;
	}

	private static bool ApplyConversion(
		TextEditor textEditor,
		Func<ITextSnapshot, IReadOnlyList<TextIncrementalEdit>> plan,
		IndentationCaretMode caretMode,
		ITextEditTarget? editTarget
	)
	{
		if (!Enum.IsDefined(caretMode))
			throw new ArgumentOutOfRangeException(nameof(caretMode), caretMode, "The caret mode is not a member of IndentationCaretMode.");

		if (caretMode == IndentationCaretMode.Anchored || textEditor.TextArea.Selection is RectangleSelection)
			return TextEditorEditApplier.ApplyPlan(textEditor, plan, editTarget);

		int size = textEditor.Options.IndentationSize;
		int caret = textEditor.CaretOffset;
		int selectionStart = textEditor.SelectionStart;
		int selectionEnd = selectionStart + textEditor.SelectionLength;

		Vector scrollOffset = textEditor.TextArea.TextView.ScrollOffset;

		return TextEditorEditApplier.ApplyPlan(
			textEditor,
			plan,
			editTarget,

			afterApply: (snapshot, edits) =>
			{
				int start = IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: selectionStart, indentationSize: size);
				int end = IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: selectionEnd, indentationSize: size);

				// Select puts the caret at the end of the selection, so a selection made backwards gets its caret back afterwards.
				textEditor.Select(start, end - start);
				textEditor.CaretOffset = IndentationCaretMapper.MapOffset(edits, before: snapshot, offset: caret, indentationSize: size);

				ScrollOffsetRestorer.Restore(textEditor, scrollOffset.X, scrollOffset.Y);
			}
		);
	}
}
