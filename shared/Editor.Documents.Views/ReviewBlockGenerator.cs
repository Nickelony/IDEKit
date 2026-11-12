using Nickelony.CodeKit.Editor.Diff;
#if AVALONIAEDIT
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows.Controls;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Brush = System.Windows.Media.Brush;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIAEDIT

/// <summary>
/// Draws lines that the document does not hold as a read-only block above or below a line of the document, without changing the text.
/// </summary>
/// <remarks>
/// <para>
/// A line that carries a block grows by the height of its rows, and the rows sit above the text of the line, or below it for a block
/// that follows the last line. The rows belong to the visual line, so a line number keeps standing next to the text of its line and no line is added
/// to the document. The caret, the selection and the text of the document never see the rows.
/// </para>
/// <para>
/// A row is tinted with the brush of its kind over the background of the editor, so the tint of a highlighted
/// line beneath it does not show through. The owner assigns the blocks for the text the view shows now and clears them when the text changes,
/// because a block names a line number.
/// </para>
/// </remarks>
internal sealed class ReviewBlockGenerator : VisualLineElementGenerator
{
	private const double RowWidth = 4096.0;
	private const int TabWidth = 4;

	private readonly TextEditor _editor;

	private Dictionary<int, ReviewBlock> _blocks = [];
	private DiffTheme _theme = DiffTheme.Default;

	/// <param name="editor">The editor whose text view shows the blocks, and whose font and colors the rows take.</param>
	internal ReviewBlockGenerator(TextEditor editor) => _editor = editor;

	/// <summary>The blocks on show, in the order of their lines.</summary>
	internal IReadOnlyList<ReviewBlock> Blocks => [.. _blocks.Values.OrderBy(block => block.Line)];

	/// <summary>The colors of the rows. Assigning them redraws the view.</summary>
	internal DiffTheme Theme
	{
		get => _theme;
		set
		{
			_theme = value;
			_editor.TextArea.TextView.Redraw();
		}
	}

	/// <summary>Replaces the blocks on show and redraws the view. A second block of one line is left out.</summary>
	internal void SetBlocks(IReadOnlyList<ReviewBlock> blocks)
	{
		var byLine = new Dictionary<int, ReviewBlock>(blocks.Count);

		foreach (ReviewBlock block in blocks)
			byLine.TryAdd(block.Line, block);

		_blocks = byLine;
		_editor.TextArea.TextView.Redraw();
	}

	/// <inheritdoc/>
	public override int GetFirstInterestedOffset(int startOffset)
	{
		if (_blocks.Count == 0)
			return -1;

		// The rows stand at the start of the visual line, so the question is asked once, with the offset of that line.
		DocumentLine line = CurrentContext.VisualLine.FirstDocumentLine;

		return startOffset <= line.Offset && _blocks.ContainsKey(line.LineNumber - 1) ? line.Offset : -1;
	}

	/// <inheritdoc/>
	public override VisualLineElement? ConstructElement(int offset)
	{
		DocumentLine line = CurrentContext.VisualLine.FirstDocumentLine;
		return _blocks.TryGetValue(line.LineNumber - 1, out ReviewBlock? block) ? new BlockElement(CreateBlock(block), CurrentContext.VisualLine) : null;
	}

	// The block is as tall as its rows plus the line it belongs to, and it sits on the baseline of that line's text, so the rows fill the part above
	// the text, or below it for a block that follows the last line.
	private Canvas CreateBlock(ReviewBlock block)
	{
		TextView textView = _editor.TextArea.TextView;

		double lineHeight = textView.DefaultLineHeight;
		int rowCount = block.Lines.Count;

		Brush tint = block.Kind == DiffHighlightKind.Added ? _theme.AddedLineBrush : _theme.RemovedLineBrush;
		var rows = new StackPanel();

		foreach (string text in block.Lines)
			rows.Children.Add(CreateRow(text, tint, lineHeight));

		var canvas = new Canvas { Width = 0.0, Height = lineHeight * (rowCount + 1) };

		Canvas.SetTop(rows, block.Below ? lineHeight : 0.0);
		canvas.Children.Add(rows);

		TextBlock.SetBaselineOffset(canvas, block.Below ? textView.DefaultBaseline : (lineHeight * rowCount) + textView.DefaultBaseline);

		return canvas;
	}

	private Border CreateRow(string text, Brush tint, double lineHeight)
	{
		var label = new TextBlock
		{
			Text = text.TrimEnd('\r', '\n').Replace("\t", new string(' ', TabWidth), StringComparison.Ordinal),
			FontFamily = _editor.FontFamily,
			FontSize = _editor.FontSize,
			Foreground = _editor.Foreground,
		};

		var tinted = new Border
		{
			Background = tint,
			Width = RowWidth,
			Height = lineHeight,
			Child = label,
		};

		return new Border { Background = _editor.Background, Child = tinted };
	}

	/// <summary>The block of one line, which holds no caret stop of its own.</summary>
	private sealed class BlockElement(Canvas block, VisualLine visualLine) : InlineObjectElement(0, block)
	{
		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// A caret on the near side of the block leaves for the stop beyond it, as if the block were not there, so it costs no key press.
			if (direction == LogicalDirection.Forward && visualColumn == VisualColumn)
				return visualLine.GetNextCaretPosition(visualColumn: VisualColumn + VisualLength, direction, mode, allowVirtualSpace: false);

			if (direction == LogicalDirection.Backward && visualColumn > VisualColumn)
				return visualLine.GetNextCaretPosition(VisualColumn, direction, mode, allowVirtualSpace: false);

			return -1;
		}
	}
}
