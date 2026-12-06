using Nickelony.CodeKit.Editor;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
using Nickelony.Toolkit.TextFiles;

namespace Nickelony.CodeKit.Testing;

/// <summary>
/// An editor over lines of given lengths that keeps a caret and a log of the navigation calls a feature made.
/// </summary>
/// <remarks>
/// <para>
/// The text is each line as a run of <c>x</c> characters, and the lines are separated by <c>\n</c>. A move puts
/// the caret where it is told, and saving and restoring the view keep the caret of the moment of the save, so a test
/// reads where the caret is and whether the feature restored it.
/// </para>
/// <para>
/// The members that no navigation test reads are inert: the text never changes, no event is raised, and the edit target
/// and the snapshot throw.
/// </para>
/// </remarks>
internal sealed class FakeCodeEditor(params int[] lineLengths) : CodeEditor
{
	private (int Line, int Column)? _saved;

	private int _line = 1;
	private int _column = 1;

	/// <summary>
	/// The calls in order: <c>move:</c> with the line and the column, <c>select:</c> with the range,
	/// <c>reveal:</c> with the line, <c>set:</c> with the offset and the length, <c>save</c> or <c>restore</c>.
	/// </summary>
	public List<string> Log { get; } = [];

	/// <summary>
	/// The dispatcher the editor reports; it is <see langword="null"/> until a test that reads it assigns one.
	/// </summary>
	public IUiDispatcher? DispatcherToUse { get; set; }

	public override IUiDispatcher Dispatcher =>
		DispatcherToUse ?? throw new NotSupportedException("This test does not give the editor a dispatcher.");

	public override bool HasDocument => true;

	public override string Text => string.Join('\n', lineLengths.Select(length => new string('x', length)));

	public override int TextLength => lineLengths.Sum() + lineLengths.Length - 1;

	public override ITextEditVersionTarget EditTarget => throw new NotSupportedException();

	public override int CaretOffset
	{
		get => OffsetOf(CaretLineNumber, CaretColumnNumber);
		set => throw new NotSupportedException();
	}

	public override TextRange Selection => new(CaretOffset, 0);

	public override bool IsRectangularSelection => false;

	public override int LineCount => lineLengths.Length;

	public override int CaretLineNumber => _line;

	public override int CaretColumnNumber => _column;

	public override (int First, int Last)? VisibleLines => null;

	public override (double Horizontal, double Vertical) ScrollOffset { get; set; }

	public override IReadOnlyList<TextRange> FoldedRanges => [];

	public override bool InsertSpaces { get; set; }

	public override int IndentationSize { get; set; } = 4;

	public override LineTerminator? ChosenLineTerminator => null;

	public override event EventHandler? DocumentReplaced
	{
		add { }
		remove { }
	}

	public override event EventHandler? TextChanged
	{
		add { }
		remove { }
	}

	public override event EventHandler<TextEditedEventArgs>? TextEdited
	{
		add { }
		remove { }
	}

	public override event EventHandler? CaretMoved
	{
		add { }
		remove { }
	}

	public override event EventHandler? SelectionChanged
	{
		add { }
		remove { }
	}

	public override event EventHandler? ScrollChanged
	{
		add { }
		remove { }
	}

	public override ITextSnapshot CaptureSnapshot() => new StringTextSnapshot(Text);

	public override int GetLineLength(int lineNumber) => lineLengths[lineNumber - 1];

	public override void SetSelection(int offset, int length) => Log.Add($"set:{offset}:{length}");

	public override void MoveCaret(int lineNumber, int columnNumber)
	{
		Log.Add($"move:{lineNumber}:{columnNumber}");

		_line = lineNumber;
		_column = columnNumber;
	}

	public override void SelectRange(TextPositionRange range)
	{
		Log.Add($"select:{range.Start.Line}:{range.Start.Character}-{range.End.Line}:{range.End.Character}");

		_line = range.End.Line + 1;
		_column = range.End.Character + 1;
	}

	public override void RevealLine(int lineNumber) => Log.Add($"reveal:{lineNumber}");

	public override void RevealCaret() { }

	public override void Focus() { }

	public override IDisposable UseLineTerminator(LineTerminator terminator) => throw new NotSupportedException();

	public override void SaveView()
	{
		Log.Add("save");
		_saved = (_line, _column);
	}

	public override void RestoreView()
	{
		Log.Add("restore");

		if (_saved is { } saved)
			(_line, _column) = saved;
	}

	private int OffsetOf(int lineNumber, int column) => lineLengths.Take(lineNumber - 1).Sum(length => length + 1) + column - 1;
}
