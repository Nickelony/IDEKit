using System.Collections.ObjectModel;
using Nickelony.CodeKit.Editor.Indentation;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Utils;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Utils;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Indentation;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Indentation;

#endif

/// <summary>Renders a vertical guide at each indentation level of the visible lines in a text view.</summary>
/// <remarks>
/// <para>
/// A guide sits at every level that the leading whitespace of a line reaches, counted in the columns of the editor's indentation size, so a tab
/// advances to the next level. The guides end before the line's own text. A wrapped visual line keeps them on every row.
/// </para>
/// <para>
/// A whitespace-only line takes its guides from the nearest content lines, by the rule of <see cref="IndentationOperations.CountBlankLineGuides"/>.
/// </para>
/// <para>
/// The search covers a bounded number of lines, so a line in a long run of blank lines can draw no guides.
/// </para>
/// <para>
/// A renderer made with a text area also marks the guide of the caret's scope with <see cref="ActivePen"/>: the block that the caret line opens,
/// or else the block it sits in, by the rule of <see cref="IndentationOperations.GetActiveGuideLevel"/>. The mark spans the lines around the caret
/// that stay deeper than that guide, and the renderer redraws the view when the caret changes line. Dispose the renderer to stop that.
/// </para>
/// <para>
/// The renderer starts with sample pens so it is visible without configuration. Assign <see cref="Pen"/> and <see cref="ActivePen"/>
/// for the host's theme; an <c>EditorVisualPalette</c> assigns both in one call. The host adds the renderer to the background renderers
/// of the text view, so a text view shows no guides until it does.
/// </para>
/// </remarks>
public sealed class IndentationGuideRenderer : IBackgroundRenderer, IDisposable
{
	/// <summary>The number of document lines that a whitespace-only line searches in each direction for a content line.</summary>
	/// <remarks>
	/// The bound keeps the work of one draw pass small, so a long run of blank lines can leave its middle lines without guides.
	/// </remarks>
	private const int MaxNeighborScanLines = 64;

	/// <summary>The number of document lines that the search for the extent of the active guide reads in all.</summary>
	/// <remarks>
	/// The bound keeps the work of one draw pass small, so a block that is longer than the bound from the caret to the edge of the view shows
	/// no mark.
	/// </remarks>
	private const int MaxActiveScanLines = 20000;

	private static readonly Brush s_sampleBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x70, r: 0x80, g: 0x80, b: 0x80));
	private static readonly Brush s_sampleActiveBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0xC0, r: 0x80, g: 0x80, b: 0x80));

	private readonly TextArea? _textArea;

	private Pen _pen = SamplePen;
	private Pen _activePen = SampleActivePen;

	private int _markedCaretLine;
	private bool _isDisposed;

	/// <summary>Creates a renderer that draws the guides alone.</summary>
	public IndentationGuideRenderer() { }

	/// <summary>Creates a renderer that also marks the guide of the caret's scope.</summary>
	/// <param name="textArea">The text area whose caret decides the scope, and whose text view the renderer redraws.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textArea"/> is <see langword="null"/>.</exception>
	public IndentationGuideRenderer(TextArea textArea)
	{
		ArgumentNullException.ThrowIfNull(textArea);

		_textArea = textArea;
		_markedCaretLine = textArea.Caret.Line;

		textArea.Caret.PositionChanged += HandleCaretPositionChanged;
	}

	/// <summary>The sample pen the renderer starts with.</summary>
	/// <remarks>
	/// Assign <see cref="Pen"/> for the host's own theme.
	/// </remarks>
	public static Pen SamplePen { get; } = BrushAndPenFactory.CreatePen(s_sampleBrush, 1.0);

	/// <summary>The sample pen of the active guide that the renderer starts with.</summary>
	/// <remarks>
	/// Assign <see cref="ActivePen"/> for the host's own theme.
	/// </remarks>
	public static Pen SampleActivePen { get; } = BrushAndPenFactory.CreatePen(s_sampleActiveBrush, 1.0);

	/// <summary>The pen that draws the guides.</summary>
	/// <exception cref="ArgumentNullException">The assigned pen is <see langword="null"/>.</exception>
	/// <remarks>
	/// The default is a sample pen. Changing the pen does not redraw the view by itself, so call <c>TextView.InvalidateLayer(Layer)</c> afterwards.
	/// </remarks>
	public Pen Pen
	{
		get => _pen;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_pen = value;
		}
	}

	/// <summary>The pen that draws the guide of the caret's scope, which a renderer made without a text area never marks.</summary>
	/// <exception cref="ArgumentNullException">The assigned pen is <see langword="null"/>.</exception>
	/// <remarks>
	/// Changing the pen does not redraw the view by itself, so call <c>TextView.InvalidateLayer(Layer)</c> afterwards.
	/// </remarks>
	public Pen ActivePen
	{
		get => _activePen;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			_activePen = value;
		}
	}

	/// <summary>The layer the renderer draws in.</summary>
	/// <remarks>
	/// The guides draw in <see cref="KnownLayer.Background"/>, so the text and the selection cover them.
	/// </remarks>
	public KnownLayer Layer => KnownLayer.Background;

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A view that has not laid out its visual lines, or has no document, draws nothing.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (!textView.VisualLinesValid || textView.Document is not { } document)
			return;

		ReadOnlyCollection<VisualLine> visualLines = textView.VisualLines;
		double columnWidth = textView.WideSpaceWidth;

		// A view that has not measured its font, or has no visible line, has no column to draw a guide against.
		if (visualLines.Count == 0 || !(columnWidth > 0.0))
			return;

		int indentationSize = Math.Clamp(textView.Options.IndentationSize, 1, IndentationOperations.MaxSize);
		Vector scrollOffset = textView.ScrollOffset;
		Size pixelSize = PixelSnapHelpers.GetPixelSize(textView);

		Pen pen = _pen;
		Pen activePen = _activePen;

		ActiveGuideSpan? active = FindActiveGuide(document, indentationSize, visualLines);

		foreach (VisualLine visualLine in visualLines)
		{
			int guideCount = GetGuideCount(document, visualLine.FirstDocumentLine, indentationSize);

			if (guideCount == 0)
				continue;

			double top = visualLine.VisualTop - scrollOffset.Y;
			double bottom = top + visualLine.Height;

			int lineNumber = visualLine.FirstDocumentLine.LineNumber;

			for (int level = 0; level < guideCount; level++)
			{
				double offset = (level * indentationSize * columnWidth) - scrollOffset.X;
				double x = PixelSnapHelpers.PixelAlign(offset, pixelSize.Width);

				bool isActive = active is { } scope && level == scope.Level && lineNumber >= scope.FirstLine && lineNumber <= scope.LastLine;

				drawingContext.DrawLine(isActive ? activePen : pen, new Point(x, top), new Point(x, bottom));
			}
		}
	}

	/// <summary>Invalidates the guide layer of the text view and stops following the caret.</summary>
	public void Dispose()
	{
		if (_isDisposed || _textArea is null)
			return;

		_isDisposed = true;

		_textArea.Caret.PositionChanged -= HandleCaretPositionChanged;
		_textArea.TextView.InvalidateLayer(Layer);
	}

	private void HandleCaretPositionChanged(object? sender, EventArgs e)
	{
		if (_textArea is null || _textArea.Caret.Line == _markedCaretLine)
			return;

		// The scope depends on the line of the caret alone, so a move along the line leaves the mark where it is.
		_markedCaretLine = _textArea.Caret.Line;
		_textArea.TextView.InvalidateLayer(Layer);
	}

	/// <summary>Finds the guide of the caret's scope and the lines of the view that it spans.</summary>
	private ActiveGuideSpan? FindActiveGuide(TextDocument document, int indentationSize, ReadOnlyCollection<VisualLine> visualLines)
	{
		if (_textArea is null || document.LineCount == 0)
			return null;

		int caretLine = Math.Clamp(_textArea.Caret.Line, 1, document.LineCount);
		int lineGuides = GetGuideCount(document, document.GetLineByNumber(caretLine), indentationSize);
		int nextLineGuides = caretLine < document.LineCount ? GetGuideCount(document, document.GetLineByNumber(caretLine + 1), indentationSize) : 0;

		if (IndentationOperations.GetActiveGuideLevel(lineGuides, nextLineGuides) is not { } level)
			return null;

		// A line that opens a block starts the scope at the next line, and any other line is inside it.
		int anchor = lineGuides > level ? caretLine : caretLine + 1;
		int firstVisible = visualLines[0].FirstDocumentLine.LineNumber;
		int lastVisible = visualLines[^1].LastDocumentLine.LineNumber;
		int budget = MaxActiveScanLines;

		int first = anchor;
		int last = anchor;

		while (first > firstVisible && budget-- > 0 && GetGuideCount(document, document.GetLineByNumber(first - 1), indentationSize) > level)
			first--;

		while (last < lastVisible && budget-- > 0 && GetGuideCount(document, document.GetLineByNumber(last + 1), indentationSize) > level)
			last++;

		return new ActiveGuideSpan(level, first, last);
	}

	private static int GetGuideCount(TextDocument document, DocumentLine line, int indentationSize)
	{
		if (HasTextAfterIndentation(document, line, indentationSize, out int columns))
			return IndentationOperations.CountGuides(columns, indentationSize);

		int? above = FindNeighborColumns(document, line, direction: -1, indentationSize);
		int? below = FindNeighborColumns(document, line, direction: 1, indentationSize);

		return IndentationOperations.CountBlankLineGuides(above, below, indentationSize);
	}

	private static int? FindNeighborColumns(TextDocument document, DocumentLine line, int direction, int indentationSize)
	{
		int lineNumber = line.LineNumber;

		for (int scanned = 0; scanned < MaxNeighborScanLines; scanned++)
		{
			lineNumber += direction;

			if (lineNumber < 1 || lineNumber > document.LineCount)
				return null;

			DocumentLine neighbor = document.GetLineByNumber(lineNumber);

			if (HasTextAfterIndentation(document, line: neighbor, indentationSize, out int columns))
				return columns;
		}

		return null;
	}

	/// <summary>Counts the columns of the leading whitespace of a line, and says whether the line holds text after it.</summary>
	/// <param name="document">The document that holds the line.</param>
	/// <param name="line">The line whose leading whitespace is counted.</param>
	/// <param name="indentationSize">The number of columns between two tab stops.</param>
	/// <param name="columns">The indentation columns the leading whitespace reaches.</param>
	/// <returns><see langword="true"/> when the line holds text after the whitespace; otherwise, <see langword="false"/>.</returns>
	private static bool HasTextAfterIndentation(TextDocument document, DocumentLine line, int indentationSize, out int columns)
	{
		columns = 0;

		for (int offset = line.Offset; offset < line.EndOffset; offset++)
		{
			char character = document.GetCharAt(offset);

			if (character is not (' ' or '\t'))
				return true;

			columns = IndentationOperations.AdvanceColumn(columns, character, indentationSize);
		}

		return false;
	}

	/// <summary>The guide that marks the caret's scope, and the document lines it spans within the view.</summary>
	private readonly record struct ActiveGuideSpan(int Level, int FirstLine, int LastLine);
}
