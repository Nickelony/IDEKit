using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Editing;
using Nickelony.Toolkit.AsyncCoordination.Threading;
#if AVALONIAEDIT
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Editing;
using Nickelony.CodeKit.Editor.Avalonia.Text;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
#else
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Editing;
using Nickelony.CodeKit.Editor.Wpf.Text;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia;

#else

namespace Nickelony.CodeKit.Editor.Wpf;

#endif

/// <summary>Gives the editor features the <see cref="CodeEditor"/> contract over a <see cref="TextEditor"/> of the engine.</summary>
/// <remarks>
/// <para>
/// The adapter wraps the control and creates the edit target, the snapshots and the dispatcher
/// that the contract hands out. Get it with <see cref="TextEditorExtensions.GetCodeEditor"/>, which creates one adapter
/// for each control, so the stamps of its edit target compare for as long as the control lives. A host that must reach the control, for a renderer,
/// a margin or a colorizer, reads <see cref="Engine"/>.
/// </para>
/// <para>
/// The adapter subscribes to the control only while an event of the contract has a handler, so an adapter that nobody listens to adds no handler
/// to the control or its document.
/// </para>
/// </remarks>
public sealed class TextEditorAdapter : CodeEditor
{
	private readonly TextEditor _editor;
	private readonly UiDispatcher _dispatcher;
	private readonly TextEditorEditTarget _editTarget;

	private EventHandler? _documentReplaced;
	private EventHandler? _textChanged;

	private EventHandler<TextEditedEventArgs>? _textEdited;

	private EventHandler? _caretMoved;
	private EventHandler? _selectionChanged;
	private EventHandler? _scrollChanged;

	// The document whose changes the text events forward, while any handler of a document event is subscribed.
	private TextDocument? _followedDocument;
	private bool _isFollowingDocument;

	internal TextEditorAdapter(TextEditor editor)
	{
		_editor = editor;
		_dispatcher = UiDispatcher.From(editor.TextArea.Dispatcher);
		_editTarget = new TextEditorEditTarget(editor);
	}

	/// <summary>The control of the engine that the adapter wraps.</summary>
	public TextEditor Engine => _editor;

	/// <inheritdoc/>
	public override IUiDispatcher Dispatcher => _dispatcher;

	/// <inheritdoc/>
	public override bool HasDocument => _editor.Document is not null;

	/// <inheritdoc/>
	public override string Text => _editor.Document?.Text ?? string.Empty;

	/// <inheritdoc/>
	public override int TextLength => _editor.Document?.TextLength ?? 0;

	/// <inheritdoc/>
	public override ITextEditVersionTarget EditTarget => _editTarget;

	/// <inheritdoc/>
	public override int CaretOffset
	{
		get => _editor.CaretOffset;
		set
		{
			RequireDocument();
			_editor.CaretOffset = value;
		}
	}

	/// <inheritdoc/>
	public override TextRange Selection
	{
		get
		{
			if (_editor.Document is null || _editor.TextArea.Selection.IsEmpty)
				return new TextRange(_editor.CaretOffset, 0);

			// The surrounding segment starts at its lower offset whichever way the user dragged, so a backward or rectangular selection needs no reordering.
			ISegment segment = _editor.TextArea.Selection.SurroundingSegment;

			return TextRange.FromBounds(segment.Offset, segment.EndOffset);
		}
	}

	/// <inheritdoc/>
	public override bool IsRectangularSelection => _editor.TextArea.Selection is RectangleSelection;

	/// <inheritdoc/>
	public override int LineCount => _editor.Document?.LineCount ?? 1;

	/// <inheritdoc/>
	public override int CaretLineNumber => _editor.TextArea.Caret.Line;

	/// <inheritdoc/>
	public override int CaretColumn => _editor.TextArea.Caret.Column;

	/// <inheritdoc/>
	public override (int First, int Last)? VisibleLines
	{
		get
		{
			TextView textView = _editor.TextArea.TextView;

			if (!textView.VisualLinesValid || textView.Document is null || textView.VisualLines.Count == 0)
				return null;

			return (textView.VisualLines[0].FirstDocumentLine.LineNumber - 1, textView.VisualLines[^1].LastDocumentLine.LineNumber - 1);
		}
	}

	/// <inheritdoc/>
	public override (double Horizontal, double Vertical) ScrollOffset
	{
		get => (_editor.TextArea.TextView.ScrollOffset.X, _editor.TextArea.TextView.ScrollOffset.Y);
		set => ScrollOffsetRestorer.Restore(_editor, value.Horizontal, value.Vertical);
	}

	/// <inheritdoc/>
	public override IReadOnlyList<TextRange> FoldedRanges
	{
		get
		{
			var ranges = new List<TextRange>();

			if (_editor.TextArea.GetService(typeof(FoldingManager)) is not FoldingManager manager)
				return ranges;

			foreach (FoldingSection section in manager.AllFoldings)
			{
				if (section.IsFolded && section.Length > 0)
					ranges.Add(new TextRange(section.StartOffset, section.Length));
			}

			return ranges;
		}
	}

	/// <inheritdoc/>
	public override bool InsertSpaces
	{
		get => _editor.Options.ConvertTabsToSpaces;
		set => _editor.Options.ConvertTabsToSpaces = value;
	}

	/// <inheritdoc/>
	public override int IndentationSize
	{
		get => _editor.Options.IndentationSize;
		set => _editor.Options.IndentationSize = value;
	}

	/// <inheritdoc/>
	public override LineTerminatorStyle? ChosenLineTerminator => LineTerminatorSubscription.GetChosenStyle(_editor);

	/// <inheritdoc/>
	public override event EventHandler? DocumentReplaced
	{
		add
		{
			_documentReplaced += value;
			UpdateDocumentFollowing();
		}
		remove
		{
			_documentReplaced -= value;
			UpdateDocumentFollowing();
		}
	}

	/// <inheritdoc/>
	public override event EventHandler? TextChanged
	{
		add
		{
			_textChanged += value;
			UpdateDocumentFollowing();
		}
		remove
		{
			_textChanged -= value;
			UpdateDocumentFollowing();
		}
	}

	/// <inheritdoc/>
	public override event EventHandler<TextEditedEventArgs>? TextEdited
	{
		add
		{
			_textEdited += value;
			UpdateDocumentFollowing();
		}
		remove
		{
			_textEdited -= value;
			UpdateDocumentFollowing();
		}
	}

	/// <inheritdoc/>
	public override event EventHandler? CaretMoved
	{
		add
		{
			if (_caretMoved is null)
				_editor.TextArea.Caret.PositionChanged += HandleCaretMoved;

			_caretMoved += value;
		}
		remove
		{
			_caretMoved -= value;

			if (_caretMoved is null)
				_editor.TextArea.Caret.PositionChanged -= HandleCaretMoved;
		}
	}

	/// <inheritdoc/>
	public override event EventHandler? SelectionChanged
	{
		add
		{
			if (_selectionChanged is null)
				_editor.TextArea.SelectionChanged += HandleSelectionChanged;

			_selectionChanged += value;
		}
		remove
		{
			_selectionChanged -= value;

			if (_selectionChanged is null)
				_editor.TextArea.SelectionChanged -= HandleSelectionChanged;
		}
	}

	/// <inheritdoc/>
	public override event EventHandler? ScrollChanged
	{
		add
		{
			if (_scrollChanged is null)
				_editor.TextArea.TextView.ScrollOffsetChanged += HandleScrollChanged;

			_scrollChanged += value;
		}
		remove
		{
			_scrollChanged -= value;

			if (_scrollChanged is null)
				_editor.TextArea.TextView.ScrollOffsetChanged -= HandleScrollChanged;
		}
	}

	/// <inheritdoc/>
	/// <remarks>
	/// The snapshot reads the text lazily from the engine's snapshot of the document, which later edits do not change.
	/// </remarks>
	public override ITextSnapshot CreateSnapshot() => new TextDocumentSnapshot(RequireDocument());

	/// <inheritdoc/>
	public override int GetLineLength(int lineNumber) =>
		_editor.Document is { } document ? document.GetLineByNumber(Math.Clamp(lineNumber, 1, document.LineCount)).Length : 0;

	/// <inheritdoc/>
	public override int GetLineOffset(int lineNumber) =>
		_editor.Document is { } document ? document.GetLineByNumber(Math.Clamp(lineNumber, 1, document.LineCount)).Offset : 0;

	/// <inheritdoc/>
	public override int GetLineNumber(int offset) =>
		_editor.Document is { } document ? document.GetLineByOffset(Math.Clamp(offset, 0, document.TextLength)).LineNumber : 1;

	/// <inheritdoc/>
	public override string GetText(int offset, int length) => RequireDocument().GetText(offset, length);

	/// <inheritdoc/>
	public override void SetSelection(int offset, int length)
	{
		RequireDocument();
		_editor.Select(offset, length);
	}

	/// <inheritdoc/>
	public override void MoveCaret(int lineNumber, int column)
	{
		if (_editor.Document is not { } document)
			return;

		int line = Math.Clamp(lineNumber, 1, document.LineCount);
		int clampedColumn = Math.Clamp(column, 1, document.GetLineByNumber(line).Length + 1);

		_editor.Select(document.GetOffset(line, clampedColumn), 0);
		_editor.ScrollToLine(line);
		_editor.TextArea.Caret.BringCaretToView();
	}

	/// <inheritdoc/>
	public override void SelectRange(TextPositionRange range)
	{
		if (_editor.Document is not { } document)
			return;

		int start = OffsetOf(document, range.Start);
		int end = OffsetOf(document, range.End);

		if (end < start)
			(start, end) = (end, start);

		_editor.Select(start, end - start);
		_editor.ScrollToLine(document.GetLineByOffset(start).LineNumber);
		_editor.TextArea.Caret.BringCaretToView();
	}

	/// <inheritdoc/>
	public override void RevealLine(int lineNumber)
	{
		if (_editor.Document is not { } document)
			return;

		_editor.ScrollToLine(Math.Clamp(lineNumber, 1, document.LineCount));
	}

	/// <inheritdoc/>
	public override void RevealCaret() => _editor.TextArea.Caret.BringCaretToView();

	/// <inheritdoc/>
	public override void Focus() => _editor.TextArea.Focus();

	/// <inheritdoc/>
	public override IDisposable UseLineTerminator(LineTerminatorStyle style) => LineTerminatorSubscription.Start(_editor, style);

	// A position is zero-based and may lie outside the document; the document clamps the column, so only the line needs clamping here.
	private static int OffsetOf(TextDocument document, TextPosition position) =>
		document.GetOffset(Math.Clamp(position.Line, 0, document.LineCount - 1) + 1, Math.Max(0, position.Character) + 1);

	private TextDocument RequireDocument() => _editor.Document ?? throw new InvalidOperationException("The editor has no document assigned.");

	// One subscription to the control's document property serves the three document events, and it follows each document that replaces the first.
	private void UpdateDocumentFollowing()
	{
		bool isNeeded = _documentReplaced is not null || _textChanged is not null || _textEdited is not null;

		if (isNeeded == _isFollowingDocument)
			return;

		_isFollowingDocument = isNeeded;

		if (isNeeded)
		{
			_editor.TextArea.DocumentChanged += HandleEngineDocumentChanged;
			FollowDocument(_editor.Document);
		}
		else
		{
			_editor.TextArea.DocumentChanged -= HandleEngineDocumentChanged;
			FollowDocument(null);
		}
	}

	private void FollowDocument(TextDocument? document)
	{
		if (ReferenceEquals(_followedDocument, document))
			return;

		if (_followedDocument is not null)
		{
			_followedDocument.TextChanged -= HandleEngineTextChanged;
			_followedDocument.Changed -= HandleEngineTextEdited;
		}

		_followedDocument = document;

		if (_followedDocument is not null)
		{
			_followedDocument.TextChanged += HandleEngineTextChanged;
			_followedDocument.Changed += HandleEngineTextEdited;
		}
	}

	private void HandleEngineDocumentChanged(object? sender, EventArgs e)
	{
		FollowDocument(_editor.Document);
		_documentReplaced?.Invoke(this, EventArgs.Empty);
	}

	private void HandleEngineTextChanged(object? sender, EventArgs e) => _textChanged?.Invoke(this, EventArgs.Empty);

	private void HandleEngineTextEdited(object? sender, DocumentChangeEventArgs e)
	{
		if (_textEdited is { } handler)
			handler(this, new TextEditedEventArgs(DocumentChangeConversion.ToTextChanges(e)));
	}

	private void HandleCaretMoved(object? sender, EventArgs e) => _caretMoved?.Invoke(this, EventArgs.Empty);

	private void HandleSelectionChanged(object? sender, EventArgs e) => _selectionChanged?.Invoke(this, EventArgs.Empty);

	private void HandleScrollChanged(object? sender, EventArgs e) => _scrollChanged?.Invoke(this, EventArgs.Empty);
}
