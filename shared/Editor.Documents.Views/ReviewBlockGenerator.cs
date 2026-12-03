using System.Text;
using Nickelony.CodeKit.Editor.Diff;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Primitives;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia;
using Nickelony.CodeKit.Editor.Avalonia.Diff;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using TextRun = Avalonia.Media.TextFormatting.TextRun;
using Size = Avalonia.Size;

namespace Nickelony.CodeKit.Documents.Views.Avalonia;

#else
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf;
using Nickelony.CodeKit.Editor.Wpf.Diff;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using TextRun = System.Windows.Media.TextFormatting.TextRun;
using Size = System.Windows.Size;
using LogicalDirection = System.Windows.Documents.LogicalDirection;

namespace Nickelony.CodeKit.Documents.Views.Wpf;

#endif // AVALONIA

/// <summary>
/// Draws lines that the document does not hold as a read-only block above or below a line of the document,
/// without changing the text.
/// </summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// A line that carries a block grows by the height of its rows. The rows sit above the text of the line,
/// or below it for a block that follows the last line.
/// </description>
/// </item>
/// <item>
/// <description>
/// The rows belong to the visual line, so a line number keeps standing next to the text of its line, and no line
/// is added to the document.
/// </description>
/// </item>
/// <item><description>The caret, the selection and the text of the document never see the rows.</description></item>
/// <item>
/// <description>
/// A row is tinted with the brush of its kind over the background of the editor, so the tint of a highlighted line
/// beneath it does not show through.
/// </description>
/// </item>
/// <item>
/// <description>
/// The tints are the keys
/// <see cref="EditorResourceKeys.DiffPanelAddedLineBrush"/> and <see cref="EditorResourceKeys.DiffPanelRemovedLineBrush"/>,
/// which the text view resolves, and a switch of the theme variant builds the rows again.
/// </description>
/// </item>
/// <item>
/// <description>
/// The owner assigns the blocks for the text the view shows now, and clears them when the text changes, because a block
/// names a line number.
/// </description>
/// </item>
/// </list>
/// </remarks>
internal sealed class ReviewBlockGenerator : VisualLineElementGenerator
{
	// The tint reaches at least this far, and a longer row reaches as far as its text does.
	private const double MinRowWidth = 4096.0;

	private static readonly Brush s_fallbackAddedBrush = new ArgbColor(A: 0x30, R: 0x2E, G: 0xA0, B: 0x43).ToBrush();
	private static readonly Brush s_fallbackRemovedBrush = new ArgbColor(A: 0x30, R: 0xF8, G: 0x51, B: 0x49).ToBrush();

	private readonly TextEditor _editor;

	private readonly ThemeResourceSource<Brush> _addedTint;
	private readonly ThemeResourceSource<Brush> _removedTint;

	private Dictionary<int, ReviewBlock> _blocks = [];

	/// <param name="editor">
	/// The editor whose text view shows the blocks, and whose font and colors the rows take.
	/// </param>
	internal ReviewBlockGenerator(TextEditor editor)
	{
		_editor = editor;

		TextView textView = editor.TextArea.TextView;

		_addedTint = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiffPanelAddedLineBrush, s_fallbackAddedBrush);
		_removedTint = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiffPanelRemovedLineBrush, s_fallbackRemovedBrush);

		_addedTint.Changed += HandleTintChanged;
		_removedTint.Changed += HandleTintChanged;
	}

	/// <summary>The blocks on show, in the order of their lines.</summary>
	internal IReadOnlyList<ReviewBlock> Blocks => [.. _blocks.Values.OrderBy(block => block.LineIndex)];

	/// <summary>The tint of the rows that show added lines, as the text view resolves it now.</summary>
	internal Brush AddedTint => _addedTint.Value;

	/// <summary>The tint of the rows that show removed lines, as the text view resolves it now.</summary>
	internal Brush RemovedTint => _removedTint.Value;

	/// <summary>Replaces the blocks on show and redraws the view.</summary>
	/// <remarks>
	/// A second block of one line is left out.
	/// </remarks>
	internal void SetBlocks(IReadOnlyList<ReviewBlock> blocks)
	{
		var byLineIndex = new Dictionary<int, ReviewBlock>(blocks.Count);

		foreach (ReviewBlock block in blocks)
			byLineIndex.TryAdd(block.LineIndex, block);

		_blocks = byLineIndex;
		_editor.TextArea.TextView.Redraw();
	}

	/// <summary>
	/// Replaces each tab with the spaces up to the next multiple of <paramref name="tabSize"/>, as the editor lays
	/// a tab out.
	/// </summary>
	/// <param name="text">The text of a row.</param>
	/// <param name="tabSize">The width of a tab stop in characters; a value below one counts as one.</param>
	internal static string ExpandTabs(string text, int tabSize)
	{
		tabSize = Math.Max(1, tabSize);

		var expanded = new StringBuilder(text.Length);

		foreach (char character in text)
		{
			if (character == '\t')
				expanded.Append(' ', tabSize - (expanded.Length % tabSize));
			else
				expanded.Append(character);
		}

		return expanded.ToString();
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
		return _blocks.TryGetValue(line.LineNumber - 1, out ReviewBlock? block) ? CreateElement(block) : null;
	}

	private BlockElement CreateElement(ReviewBlock block)
	{
		TextView textView = _editor.TextArea.TextView;
		double halfGap = LineGapOf(textView) / 2.0;
		Canvas canvas = CreateBlock(block, halfGap);

		return new BlockElement(canvas, stacksAbove: !block.IsBelow, textBaseline: textView.DefaultBaseline - halfGap);
	}

	// The block is as tall as its rows and the line it belongs to, and it sits on that line's baseline, so the rows fill the space above the text,
	// or below it for a block after the last line. The engine adds a gap to the line, and half of it is taken out above the row.
	private Canvas CreateBlock(ReviewBlock block, double halfGap)
	{
		TextView textView = _editor.TextArea.TextView;

		double lineHeight = textView.DefaultLineHeight;
		int rowCount = block.Lines.Count;

		Brush tint = block.Kind == DiffHighlightKind.Added ? AddedTint : RemovedTint;
		var rows = new StackPanel();

		foreach (string text in block.Lines)
			rows.Children.Add(CreateRow(text, tint, lineHeight));

		var canvas = new Canvas
		{
			Width = 0.0,
			Height = (lineHeight * (rowCount + 1)) - (halfGap * 2.0),
			UseLayoutRounding = false,
		};

		Canvas.SetTop(rows, (block.IsBelow ? lineHeight : 0.0) - halfGap);
		canvas.Children.Add(rows);

		TextBlock.SetBaselineOffset(canvas, (block.IsBelow ? textView.DefaultBaseline : (lineHeight * rowCount) + textView.DefaultBaseline) - halfGap);

		return canvas;
	}

#if AVALONIA
	// Avalonia adds the line gap of the font to a line that holds an inline object, half above and half below, and puts the baseline of its text
	// half a gap under the ascent, so a row that ignores the gap sits half a gap too low and its line is a gap too tall.
	private static double LineGapOf(TextView textView)
	{
		var glyphs = new Typeface(
			fontFamily: TextElement.GetFontFamily(textView),
			style: TextElement.GetFontStyle(textView),
			weight: TextElement.GetFontWeight(textView),
			stretch: TextElement.GetFontStretch(textView)
		).GlyphTypeface;

		return glyphs.Metrics.LineGap * TextElement.GetFontSize(textView) / glyphs.Metrics.DesignEmHeight;
	}
#else
	private static double LineGapOf(TextView textView) => 0.0;
#endif // AVALONIA

	private Border CreateRow(string text, Brush tint, double lineHeight)
	{
		var label = new TextBlock
		{
			Text = ExpandTabs(text.TrimEnd('\r', '\n'), _editor.Options.IndentationSize),
			FontFamily = _editor.FontFamily,
			FontSize = _editor.FontSize,
		};

		var backdrop = new Border();

		// The colors of the editor follow its own variant, so the rows follow them and need no rebuild when only the editor's colors change.
#if AVALONIA
		label.Bind(TextBlock.ForegroundProperty, _editor.GetObservable(TemplatedControl.ForegroundProperty));
		backdrop.Bind(Border.BackgroundProperty, _editor.GetObservable(TemplatedControl.BackgroundProperty));
#else
		label.SetBinding(TextBlock.ForegroundProperty, new Binding(nameof(TextEditor.Foreground)) { Source = _editor });
		backdrop.SetBinding(Border.BackgroundProperty, new Binding(nameof(TextEditor.Background)) { Source = _editor });
#endif // AVALONIA

		label.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));

		backdrop.Child = new Border
		{
			Background = tint,
			Width = Math.Max(MinRowWidth, label.DesiredSize.Width),
			Height = lineHeight,
			Child = label,
		};

		return backdrop;
	}

	private void HandleTintChanged(object? sender, EventArgs e) => _editor.TextArea.TextView.Redraw();

	/// <summary>
	/// The block of one line, which holds no length in the document and one caret stop, on its far side.
	/// </summary>
	/// <remarks>
	/// Two elements that reserve height above one text line take the taller height, not the sum, and the engine draws
	/// each of them from the top of the line. A block above the line therefore adds the rows that another zero-width
	/// element of the line, such as the row of a code lens, reserves above the text, and moves that element
	/// down by the rows of the block. The block then stands above that element, which keeps its place next to the text.
	/// </remarks>
	private sealed class BlockElement(Canvas block, bool stacksAbove, double textBaseline) : InlineObjectElement(0, block)
	{
		private readonly double _ownHeight = block.Height;
		private readonly double _ownBaseline = TextBlock.GetBaselineOffset(block);

		/// <inheritdoc/>
		public override TextRun CreateTextRun(int startVisualColumn, ITextRunConstructionContext context)
		{
			if (stacksAbove)
			{
				double reservedAbove = StackBelow(context.VisualLine, blockRows: _ownBaseline - textBaseline);

				block.Height = _ownHeight + reservedAbove;
				TextBlock.SetBaselineOffset(block, _ownBaseline + reservedAbove);
			}

			return base.CreateTextRun(startVisualColumn, context);
		}

		/// <inheritdoc/>
		/// <remarks>
		/// The block claims the borders of its line, so the line adds no stop in front of it. That stop would stand
		/// at the same document offset as the stop behind the block, and the key press that moves
		/// between them would move nothing.
		/// </remarks>
		public override bool HandlesLineBorders => true;

		/// <inheritdoc/>
		public override int GetNextCaretPosition(int visualColumn, LogicalDirection direction, CaretPositioningMode mode)
		{
			// The only stop is behind the block, where the text of the line starts. A line without text, such as the empty last line, has no other.
			int stop = VisualColumn + VisualLength;

			if (direction == LogicalDirection.Forward)
				return visualColumn < stop ? stop : -1;

			return visualColumn > stop ? stop : -1;
		}

		// Moves the other zero-width elements of the line below the rows of the block and returns the height they reserve above the text row, which each
		// gives as the baseline offset of its content.
		private double StackBelow(VisualLine visualLine, double blockRows)
		{
			double reserved = 0.0;

			foreach (VisualLineElement other in visualLine.Elements)
			{
				if (other is InlineObjectElement { DocumentLength: 0 } inline and not BlockElement)
				{
					double baseline = TextBlock.GetBaselineOffset(inline.Element);

					if (double.IsNaN(baseline) || baseline <= textBaseline)
						continue;

					reserved += baseline - textBaseline;
					inline.Element.RenderTransform = new TranslateTransform { Y = blockRows };
				}
			}

			return reserved;
		}
	}
}
