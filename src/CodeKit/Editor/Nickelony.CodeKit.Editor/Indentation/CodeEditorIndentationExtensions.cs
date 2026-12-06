using Nickelony.CodeKit.Editor.Editing;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;

namespace Nickelony.CodeKit.Editor.Indentation;

/// <summary>
/// Converts the indentation of an editor's document between spaces and tabs, detects it, and re-indents pasted text.
/// </summary>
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
/// A position inside a replaced indentation keeps its visual column by default, clamped to the width of the new
/// indentation, which <see cref="IndentationCaretMode.VisualColumn"/> names; <see cref="IndentationCaretMode.Anchored"/>
/// leaves it where the engine maps it, at an end of the new indentation.
/// </description>
/// </item>
/// <item>
/// <description>
/// The conversion then sets <see cref="CodeEditor.InsertSpaces"/> to match the text,
/// and a resize also sets <see cref="CodeEditor.IndentationSize"/>. The options are not part of the undo step,
/// so undoing a conversion restores the text and keeps the options. A conversion that a block refuses changes neither
/// the text nor the options.
/// </description>
/// </item>
/// <item>
/// <description>
/// A conversion that changes nothing leaves the document and its undo stack untouched but still sets the options.
/// </description>
/// </item>
/// <item>
/// <description>
/// Each conversion returns the <see cref="IndentationConversionPlan"/> that it applied, so a host can tell how many
/// lines changed (<see cref="IndentationConversionPlan.Edits"/>), how many lines kept their whitespace
/// (<see cref="IndentationConversionPlan.KeptLineCount"/>) and whether a block stopped it
/// (<see cref="IndentationConversionPlan.BlockAtRiskLineNumber"/>).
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
/// A text with a multi-line string converts through the <see cref="IndentationConversionOptions"/> that name the
/// lines of the literal, which a conversion leaves as they are; without options every line converts.
/// </description>
/// </item>
/// </list>
/// </remarks>
public static class CodeEditorIndentationExtensions
{
	/// <summary>
	/// Converts the leading tabs of every line to spaces, leaving the lines of a literal alone, and makes the editor
	/// indent with spaces.
	/// </summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="options">
	/// The lines to leave alone, which the language layer names, and the blocks to protect, or <see langword="null"/> for
	/// <see cref="IndentationConversionOptions.Default"/>, which converts every line and checks no block.
	/// </param>
	/// <param name="caretMode">
	/// Where the caret and the selection go when they sit inside an indentation that the conversion replaces.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// The plan that was applied, whose <see cref="IndentationConversionPlan.Edits"/> is empty when no line changed.
	/// A refused plan changed nothing, not even the editor's options: its
	/// <see cref="IndentationConversionPlan.BlockAtRiskLineNumber"/> names the line that stopped it.
	/// </returns>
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
	/// The rules are those of <see cref="WhitespaceOperations.ConvertIndentationToSpaces"/>, except that a literal line
	/// keeps its tabs. The editor then indents with spaces although those lines still hold tabs.
	/// </para>
	/// <para>
	/// <see cref="IndentationCaretMode.VisualColumn"/> keeps the visual column of a caret or a selection end
	/// that sits in a replaced indentation, by the rules of <see cref="IndentationCaretMapper"/>. It sets the selection
	/// after the edit, so a supplied target must apply the edit before it returns; a rectangular selection stays
	/// as the engine's anchors leave it.
	/// </para>
	/// </remarks>
	public static IndentationConversionPlan ConvertIndentationToSpaces(
		this CodeEditor editor,
		IndentationConversionOptions? options = null,
		IndentationCaretMode caretMode = IndentationCaretMode.VisualColumn,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		IndentationConversionOptions conversionOptions = options ?? IndentationConversionOptions.Default;
		IndentationConversionPlan? plan = null;

		ApplyConversion(
			editor,
			plan: snapshot => (plan = IndentationConversionPlanner.PlanToSpaces(snapshot, editor.IndentationSize, conversionOptions)).Edits,
			caretMode,
			editTarget
		);

		if (plan is not { IsRefused: false })
			return plan ?? throw new InvalidOperationException("The conversion was not planned.");

		editor.InsertSpaces = true;

		return plan;
	}

	/// <summary>
	/// Converts the leading groups of spaces that fill a tab stop of every line to tabs, leaving the lines
	/// of a literal alone, and makes the editor indent with tabs.
	/// </summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="options">
	/// The lines to leave alone, which the language layer names, and the blocks to protect, or <see langword="null"/> for
	/// <see cref="IndentationConversionOptions.Default"/>, which converts every line and checks no block.
	/// </param>
	/// <param name="caretMode">
	/// Where the caret and the selection go when they sit inside an indentation that the conversion replaces.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// The plan that was applied, whose <see cref="IndentationConversionPlan.Edits"/> is empty when no line changed.
	/// A refused plan changed nothing, not even the editor's options: its
	/// <see cref="IndentationConversionPlan.BlockAtRiskLineNumber"/> names the line that stopped it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The tab stops are <see cref="CodeEditor.IndentationSize"/> columns apart,
	/// and the rules are those of <see cref="WhitespaceOperations.ConvertIndentationToTabs"/>, except that a literal line
	/// keeps its spaces, and that a language whose blocks are its indentation can refuse the conversion through
	/// <see cref="IndentationConversionOptions.BlockWords"/>. The caret rules are those of
	/// <see cref="ConvertIndentationToSpaces(CodeEditor, IndentationConversionOptions?, IndentationCaretMode, ITextEditTarget?)"/>.
	/// </remarks>
	public static IndentationConversionPlan ConvertIndentationToTabs(
		this CodeEditor editor,
		IndentationConversionOptions? options = null,
		IndentationCaretMode caretMode = IndentationCaretMode.VisualColumn,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		IndentationConversionOptions conversionOptions = options ?? IndentationConversionOptions.Default;
		IndentationConversionPlan? plan = null;

		ApplyConversion(
			editor,
			plan: snapshot => (plan = IndentationConversionPlanner.PlanToTabs(snapshot, editor.IndentationSize, conversionOptions)).Edits,
			caretMode,
			editTarget
		);

		if (plan is not { IsRefused: false })
			return plan ?? throw new InvalidOperationException("The conversion was not planned.");

		editor.InsertSpaces = false;

		return plan;
	}

	/// <summary>
	/// Gives the space indentation of every line a new number of columns per level, leaving the lines
	/// of a literal alone, and makes the editor indent with that many spaces.
	/// </summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="currentSize">The number of spaces of one level in the document.</param>
	/// <param name="newSize">
	/// The number of spaces of one level after the conversion, which becomes the editor's indentation size.
	/// </param>
	/// <param name="options">
	/// The lines to leave alone, which the language layer names, or <see langword="null"/> for
	/// <see cref="IndentationConversionOptions.Default"/>; <see cref="IndentationConversionOptions.BlockWords"/> does not
	/// apply to a resize.
	/// </param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns>
	/// The plan that was applied, whose <see cref="IndentationConversionPlan.Edits"/> is empty when no line changed.
	/// </returns>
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
	/// in its indentation stays, and a remainder that is not a whole level is kept, and so is a literal line.
	/// </remarks>
	public static IndentationConversionPlan ResizeIndentation(
		this CodeEditor editor,
		int currentSize,
		int newSize,
		IndentationConversionOptions? options = null,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(editor);

		IndentationConversionOptions conversionOptions = options ?? IndentationConversionOptions.Default;
		IndentationConversionPlan? plan = null;

		CodeEditorEditApplier.ApplyPlan(
			editor,
			snapshot => (plan = IndentationConversionPlanner.PlanResize(snapshot, currentSize, newSize, conversionOptions)).Edits,
			editTarget
		);

		editor.InsertSpaces = true;
		editor.IndentationSize = newSize;

		return plan ?? throw new InvalidOperationException("The conversion was not planned.");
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

		CodeEditorValidation.ValidateDocument(editor);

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
							insertSpaces: editor.InsertSpaces,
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

	private static bool ApplyConversion(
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
