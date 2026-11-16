using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.TextFiles;
#if AVALONIA
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else
using System.Windows;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif // AVALONIA

/// <summary>
/// Gives the line breaks that an editor inserts into a text with no line terminator the style a host chose.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// The engine inserts the platform's terminator for the first line break of such a text, whether the user presses Enter
/// or pastes a line break.
/// </description>
/// </item>
/// <item>
/// <description>
/// The subscription watches the text input and the paste of one text area, and remembers where a text
/// with no terminator is about to change. Once the input ends, it replaces every terminator that the input inserted
/// with the chosen one.
/// </description>
/// </item>
/// <item>
/// <description>
/// The replacement runs inside the undo step of the input, so one undo removes the input together with the replacement.
/// </description>
/// </item>
/// <item>
/// <description>
/// A text that already has a terminator is left alone, because the engine then inserts the terminator
/// of the caret's line.
/// </description>
/// </item>
/// <item><description>One subscription lives for each editor, and a new one replaces the old.</description></item>
/// <item>
/// <description>
/// The engines raise no text-input event for a paste. AvalonEdit raises <c>DataObject.Pasting</c> before the paste,
/// so the subscription records the state then and converts when the dispatcher runs next, which is right
/// after the paste command.
/// </description>
/// </item>
/// <item>
/// <description>
/// AvaloniaEdit raises <c>TextPasted</c> after the paste, so the subscription
/// judges the document the paste left. A paste whose text holds every line break of the document counts as a paste
/// into a text with none, even when it replaced a selection that held the old terminators.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class LineTerminatorSubscription : IDisposable
{
	private static readonly ConditionalWeakTable<TextEditor, LineTerminatorSubscription> s_subscriptions = [];

	private readonly TextEditor _editor;
	private readonly LineTerminatorStyle _style;

	private bool _isWatching;
	private bool _isDisposed;

	private int _inputStart;
	private int _lengthBefore;
	private int _replacedLength;

	private LineTerminatorSubscription(TextEditor editor, LineTerminatorStyle style)
	{
		_editor = editor;
		_style = style;

		editor.TextArea.TextEntering += HandleTextEntering;
		editor.TextArea.TextEntered += HandleTextEntered;

#if AVALONIA
		editor.TextArea.TextPasted += HandleTextPasted;
#else
		DataObject.AddPastingHandler(editor.TextArea, HandlePasting);
#endif
	}

	/// <summary>Starts the subscription for an editor, and ends the one it had.</summary>
	/// <param name="editor">The editor whose text input the subscription follows.</param>
	/// <param name="style">The style of the line breaks the input inserts into a text with no terminator.</param>
	/// <returns>The subscription, which ends when it is disposed.</returns>
	/// <exception cref="ArgumentException">
	/// <paramref name="style"/> is <see cref="LineTerminatorStyle.Mixed"/> or <see cref="LineTerminatorStyle.None"/>.
	/// </exception>
	internal static LineTerminatorSubscription Start(TextEditor editor, LineTerminatorStyle style)
	{
		// The planner rejects a style that names no single terminator, so the check happens before the old subscription ends.
		_ = LineTerminatorPlanner.PlanConversion(new StringTextSnapshot(string.Empty), style);

		if (s_subscriptions.TryGetValue(editor, out LineTerminatorSubscription? previous))
			previous.Dispose();

		var subscription = new LineTerminatorSubscription(editor, style);

		s_subscriptions.Add(editor, subscription);

		return subscription;
	}

	/// <summary>Returns the style a host chose for an editor with <see cref="CodeEditor.UseLineTerminator"/>.</summary>
	/// <param name="editor">The editor to ask.</param>
	/// <returns>The chosen style, or <see langword="null"/> when the host made no choice.</returns>
	internal static LineTerminatorStyle? GetChosenStyle(TextEditor editor) =>
		s_subscriptions.TryGetValue(editor, out LineTerminatorSubscription? subscription) ? subscription._style : null;

	/// <summary>Stops following the text input of the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_isWatching = false;

		_editor.TextArea.TextEntering -= HandleTextEntering;
		_editor.TextArea.TextEntered -= HandleTextEntered;

#if AVALONIA
		_editor.TextArea.TextPasted -= HandleTextPasted;
#else
		DataObject.RemovePastingHandler(_editor.TextArea, HandlePasting);
#endif

		if (s_subscriptions.TryGetValue(_editor, out LineTerminatorSubscription? current) && ReferenceEquals(current, this))
			s_subscriptions.Remove(_editor);
	}

	private void HandleTextEntering(object? sender, EventArgs e) => BeginWatching();

#if AVALONIA

	private void HandleTextPasted(object? sender, TextEventArgs e)
	{
		if (_editor.Document is not { } document || e.Text.Length == 0)
			return;

		// The caret ends behind the pasted text. A document with no other terminator has one line more than the pasted text has line breaks.
		int start = _editor.TextArea.Caret.Offset - e.Text.Length;

		if (
			start < 0
			|| start + e.Text.Length > document.TextLength
			|| document.LineCount != new StringTextSnapshot(e.Text).LineCount
			|| !string.Equals(document.GetText(start, e.Text.Length), e.Text, StringComparison.Ordinal)
		)
		{
			return;
		}

		ConvertInsertedText(document, start, e.Text.Length);
	}
#else

	private void HandlePasting(object sender, DataObjectPastingEventArgs e)
	{
		BeginWatching();

		// The engine pastes right after this event, so the next turn of the dispatcher runs after the paste, and the input has then ended.
		_ = _editor.Dispatcher.BeginInvoke(DispatcherPriority.Send, new Action(() => HandleTextEntered(sender: null, EventArgs.Empty)));
	}
#endif // AVALONIA

	private void BeginWatching()
	{
		TextArea textArea = _editor.TextArea;

		_isWatching = false;

		if (textArea.Document is not { LineCount: 1 } document)
			return;

		ISegment selection = textArea.Selection.SurroundingSegment;

		_inputStart = textArea.Selection.IsEmpty ? textArea.Caret.Offset : selection.Offset;
		_replacedLength = textArea.Selection.IsEmpty ? 0 : selection.Length;
		_lengthBefore = document.TextLength;
		_isWatching = true;
	}

	private void HandleTextEntered(object? sender, EventArgs e)
	{
		if (!_isWatching || _editor.Document is not { } document)
			return;

		_isWatching = false;

		int insertedLength = document.TextLength - (_lengthBefore - _replacedLength);

		if (insertedLength <= 0 || _inputStart + insertedLength > document.TextLength)
			return;

		ConvertInsertedText(document, _inputStart, insertedLength);
	}

	private void ConvertInsertedText(TextDocument document, int start, int length)
	{
		IReadOnlyList<TextIncrementalEdit> edits = LineTerminatorPlanner.PlanConversion(
			new StringTextSnapshot(document.GetText(start, length)),
			_style
		);

		if (edits.Count == 0)
			return;

		int originalCaret = _editor.TextArea.Caret.Offset;
		int caret = originalCaret;

		// The replacements join the undo step of the input, and run from the last to the first so each offset stays valid.
		document.UndoStack.StartContinuedUndoGroup(UndoGroupDescriptor.Continuation);

		try
		{
			for (int index = edits.Count - 1; index >= 0; index--)
			{
				TextIncrementalEdit edit = edits[index];
				int offset = start + edit.Range.Offset;

				document.Replace(offset, edit.Range.Length, edit.NewText);

				if (offset + edit.Range.Length <= originalCaret)
					caret += edit.NewText.Length - edit.Range.Length;
			}
		}
		finally
		{
			document.UndoStack.EndUndoGroup();
		}

		_editor.TextArea.Caret.Offset = Math.Min(caret, document.TextLength);
	}
}
