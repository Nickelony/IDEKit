using Nickelony.CodeKit.Editor.Diff;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;

namespace Nickelony.CodeKit.Editor.Avalonia.Diff;

#else
using System.Windows;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;

namespace Nickelony.CodeKit.Editor.Wpf.Diff;

#endif // AVALONIA

/// <summary>Paints the changed lines and the changed inline runs of a diff behind the text of a text view.</summary>
/// <remarks>
/// A line run fills whole lines, an empty line run draws a thin marker where the other side
/// has lines this side lacks, and an inline run paints the characters that differ inside a changed line.
/// The renderer draws in <see cref="KnownLayer.Background"/>, so the text and the selection cover it. The renderer has no
/// <c>Dispose</c>, so its host or its factory adds it to the background renderers of the text view, and assigns <see cref="Highlights"/>
/// when the diff changes. The four fills are the keys of <see cref="EditorResourceKeys"/> that start
/// with <c>DiffPanel</c> and end in <c>LineBrush</c> or <c>InlineBrush</c>, which the text view resolves, so a switch
/// of the theme variant redraws the view.
/// </remarks>
public sealed class DiffHighlightRenderer : IBackgroundRenderer
{
	private const double MarkerHeight = 2.0;

	private static readonly Brush s_fallbackAddedLineBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x30, r: 0x2E, g: 0xA0, b: 0x43));
	private static readonly Brush s_fallbackAddedInlineBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x70, r: 0x2E, g: 0xA0, b: 0x43));
	private static readonly Brush s_fallbackRemovedLineBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x30, r: 0xF8, g: 0x51, b: 0x49));
	private static readonly Brush s_fallbackRemovedInlineBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 0x70, r: 0xF8, g: 0x51, b: 0x49));

	private readonly TextView _textView;

	private readonly ThemeResourceSource<Brush> _addedLine;
	private readonly ThemeResourceSource<Brush> _addedInline;
	private readonly ThemeResourceSource<Brush> _removedLine;
	private readonly ThemeResourceSource<Brush> _removedInline;

	private DiffHighlightMap _highlights = DiffHighlightMap.Empty;

	/// <param name="textView">The text view that the renderer draws in and redraws when its inputs change.</param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DiffHighlightRenderer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_addedLine = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiffPanelAddedLineBrush, s_fallbackAddedLineBrush);
		_addedInline = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiffPanelAddedInlineBrush, s_fallbackAddedInlineBrush);
		_removedLine = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiffPanelRemovedLineBrush, s_fallbackRemovedLineBrush);
		_removedInline = new ThemeResourceSource<Brush>(textView, EditorResourceKeys.DiffPanelRemovedInlineBrush, s_fallbackRemovedInlineBrush);

		_addedLine.Changed += HandleBrushChanged;
		_addedInline.Changed += HandleBrushChanged;
		_removedLine.Changed += HandleBrushChanged;
		_removedInline.Changed += HandleBrushChanged;
	}

	/// <summary>The runs to paint; assigning them redraws the view.</summary>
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

	/// <inheritdoc/>
	public KnownLayer Layer => KnownLayer.Background;

	/// <summary>The fill of an added line that the text view resolves now.</summary>
	internal Brush AddedLineBrush => _addedLine.Value;

	/// <summary>The fill of a changed inline run on the modified side that the text view resolves now.</summary>
	internal Brush AddedInlineBrush => _addedInline.Value;

	/// <summary>The fill of a removed line that the text view resolves now.</summary>
	internal Brush RemovedLineBrush => _removedLine.Value;

	/// <summary>The fill of a changed inline run on the original side that the text view resolves now.</summary>
	internal Brush RemovedInlineBrush => _removedInline.Value;

	/// <inheritdoc/>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		if (!textView.VisualLinesValid || textView.Document is not { } document || textView.VisualLines.Count == 0)
			return;

		int firstLineIndex = textView.VisualLines[0].FirstDocumentLine.LineNumber - 1;
		int lastLineIndex = textView.VisualLines[^1].LastDocumentLine.LineNumber - 1;

		foreach (DiffLineSpan span in _highlights.LineSpans)
		{
			if (span.Lines.IsEmpty)
			{
				if (span.Lines.Start >= firstLineIndex && span.Lines.Start <= lastLineIndex + 1)
					DrawMarker(textView, drawingContext, document, span);
			}
			else if (span.Lines.End > firstLineIndex && span.Lines.Start <= lastLineIndex)
			{
				DrawLines(
					textView,
					drawingContext,
					document,
					span,
					first: Math.Max(span.Lines.Start, firstLineIndex),
					last: Math.Min(span.Lines.End - 1, lastLineIndex)
				);
			}
		}

		DrawInlineSpans(
			textView,
			drawingContext,
			firstOffset: textView.VisualLines[0].FirstDocumentLine.Offset,
			lastOffset: textView.VisualLines[^1].LastDocumentLine.EndOffset
		);
	}

	private void DrawLines(TextView textView, DrawingContext drawingContext, TextDocument document, DiffLineSpan span, int first, int last)
	{
		var builder = new BackgroundGeometryBuilder { AlignToWholePixels = true, ExtendToFullWidthAtLineEnd = true };

		builder.AddSegment(
			textView,

			new TextSegment
			{
				StartOffset = document.GetLineByNumber(first + 1).Offset,
				EndOffset = LineEndWithDelimiter(document.GetLineByNumber(last + 1)),
			}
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

		drawingContext.DrawRectangle(GetInlineBrush(span.Kind), null, new Rect(x: 0.0, y, width: GetViewWidth(textView), height: MarkerHeight));
	}

	private void DrawInlineSpans(TextView textView, DrawingContext drawingContext, int firstOffset, int lastOffset)
	{
		foreach (DiffInlineSpan inlineSpan in _highlights.InlineSpans)
		{
			if (inlineSpan.Range.EndOffset < firstOffset || inlineSpan.Range.Offset > lastOffset)
				continue;

			var segment = new TextSegment { StartOffset = inlineSpan.Range.Offset, EndOffset = inlineSpan.Range.EndOffset };
			Brush brush = GetInlineBrush(inlineSpan.Kind);

			foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, segment, false))
				drawingContext.DrawRectangle(brush, null, rect);
		}
	}

	private void HandleBrushChanged(object? sender, EventArgs e) => _textView.InvalidateLayer(Layer);

	private Brush GetLineBrush(DiffHighlightKind kind) => kind == DiffHighlightKind.Added ? AddedLineBrush : RemovedLineBrush;

	private Brush GetInlineBrush(DiffHighlightKind kind) => kind == DiffHighlightKind.Added ? AddedInlineBrush : RemovedInlineBrush;

	private static double GetViewWidth(TextView textView) =>
#if AVALONIA
		textView.Bounds.Width;
#else
		textView.ActualWidth;
#endif
}
