using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.LanguageFeatures.Controllers.Tests;

/// <summary>
/// An editor over a string that moves its caret and selection and raises the events of the contract when a test
/// changes them.
/// </summary>
/// <remarks>
/// <para>
/// A test changes the editor through <see cref="Edit"/>, <see cref="ReplaceDocument"/> and the caret
/// and selection members, and the editor raises the event that the same change raises on a real editor.
/// A document replacement raises its event after the new text is in place, and a missing document reads as an editor
/// with no document.
/// </para>
/// <para>
/// The members that no feature test reads are inert: the viewport and the options hold fixed values, and the edit
/// target and the dispatcher throw.
/// </para>
/// </remarks>
internal sealed class FakeBufferCodeEditor(string? text) : CodeEditor
{
	private string? _text = text;
	private int _caretOffset;
	private TextRange _selection;

	public override IUiDispatcher Dispatcher => throw new NotSupportedException();

	public override bool HasDocument => _text is not null;

	public override string Text => _text ?? string.Empty;

	public override int TextLength => Text.Length;

	public override ITextEditVersionTarget EditTarget => throw new NotSupportedException();

	public override int CaretOffset
	{
		get => _caretOffset;
		set
		{
			RequireDocument();

			int offset = Math.Clamp(value, 0, TextLength);

			if (offset == _caretOffset)
				return;

			_caretOffset = offset;
			CaretMoved?.Invoke(this, EventArgs.Empty);
		}
	}

	public override TextRange Selection => _selection.Length == 0 ? new TextRange(_caretOffset, 0) : _selection;

	public override bool IsRectangularSelection => false;

	public override int LineCount => CaptureSnapshot().LineCount;

	public override int CaretLineNumber => CaptureSnapshot().GetLineByOffset(_caretOffset).LineNumber;

	public override int CaretColumnNumber => _caretOffset - CaptureSnapshot().GetLineByOffset(_caretOffset).Offset + 1;

	public override (int First, int Last)? VisibleLines => null;

	public override (double Horizontal, double Vertical) ScrollOffset { get; set; }

	public override IReadOnlyList<TextRange> FoldedRanges => [];

	public override bool InsertSpaces { get; set; }

	public override int IndentationSize { get; set; } = 4;

	public override LineTerminatorStyle? ChosenLineTerminator => null;

	public override event EventHandler? DocumentReplaced;

	public override event EventHandler? TextChanged;

	public override event EventHandler<TextEditedEventArgs>? TextEdited;

	public override event EventHandler? CaretMoved;

	public override event EventHandler? SelectionChanged;

	public override event EventHandler? ScrollChanged
	{
		add { }
		remove { }
	}

	/// <summary>
	/// Replaces <paramref name="removedLength"/> characters at <paramref name="offset"/> and raises the edit
	/// and text-change events.
	/// </summary>
	public void Edit(int offset, int removedLength, string inserted)
	{
		RequireDocument();

		_text = _text!.Remove(offset, removedLength).Insert(offset, inserted);

		TextEdited?.Invoke(this, new TextEditedEventArgs([TextChange.FromInsertedText(offset, removedLength, inserted)]));
		TextChanged?.Invoke(this, EventArgs.Empty);
	}

	/// <summary>
	/// Shows another document, or none, with the caret at its start, and raises the replacement event once the text
	/// is in place.
	/// </summary>
	public void ReplaceDocument(string? newText)
	{
		_text = newText;
		_caretOffset = 0;
		_selection = default;

		DocumentReplaced?.Invoke(this, EventArgs.Empty);
	}

	public override ITextSnapshot CaptureSnapshot()
	{
		RequireDocument();
		return new StringTextSnapshot(_text!);
	}

	public override int GetLineLength(int lineNumber) => CaptureSnapshot().GetLineByNumber(lineNumber).Length;

	public override void SetSelection(int offset, int length)
	{
		RequireDocument();

		_selection = new TextRange(offset, length);
		SelectionChanged?.Invoke(this, EventArgs.Empty);

		CaretOffset = offset + length;
	}

	public override void MoveCaret(int lineNumber, int columnNumber) => CaretOffset = CaptureSnapshot().GetLineByNumber(lineNumber).Offset + columnNumber - 1;

	public override void SelectRange(TextPositionRange range) => throw new NotSupportedException();

	public override void RevealLine(int lineNumber) { }

	public override void RevealCaret() { }

	public override void Focus() { }

	public override IDisposable UseLineTerminator(LineTerminatorStyle style) => throw new NotSupportedException();

	private void RequireDocument()
	{
		if (_text is null)
			throw new InvalidOperationException("The editor has no document assigned.");
	}
}
