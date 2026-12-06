using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor.Editing;

/// <summary>Gives every line terminator of an editor's document one terminator.</summary>
public static class CodeEditorLineTerminatorExtensions
{
	/// <summary>
	/// Replaces every line terminator of the editor's document that differs from <paramref name="terminator"/>. A text with no line
	/// terminator has nothing to convert, so the call returns <see langword="false"/>; a host records the terminator for its first
	/// line break with <see cref="CodeEditor.UseLineTerminator"/>.
	/// </summary>
	/// <param name="editor">The editor whose document is converted.</param>
	/// <param name="terminator">The terminator every line terminator takes.</param>
	/// <param name="editTarget">
	/// The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.
	/// </param>
	/// <returns><see langword="true"/> when any line terminator changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="editor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="terminator"/> is not a defined terminator.</exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The conversion replaces only the line terminators, as one batch in one undo step, so the editor's own anchors
	/// keep the caret, the selection (a rectangle too) and the scroll position on their text. A caret at the end
	/// of a line stays there, and a caret at the start of the next line stays on it. A conversion that changes
	/// nothing leaves the document and its undo stack untouched.
	/// </para>
	/// <para>
	/// The engine takes the terminator for a new line from the caret's line, or from the line before it at the end
	/// of the text, so a converted document gets the terminator for every new line. A document with no line terminator gets
	/// <see cref="Environment.NewLine"/> for its first new line, whichever terminator the host recorded, unless the host
	/// chose one with <see cref="CodeEditor.UseLineTerminator"/>.
	/// </para>
	/// </remarks>
	public static bool ConvertLineTerminators(this CodeEditor editor, LineTerminator terminator, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(editor);
		return CodeEditorEditApplier.ApplyPlan(editor, snapshot => LineTerminatorPlanner.PlanConversion(snapshot, terminator), editTarget);
	}
}
