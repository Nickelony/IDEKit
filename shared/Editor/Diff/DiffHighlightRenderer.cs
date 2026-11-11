using Nickelony.CodeKit.Editor.Diff;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Brush = Avalonia.Media.IBrush;
#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Brush = System.Windows.Media.Brush;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif

/// <summary>Paints the changed lines and the changed words of a diff behind the text of a text view.</summary>
/// <remarks>
/// A line run fills whole lines, an empty line run draws a thin marker where the other side has lines this side lacks,
/// and a word run paints the characters that differ inside a changed line. The renderer draws in <see cref="KnownLayer.Background"/>, so the text
/// and the selection cover it. The host adds the renderer to the background renderers of the text view, and assigns <see cref="Highlights"/>
/// when the diff changes.
/// </remarks>
public sealed class DiffHighlightRenderer : IBackgroundRenderer
{
	private const double MarkerHeight = 2.0;

	private readonly TextView _textView;

	private DiffHighlightMap _highlights = DiffHighlightMap.Empty;
	private DiffTheme _theme = DiffTheme.Default;

	/// <param name="textView">The text view that the renderer draws in and redraws when its inputs change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DiffHighlightRenderer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);
		_textView = textView;
	}

	/// <summary>The runs to paint. Assigning them redraws the view.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DiffHighlightMap Highlights
	{
		get => _highlights;
		set
		{
			_highlights = value ?? throw new ArgumentNullException(nameof(value));
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <summary>The colors of the runs. Assigning them redraws the view.</summary>
	/// <exception cref="ArgumentNullException">The value is <see langword="null"/>.</exception>
	public DiffTheme Theme
	{
		get => _theme;
		set
		{
			_theme = value ?? throw new ArgumentNullException(nameof(value));
			_textView.InvalidateLayer(Layer);
		}
	}

	/// <inheritdoc/>
	public KnownLayer Layer => KnownLayer.Background;

	/// <inheritdoc/>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (!textView.VisualLinesValid || textView.Document is not { } document || textView.VisualLines.Count == 0)
			return;

		int firstLine = textView.VisualLines[0].FirstDocumentLine.LineNumber - 1;
		int lastLine = textView.VisualLines[^1].LastDocumentLine.LineNumber - 1;

		foreach (DiffLineSpan span in _highlights.LineSpans)
		{
			if (span.Lines.IsEmpty)
			{
				if (span.Lines.Start >= firstLine && span.Lines.Start <= lastLine + 1)
					DrawMarker(textView, drawingContext, document, span);
			}
			else if (span.Lines.End > firstLine && span.Lines.Start <= lastLine)
			{
				DrawLines(textView, drawingContext, document, span, first: Math.Max(span.Lines.Start, firstLine), last: Math.Min(span.Lines.End - 1, lastLine));
			}
		}

		DrawWords(textView, drawingContext, firstOffset: textView.VisualLines[0].FirstDocumentLine.Offset, lastOffset: textView.VisualLines[^1].LastDocumentLine.EndOffset);
	}

	private void DrawLines(TextView textView, DrawingContext drawingContext, TextDocument document, DiffLineSpan span, int first, int last)
	{
		var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true, ExtendToFullWidthAtLineEnd = true };

		builder.AddSegment(
			textView,
			new TextSegment { StartOffset = document.GetLineByNumber(first + 1).Offset, EndOffset = LineEndWithDelimiter(document.GetLineByNumber(last + 1)) }
		);

		Geometry? geometry = builder.CreateGeometry();

		if (geometry is not null)
			drawingContext.DrawGeometry(GetLineBrush(span.Kind), null, geometry);
	}

	// The segment ends after the line break, so the last tinted line extends to the full width like the lines above it.
	private static int LineEndWithDelimiter(DocumentLine line) => line.Offset + line.TotalLength;

	// An empty run sits before the line it names, or after the last line of the document.
	private void DrawMarker(TextView textView, DrawingContext drawingContext, TextDocument document, DiffLineSpan span)
	{
		bool atEnd = span.Lines.Start >= document.LineCount;
		VisualLine? visualLine = textView.GetVisualLine(atEnd ? document.LineCount : span.Lines.Start + 1);

		if (visualLine is null)
			return;

		double y = visualLine.VisualTop + (atEnd ? visualLine.Height : 0.0) - textView.VerticalOffset - (MarkerHeight / 2.0);

		drawingContext.DrawRectangle(GetWordBrush(span.Kind), null, new Rect(x: 0.0, y, width: GetViewWidth(textView), height: MarkerHeight));
	}

	private void DrawWords(TextView textView, DrawingContext drawingContext, int firstOffset, int lastOffset)
	{
		foreach (DiffWordSpan word in _highlights.WordSpans)
		{
			if (word.Range.EndOffset < firstOffset || word.Range.Offset > lastOffset)
				continue;

			var segment = new TextSegment { StartOffset = word.Range.Offset, EndOffset = word.Range.EndOffset };
			Brush brush = GetWordBrush(word.Kind);

			foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment, false))
				drawingContext.DrawRectangle(brush, null, rect);
		}
	}

	private Brush GetLineBrush(DiffHighlightKind kind) => kind == DiffHighlightKind.Added ? _theme.AddedLineBrush : _theme.RemovedLineBrush;

	private Brush GetWordBrush(DiffHighlightKind kind) => kind == DiffHighlightKind.Added ? _theme.AddedWordBrush : _theme.RemovedWordBrush;

	private static double GetViewWidth(TextView textView) =>
#if AVALONIAEDIT
		textView.Bounds.Width;
#else
		textView.ActualWidth;
#endif
}
