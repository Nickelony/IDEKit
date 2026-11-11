using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
#else
using ICSharpCode.AvalonEdit;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif

/// <summary>
/// Gives every line terminator of an editor's document one style, and chooses the style of the first line break of a text without one.
/// </summary>
public static class TextEditorLineTerminatorExtensions
{
	/// <summary>Replaces every line terminator of the editor's document that differs from <paramref name="style"/>.</summary>
	/// <param name="textEditor">The editor whose document is converted.</param>
	/// <param name="style">The style every line terminator takes.</param>
	/// <param name="editTarget">The target that receives the edit, or <see langword="null"/> to edit the editor's document directly.</param>
	/// <returns><see langword="true"/> when any line terminator changed; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="style"/> is <see cref="LineTerminatorStyle.Mixed"/> or <see cref="LineTerminatorStyle.None"/>.
	/// </exception>
	/// <exception cref="InvalidOperationException">
	/// The editor has no document assigned, or a supplied target's content does not match the editor's document.
	/// </exception>
	/// <remarks>
	/// <para>
	/// The conversion replaces only the line terminators, as one batch in one undo step, so the editor's own anchors keep the caret,
	/// the selection (a rectangle too) and the scroll position on their text. A caret at the end of a line stays there, and a caret at the start
	/// of the next line stays on it. A conversion that changes nothing leaves the document and its undo stack untouched.
	/// </para>
	/// <para>
	/// The engine inserts the terminator of the caret's line for a new line, or of the line before it at the end of the text, so a converted document
	/// gets the style for every new line. A document without any line terminator has nothing to convert and gets <see cref="Environment.NewLine"/>
	/// for its first new line, whichever style the host recorded for it, unless the host chose the style with <see cref="UseLineTerminator"/>.
	/// </para>
	/// </remarks>
	public static bool ConvertLineTerminators(this TextEditor textEditor, LineTerminatorStyle style, ITextEditTarget? editTarget = null)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		return TextEditorEditApplier.ApplyPlan(textEditor, snapshot => LineTerminatorPlanner.PlanConversion(snapshot, style), editTarget);
	}

	/// <summary>Makes the editor insert a chosen line terminator for the line breaks it adds to a text that has none.</summary>
	/// <param name="textEditor">The editor whose text input is followed.</param>
	/// <param name="style">The style of the inserted line breaks: LF, CRLF or lone CR.</param>
	/// <returns>A handle whose disposal ends the choice.</returns>
	/// <exception cref="ArgumentNullException"><paramref name="textEditor"/> is <see langword="null"/>.</exception>
	/// <exception cref="ArgumentException">
	/// <paramref name="style"/> is <see cref="LineTerminatorStyle.Mixed"/> or <see cref="LineTerminatorStyle.None"/>.
	/// </exception>
	/// <remarks>
	/// <para>
	/// Without a choice, the engine inserts <see cref="Environment.NewLine"/> for the first line break of a text with no line terminator, so a host
	/// that records another style for such a text sees the platform's terminator appear. With a choice, the Enter key and a paste that bring
	/// line breaks into that text insert the chosen style instead: the call replaces the terminators that the input inserted, inside the undo step
	/// of the input, so one undo removes both.
	/// </para>
	/// <para>
	/// The choice lasts as long as the editor does, until the returned handle is disposed or another call
	/// for the same editor replaces it. It holds nothing but handlers on the editor's own text area. A text that has a line terminator
	/// is not touched, because the engine then inserts the terminator of the caret's line.
	/// </para>
	/// </remarks>
	public static IDisposable UseLineTerminator(this TextEditor textEditor, LineTerminatorStyle style)
	{
		ArgumentNullException.ThrowIfNull(textEditor);
		return LineTerminatorSubscription.Start(textEditor, style);
	}
}
