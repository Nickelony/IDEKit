using Nickelony.CodeKit.Editor.Indentation;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
#else
using ICSharpCode.AvalonEdit;
using Nickelony.CodeKit.Editor.Wpf.Editing;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif

/// <summary>Converts the indentation of an editor's document between spaces and tabs without changing the text of a literal.</summary>
/// <remarks>
/// <para>
/// The conversions of <see cref="TextEditorIndentationExtensions"/> convert every line. These take an <see cref="IndentationConversionOptions"/>
/// that names the lines to leave alone, such as the lines inside a multi-line string, and the words that open a block of a language whose blocks
/// are its indentation. Each one applies the plan of <see cref="IndentationPlanner"/> as one batch in one undo step, by the rules of its counterpart,
/// and returns the plan, so a host can tell how many lines kept their whitespace and whether a block stopped the conversion.
/// </para>
/// </remarks>
public static class TextEditorIndentationConversionExtensions
{
	/// <summary>
	/// Converts the leading tabs of every line to spaces, leaving the lines of a literal alone, and makes the editor indent with spaces.
	/// </summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="options">The lines to leave alone, which the language layer names, and the blocks to protect.</param>
	/// <param name="caretMode">Where the caret and the selection go when they sit inside an indentation that the conversion replaces.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns>
	/// The plan that was applied. A refused plan changed nothing, not even the editor's options:
	/// its <see cref="IndentationConversionPlan.BlockAtRiskLineNumber"/> names the line that stopped it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The rules
	/// are those of <see cref="TextEditorIndentationExtensions.ConvertIndentationToSpaces(TextEditor, IndentationCaretMode, ITextEditTarget?)"/>,
	/// except that a literal line keeps its tabs. The editor then indents with spaces although those lines still hold tabs,
	/// and <see cref="IndentationConversionPlan.KeptLineCount"/> tells how many lines kept them.
	/// </remarks>
	public static IndentationConversionPlan ConvertIndentationToSpaces(
		this TextEditor textEditor,
		IndentationConversionOptions options,
		IndentationCaretMode caretMode = IndentationCaretMode.Anchored,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		ArgumentNullException.ThrowIfNull(options);

		IndentationConversionPlan? plan = null;

		TextEditorIndentationExtensions.ApplyConversion(
			textEditor,
			plan: snapshot => (plan = IndentationPlanner.PlanToSpaces(snapshot, textEditor.Options.IndentationSize, options)).Edits,
			caretMode,
			editTarget
		);

		if (plan is not { IsRefused: false })
			return plan ?? throw new InvalidOperationException("The conversion was not planned.");

		textEditor.Options.ConvertTabsToSpaces = true;

		return plan;
	}

	/// <summary>
	/// Converts the leading groups of spaces that fill a tab stop of every line to tabs, leaving the lines of a literal alone, and makes the editor
	/// indent with tabs.
	/// </summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="options">The lines to leave alone, which the language layer names, and the blocks to protect.</param>
	/// <param name="caretMode">Where the caret and the selection go when they sit inside an indentation that the conversion replaces.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns>
	/// The plan that was applied. A refused plan changed nothing, not even the editor's options:
	/// its <see cref="IndentationConversionPlan.BlockAtRiskLineNumber"/> names the line that stopped it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="caretMode"/> is not a member of <see cref="IndentationCaretMode"/>.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The rules
	/// are those of <see cref="TextEditorIndentationExtensions.ConvertIndentationToTabs(TextEditor, IndentationCaretMode, ITextEditTarget?)"/>,
	/// except that a literal line keeps its spaces, and that a language whose blocks are its indentation can refuse the conversion
	/// through <see cref="IndentationConversionOptions.BlockWords"/>.
	/// </remarks>
	public static IndentationConversionPlan ConvertIndentationToTabs(
		this TextEditor textEditor,
		IndentationConversionOptions options,
		IndentationCaretMode caretMode = IndentationCaretMode.Anchored,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		ArgumentNullException.ThrowIfNull(options);

		IndentationConversionPlan? plan = null;

		TextEditorIndentationExtensions.ApplyConversion(
			textEditor,
			plan: snapshot => (plan = IndentationPlanner.PlanToTabs(snapshot, textEditor.Options.IndentationSize, options)).Edits,
			caretMode,
			editTarget
		);

		if (plan is not { IsRefused: false })
			return plan ?? throw new InvalidOperationException("The conversion was not planned.");

		textEditor.Options.ConvertTabsToSpaces = false;

		return plan;
	}

	/// <summary>
	/// Gives the space indentation of every line a new number of columns per level, leaving the lines of a literal alone, and makes the editor indent
	/// with that many spaces.
	/// </summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="options">The lines to leave alone, which the language layer names.</param>
	/// <param name="currentSize">The number of spaces of one level in the document.</param>
	/// <param name="newSize">The number of spaces of one level after the conversion, which becomes the editor's indentation size.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns>The plan that was applied.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> or <paramref name="options"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="currentSize"/> or <paramref name="newSize"/> is less than or equal to zero or greater
	/// than <see cref="IndentationOperations.MaxSize"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// The rules are those of <see cref="TextEditorIndentationExtensions.ResizeIndentation(TextEditor, int, int, ITextEditTarget?)"/>,
	/// except that a literal line keeps its indentation.
	/// </remarks>
	public static IndentationConversionPlan ResizeIndentation(
		this TextEditor textEditor,
		IndentationConversionOptions options,
		int currentSize,
		int newSize,
		ITextEditTarget? editTarget = null
	)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		ArgumentNullException.ThrowIfNull(options);

		IndentationConversionPlan? plan = null;

		TextEditorEditApplier.ApplyPlan(
			textEditor,
			snapshot => (plan = IndentationPlanner.PlanResize(snapshot, currentSize, newSize, options)).Edits,
			editTarget
		);

		textEditor.Options.ConvertTabsToSpaces = true;
		textEditor.Options.IndentationSize = newSize;

		return plan ?? throw new InvalidOperationException("The conversion was not planned.");
	}
}
