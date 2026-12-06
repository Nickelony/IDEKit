using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Editor;

/// <summary>
/// One text editor in the terms of the text model, so the editor features work over it without naming an editor engine.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// Every member runs on the thread of <see cref="Dispatcher"/>, and every event is raised there.
/// </description>
/// </item>
/// <item>
/// <description>
/// An editor can show no document. Then <see cref="HasDocument"/> is <see langword="false"/>, the text is empty,
/// and an operation that needs a document throws <see cref="InvalidOperationException"/>.
/// </description>
/// </item>
/// <item>
/// <description>
/// Lines and columns are one-based, as editors count them: the column of the caret at the start of a line is <c>1</c>,
/// and the column after the last character of a line is the length of the line plus one.
/// </description>
/// </item>
/// <item>
/// <description>
/// A range of positions is a <see cref="TextPositionRange"/>, which counts lines and characters from zero.
/// </description>
/// </item>
/// <item>
/// <description>
/// A member that takes a position clamps it to the document, so a caller may pass what a user typed.
/// </description>
/// </item>
/// <item>
/// <description>
/// A binding creates the editor over its engine control, and the features take the editor instead of the control.
/// </description>
/// </item>
/// <item>
/// <description>
/// A host with a control that no binding covers derives from the class and implements every abstract member.
/// </description>
/// </item>
/// <item>
/// <description>
/// A member added after the first release is virtual with a default, so a derived class keeps compiling.
/// </description>
/// </item>
/// <item>
/// <description>
/// The extension points that draw into the engine stay bound to the engine and take its types.
/// </description>
/// </item>
/// </list>
/// </remarks>
public abstract class CodeEditor
{
	private (int Caret, TextRange Selection, double Horizontal, double Vertical)? _savedView;

	/// <summary>The dispatcher of the thread that owns the editor.</summary>
	public abstract IUiDispatcher Dispatcher { get; }

	/// <summary>Whether the editor shows a document.</summary>
	public abstract bool HasDocument { get; }

	/// <summary>The text of the document, or an empty string when the editor shows none.</summary>
	public abstract string Text { get; }

	/// <summary>The length of the text, or <c>0</c> when the editor shows no document.</summary>
	public abstract int TextLength { get; }

	/// <summary>The target that applies an edit to the document of the editor, and stamps each change of it.</summary>
	/// <remarks>
	/// One target serves the editor for its lifetime, so two stamps compare. An operation that takes a host-owned
	/// <see cref="ITextEditTarget"/> routes its edit through that target instead, and a target of a host that shows
	/// no editor stays an <see cref="ITextEditTarget"/> for that reason.
	/// </remarks>
	public abstract ITextEditVersionTarget EditTarget { get; }

	/// <summary>The zero-based offset of the caret, or <c>0</c> when the editor shows no document.</summary>
	/// <exception cref="InvalidOperationException">The setter was called while the editor has no document.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The setter received an offset outside the document.</exception>
	/// <remarks>
	/// The setter moves the caret without changing the selection, so an offset outside the selection is allowed. The
	/// getter never throws: it returns <c>0</c> without a document, like <see cref="Text"/>, <see cref="TextLength"/> and
	/// <see cref="LineCount"/>.
	/// </remarks>
	public abstract int CaretOffset { get; set; }

	/// <summary>The selected range, or an empty range at the caret when nothing is selected.</summary>
	public abstract TextRange Selection { get; }

	/// <summary>Whether the selection is a rectangle of columns and not a run of text.</summary>
	/// <remarks>
	/// A rectangle has no offset range, so <see cref="Selection"/> describes the run between its corners.
	/// </remarks>
	public abstract bool IsRectangularSelection { get; }

	/// <summary>
	/// The number of lines of the document, which is at least one; an editor without a document counts one empty line.
	/// </summary>
	public abstract int LineCount { get; }

	/// <summary>The one-based line of the caret.</summary>
	public abstract int CaretLineNumber { get; }

	/// <summary>The one-based column of the caret.</summary>
	public abstract int CaretColumnNumber { get; }

	/// <summary>The caret as a zero-based position of the text model.</summary>
	/// <remarks>
	/// The default builds the position from <see cref="CaretLineNumber"/> and <see cref="CaretColumnNumber"/>, which
	/// count from one, so a holder of a <see cref="TextPosition"/> needs no conversion by hand.
	/// </remarks>
	public virtual TextPosition Caret => new(CaretLineNumber - 1, CaretColumnNumber - 1);

	/// <summary>
	/// The first and last zero-based line the editor drew last, or <see langword="null"/> when it has not been laid
	/// out since an edit.
	/// </summary>
	public abstract (int First, int Last)? VisibleLines { get; }

	/// <summary>
	/// The distance the view is scrolled from the left edge and from the top of the text, in device-independent units.
	/// </summary>
	public abstract (double Horizontal, double Vertical) ScrollOffset { get; set; }

	/// <summary>The ranges that the folds currently hide, or an empty list when the editor has no folding.</summary>
	public abstract IReadOnlyList<TextRange> FoldedRanges { get; }

	/// <summary>
	/// Whether the editor indents with spaces, which is <see langword="false"/> when it indents with tabs.
	/// </summary>
	public abstract bool InsertSpaces { get; set; }

	/// <summary>The number of columns of one indentation step, and of one tab stop.</summary>
	public abstract int IndentationSize { get; set; }

	/// <summary>
	/// The terminator that <see cref="UseLineTerminator"/> chose for the editor,
	/// or <see langword="null"/> when none is in force.
	/// </summary>
	public abstract LineTerminator? ChosenLineTerminator { get; }

	/// <summary>Raised after the editor shows another document, or none.</summary>
	public abstract event EventHandler? DocumentReplaced;

	/// <summary>
	/// Raised after the text of the document changed, once for an edit or for a batch that was applied as one update.
	/// </summary>
	/// <remarks>
	/// <see cref="TextEdited"/> is raised for each replacement first, and this event once after the edit or the batch.
	/// </remarks>
	public abstract event EventHandler? TextChanged;

	/// <summary>
	/// Raised immediately after each replacement of the text of the document, with the replacements in the order
	/// they happened.
	/// </summary>
	/// <remarks>
	/// A batch raises this event for each of its replacements, and then <see cref="TextChanged"/> once.
	/// </remarks>
	public abstract event EventHandler<TextEditedEventArgs>? TextEdited;

	/// <summary>Raised after the caret moved.</summary>
	public abstract event EventHandler? CaretMoved;

	/// <summary>Raised after the selection changed.</summary>
	public abstract event EventHandler? SelectionChanged;

	/// <summary>Raised after the view scrolled.</summary>
	public abstract event EventHandler? ScrollChanged;

	/// <summary>
	/// Captures an immutable snapshot of the text of the document, in constant time where the engine allows.
	/// </summary>
	/// <returns>The snapshot, which later edits do not change.</returns>
	/// <exception cref="InvalidOperationException">The editor has no document.</exception>
	public abstract ITextSnapshot CaptureSnapshot();

	/// <summary>Returns the length of a line without its line terminator.</summary>
	/// <param name="lineNumber">The one-based line; a line outside the document clamps to it.</param>
	/// <returns>The number of UTF-16 code units in the line, or <c>0</c> when the editor has no document.</returns>
	public abstract int GetLineLength(int lineNumber);

	/// <summary>Returns the offset where a line starts.</summary>
	/// <param name="lineNumber">The one-based line; a line outside the document clamps to it.</param>
	/// <returns>The zero-based offset, or <c>0</c> when the editor has no document.</returns>
	/// <remarks>
	/// The default reads a snapshot, so an editor that can answer from its document overrides it.
	/// </remarks>
	public virtual int GetLineOffset(int lineNumber)
	{
		if (!HasDocument)
			return 0;

		ITextSnapshot snapshot = CaptureSnapshot();

		return snapshot.GetLineByNumber(Math.Clamp(lineNumber, 1, snapshot.LineCount)).Offset;
	}

	/// <summary>Returns the line that holds an offset.</summary>
	/// <param name="offset">The zero-based offset; an offset outside the document clamps to it.</param>
	/// <returns>The one-based line, or <c>1</c> when the editor has no document.</returns>
	/// <remarks>
	/// The default reads a snapshot, so an editor that can answer from its document overrides it.
	/// </remarks>
	public virtual int GetLineNumber(int offset) => HasDocument ? CaptureSnapshot().GetLineByOffset(Math.Clamp(offset, 0, TextLength)).LineNumber : 1;

	/// <summary>Returns a part of the text of the document.</summary>
	/// <param name="offset">The zero-based start of the part.</param>
	/// <param name="length">The length of the part.</param>
	/// <returns>The text of the part.</returns>
	/// <exception cref="InvalidOperationException">The editor has no document.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The part lies outside the document.</exception>
	/// <remarks>
	/// The default reads a snapshot, so an editor that can answer from its document overrides it.
	/// </remarks>
	public virtual string GetText(int offset, int length) => CaptureSnapshot().GetText(offset, length);

	/// <summary>Selects a range with the caret at its end.</summary>
	/// <param name="offset">The zero-based start of the range.</param>
	/// <param name="length">
	/// The length of the range, which is <c>0</c> to clear the selection and place the caret.
	/// </param>
	/// <exception cref="InvalidOperationException">The editor has no document.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The range lies outside the document.</exception>
	/// <remarks>
	/// The call neither scrolls nor takes the keyboard focus, and it throws for a range outside the document;
	/// <see cref="SelectRange"/> clamps the range and scrolls the selection into view, and <see cref="MoveCaret(int, int)"/>
	/// scrolls the caret into view.
	/// </remarks>
	public abstract void SetSelection(int offset, int length);

	/// <summary>Selects a range of the text model with the caret at its end.</summary>
	/// <param name="range">The range to select; an empty range clears the selection and places the caret.</param>
	/// <exception cref="InvalidOperationException">The editor has no document.</exception>
	/// <exception cref="ArgumentOutOfRangeException">The range lies outside the document.</exception>
	/// <remarks>
	/// The default calls <see cref="SetSelection(int, int)"/> with the offset and the length of the range, so it behaves
	/// and throws as that member does, and it neither scrolls nor takes the keyboard focus.
	/// </remarks>
	public virtual void SetSelection(TextRange range) => SetSelection(range.Offset, range.Length);

	/// <summary>
	/// Moves the caret to a position, clears the selection and scrolls the position into view,
	/// without taking the keyboard focus.
	/// </summary>
	/// <param name="lineNumber">The one-based line; a line outside the document clamps to it.</param>
	/// <param name="columnNumber">The one-based column; a column outside the line clamps to it.</param>
	/// <remarks>
	/// An editor without a document ignores the call.
	/// </remarks>
	public abstract void MoveCaret(int lineNumber, int columnNumber);

	/// <summary>
	/// Moves the caret to a position of the text model, clears the selection and scrolls the position into view,
	/// without taking the keyboard focus.
	/// </summary>
	/// <param name="position">The zero-based position; a position outside the document clamps to it.</param>
	/// <remarks>
	/// The default calls <see cref="MoveCaret(int, int)"/> with the one-based line and column, so it clamps and
	/// scrolls as that member does, and an editor without a document ignores the call.
	/// </remarks>
	public virtual void MoveCaret(TextPosition position) => MoveCaret(position.Line + 1, position.Character + 1);

	/// <summary>
	/// Selects a range with the caret at its end and scrolls the line of its start and then the caret into view,
	/// without taking the keyboard focus.
	/// </summary>
	/// <param name="range">
	/// The range to select; an endpoint outside the document clamps to it, and a reversed range selects the same text
	/// as the ordered one.
	/// </param>
	/// <remarks>
	/// An editor without a document ignores the call.
	/// </remarks>
	public abstract void SelectRange(TextPositionRange range);

	/// <summary>
	/// Scrolls a line into view, without moving the caret or the selection and without taking the keyboard focus.
	/// </summary>
	/// <param name="lineNumber">The one-based line; a line outside the document clamps to it.</param>
	public abstract void RevealLine(int lineNumber);

	/// <summary>Scrolls the caret into view, horizontally as well, without taking the keyboard focus.</summary>
	public abstract void RevealCaret();

	/// <summary>Gives the editor the keyboard focus.</summary>
	public abstract void Focus();

	/// <summary>
	/// Gives the line breaks that the editor inserts into a text with no line terminator the terminator a host chose.
	/// </summary>
	/// <param name="terminator">
	/// The terminator of the line breaks that typing and pasting insert into a text with no terminator.
	/// </param>
	/// <returns>The subscription, which ends when it is disposed; a second call replaces the first.</returns>
	/// <exception cref="ArgumentOutOfRangeException"><paramref name="terminator"/> is not a defined terminator.</exception>
	/// <remarks>
	/// <para>
	/// Without a choice, the engine inserts <see cref="Environment.NewLine"/> for the first
	/// line break of a text with no line terminator, so a host that records another terminator for such a text sees
	/// the platform's terminator appear. With a choice, the Enter key and a paste that bring line breaks into that text
	/// insert the chosen terminator instead: the call replaces the terminators that the input inserted, inside the undo step
	/// of the input, so one undo removes both.
	/// </para>
	/// <para>
	/// The choice lasts as long as the editor does, until the returned subscription is disposed
	/// or another call replaces it. A text that has a line terminator is not touched, because the engine then inserts
	/// the terminator of the caret's line.
	/// </para>
	/// </remarks>
	public abstract IDisposable UseLineTerminator(LineTerminator terminator);

	/// <summary>
	/// Remembers the caret, the selection and the scroll position for a later <see cref="RestoreView"/>.
	/// </summary>
	/// <remarks>
	/// The two members work as a pair that a mode calls around a run of <see cref="MoveCaret(int, int)"/>
	/// and <see cref="SelectRange"/> calls, so a preview that scrolled the editor leaves no trace.
	/// One saved view is kept, and a later call replaces it.
	/// </remarks>
	public virtual void SaveView() => _savedView = HasDocument ? (CaretOffset, Selection, ScrollOffset.Horizontal, ScrollOffset.Vertical) : null;

	/// <summary>Puts back what <see cref="SaveView"/> remembered, or does nothing when nothing is remembered.</summary>
	/// <remarks>
	/// An offset beyond the end of the document clamps to the end.
	/// </remarks>
	public virtual void RestoreView()
	{
		if (_savedView is not { } saved || !HasDocument)
			return;

		_savedView = null;

		int length = TextLength;
		int start = Math.Clamp(saved.Selection.Offset, 0, length);

		SetSelection(start, Math.Clamp(saved.Selection.Length, 0, length - start));

		CaretOffset = Math.Clamp(saved.Caret, 0, length);
		ScrollOffset = (saved.Horizontal, saved.Vertical);
	}
}
