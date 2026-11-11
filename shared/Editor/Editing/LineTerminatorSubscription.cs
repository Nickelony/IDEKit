using System.Runtime.CompilerServices;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
#endif

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Editing;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Editing;

#endif

/// <summary>Gives the line breaks that an editor inserts into a text with no line terminator the style a host chose.</summary>
/// <remarks>
/// <para>
/// The engine inserts the platform's terminator for the first line break of such a text, whether the user presses Enter or pastes a line break.
/// The subscription watches the text input of one text area, remembers where a text with no terminator is about to change, and once the input ends
/// replaces every terminator that the input inserted with the chosen one. It does so inside the undo step of the input, so one undo removes the input
/// together with the replacement.
/// </para>
/// <para>
/// A text that already has a terminator is left alone, because the engine then inserts the terminator of the caret's line. One subscription lives
/// for each editor, and a new one replaces the old.
/// </para>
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

	/// <summary>Stops following the text input of the editor.</summary>
	public void Dispose()
	{
		if (_isDisposed)
			return;

		_isDisposed = true;
		_isWatching = false;

		_editor.TextArea.TextEntering -= HandleTextEntering;
		_editor.TextArea.TextEntered -= HandleTextEntered;

		if (s_subscriptions.TryGetValue(_editor, out LineTerminatorSubscription? current) && ReferenceEquals(current, this))
			s_subscriptions.Remove(_editor);
	}

	private void HandleTextEntering(object? sender, EventArgs e)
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

		IReadOnlyList<TextIncrementalEdit> edits = LineTerminatorPlanner.PlanConversion(
			new StringTextSnapshot(document.GetText(_inputStart, insertedLength)),
			_style
		);

		if (edits.Count == 0)
			return;

		int originalCaret = _editor.TextArea.Caret.Offset;
		int caret = originalCaret;

		// The replacements join the undo step of the input, and run from the last to the first so each offset stays valid.
		document.UndoStack.StartContinuedUndoGroup();

		try
		{
			for (int index = edits.Count - 1; index >= 0; index--)
			{
				TextIncrementalEdit edit = edits[index];
				int offset = _inputStart + edit.Range.Offset;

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
