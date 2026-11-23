using System.Collections.ObjectModel;
using System.Diagnostics.CodeAnalysis;
using Nickelony.CodeKit.Editor.Diagnostics;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.Text.Diagnostics;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Media;
using AvaloniaEdit.Document;
using AvaloniaEdit.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.Diagnostics;

#else
using ICSharpCode.AvalonEdit.Document;
using ICSharpCode.AvalonEdit.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using System.Windows;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.Diagnostics;

#endif // AVALONIA

/// <summary>Renders diagnostic underlines in a text view.</summary>
/// <remarks>
/// <list type="bullet">
/// <item>
/// <description>
/// <see cref="ApplySegments"/> anchors each segment to the document the view shows,
/// so an underline follows the edits made after it until the next <see cref="ApplySegments"/> replaces the set.
/// An insertion before a segment moves it, and a deletion over it shrinks it, or removes its underline
/// when the deletion covers it whole.
/// </description>
/// </item>
/// <item>
/// <description>A document replaced in the view draws nothing until the next <see cref="ApplySegments"/>.</description>
/// </item>
/// <item>
/// <description>
/// The colors of the underlines are the keys <see cref="EditorResourceKeys.DiagnosticsRendererErrorBrush"/>,
/// <see cref="EditorResourceKeys.DiagnosticsRendererWarningBrush"/>,
/// <see cref="EditorResourceKeys.DiagnosticsRendererInformationBrush"/> and
/// <see cref="EditorResourceKeys.DiagnosticsRendererHintBrush"/>, which the text view resolves, so a theme variant
/// switch repaints the view.
/// </description>
/// </item>
/// <item>
/// <description>A pen that the host assigns outranks its key, and its thickness is the host's.</description>
/// </item>
/// <item>
/// <description>
/// The renderer draws in <see cref="KnownLayer.Selection"/> by default, below the selection, and <see cref="Layer"/> describes
/// when to change it. <see cref="AttachAboveSelection"/> draws the underlines above the selection instead, so a selection
/// does not hide them.
/// </description>
/// </item>
/// <item>
/// <description>The renderer is single-threaded, so call its members from the thread that owns the view.</description>
/// </item>
/// <item>
/// <description>
/// <see cref="GeometryOptions"/> sets the shape of the underline of each severity and the layout of a squiggle,
/// and leaves the colors and the thickness to the pens.
/// </description>
/// </item>
/// </list>
/// </remarks>
public sealed class DiagnosticsRenderer : IBackgroundRenderer
{
	/// <summary>
	/// The width below which an underline rectangle is widened, so a rectangle that would render as a hairline
	/// stays visible.
	/// </summary>
	internal const double MinimumRenderableRectangleWidth = 2.0;

	// The thickness that the default squiggle layout is sized for: the inset of a squiggle covers half of it and the miter tip of a trough.
	private const double SquiggleThickness = 1.0;

	private const double HintThickness = 1.5;

	// The dash lengths are multiples of the thickness, so a hint reads as dots beside the solid squiggles.
	private static readonly double[] s_hintDashPattern = [1.0, 3.0];

	private static readonly Brush s_fallbackErrorBrush = new ArgbColor(A: 0xE0, R: 0xDC, G: 0x4C, B: 0x3C).ToBrush();
	private static readonly Brush s_fallbackWarningBrush = new ArgbColor(A: 0xE0, R: 0xE2, G: 0xA5, B: 0x2C).ToBrush();
	private static readonly Brush s_fallbackInformationBrush = new ArgbColor(A: 0xE0, R: 0x58, G: 0xAA, B: 0xFF).ToBrush();
	private static readonly Brush s_fallbackHintBrush = new ArgbColor(A: 0xC0, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	private readonly ThemePenSource _errorPenSource;
	private readonly ThemePenSource _warningPenSource;
	private readonly ThemePenSource _informationPenSource;
	private readonly ThemePenSource _hintPenSource;

	// A pen that the host assigned, which outranks the pen of the key.
	private Pen? _errorPen;
	private Pen? _warningPen;
	private Pen? _informationPen;
	private Pen? _hintPen;

	// Reused across geometry builds: the lists are consumed synchronously while a build runs, so a build
	// allocates nothing for the batching. The segment is reused the same way; it is
	// mutable state of a single-threaded renderer (see the type remarks).
	private readonly List<Rect> _errorRects = [];
	private readonly List<Rect> _warningRects = [];
	private readonly List<Rect> _informationRects = [];
	private readonly List<Rect> _hintRects = [];

	private readonly TextSegment _segment = new();
	private readonly UnderlineFigureBuilder _figureBuilder = new();

	// The geometry of the last build, one batched geometry per severity (null when no rectangle of the severity was visible), and the
	// key of the view and segments state it was built for. A pass whose key matches draws these without collecting rectangles.
	private UnderlineCacheKey? _geometryKey;

	private StreamGeometry? _errorGeometry;
	private StreamGeometry? _warningGeometry;
	private StreamGeometry? _informationGeometry;
	private StreamGeometry? _hintGeometry;

	// Advances whenever the applied set changes or is cleared, so the segment set and its severities are a component of the key.
	private int _segmentGeneration;

	private readonly TextView _textView;

	// The overlay that draws above the selection while it is attached, or null while the underlines draw in the layer.
	private DiagnosticsOverlay? _overlay;

	// The layer the host assigned, or null while the renderer is on its default.
	private KnownLayer? _layer;

	// The applied segments, anchored to the document they were applied to; null stands for no applied set.
	private TextSegmentCollection<UnderlineSegment>? _segments;
	private UnderlineSegment[] _segmentsByIndex = [];
	private TextDocument? _segmentsDocument;

	/// <summary>The pen that draws error underlines.</summary>
	/// <remarks>
	/// The getter returns the pen
	/// the host assigned, or a pen of the brush of <see cref="EditorResourceKeys.DiagnosticsRendererErrorBrush"/>.
	/// Assigning <see langword="null"/> returns to the key, and an assignment redraws the layer.
	/// </remarks>
	[AllowNull]
	public Pen ErrorPen
	{
		get => _errorPen ?? _errorPenSource.Value;
		set
		{
			_errorPen = value;
			Invalidate();
		}
	}

	/// <summary>The pen that draws warning underlines.</summary>
	/// <remarks>
	/// The getter returns the pen
	/// the host assigned, or a pen of the brush of <see cref="EditorResourceKeys.DiagnosticsRendererWarningBrush"/>.
	/// Assigning <see langword="null"/> returns to the key, and an assignment redraws the layer.
	/// </remarks>
	[AllowNull]
	public Pen WarningPen
	{
		get => _warningPen ?? _warningPenSource.Value;
		set
		{
			_warningPen = value;
			Invalidate();
		}
	}

	/// <summary>The pen that draws information underlines.</summary>
	/// <remarks>
	/// The getter returns the pen the host assigned,
	/// or a pen of the brush of <see cref="EditorResourceKeys.DiagnosticsRendererInformationBrush"/>.
	/// Assigning <see langword="null"/> returns to the key, and an assignment redraws the layer.
	/// </remarks>
	[AllowNull]
	public Pen InformationPen
	{
		get => _informationPen ?? _informationPenSource.Value;
		set
		{
			_informationPen = value;
			Invalidate();
		}
	}

	/// <summary>The pen that draws hint underlines.</summary>
	/// <remarks>
	/// The getter returns the pen the host assigned,
	/// or a dotted pen of the brush of <see cref="EditorResourceKeys.DiagnosticsRendererHintBrush"/>.
	/// Assigning <see langword="null"/> returns to the key, and an assignment redraws the layer.
	/// </remarks>
	[AllowNull]
	public Pen HintPen
	{
		get => _hintPen ?? _hintPenSource.Value;
		set
		{
			_hintPen = value;
			Invalidate();
		}
	}

	/// <summary>
	/// The shape of the underline of each severity and the layout of a squiggle;
	/// defaults to <see cref="UnderlineGeometryOptions.Default"/>.
	/// </summary>
	/// <exception cref="ArgumentNullException">The assigned options are <see langword="null"/>.</exception>
	/// <remarks>
	/// Assigning options discards the geometry built so far and redraws the layer, so the next pass draws
	/// the new shapes.
	/// </remarks>
	public UnderlineGeometryOptions GeometryOptions
	{
		get => _figureBuilder.Options;
		set
		{
			ArgumentNullException.ThrowIfNull(value);

			_figureBuilder.Options = value;
			_geometryKey = null;

			Invalidate();
		}
	}

	/// <param name="textView">
	/// The text view whose document the segments anchor to, and whose layer the renderer redraws when they change.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="textView"/> is <see langword="null"/>.</exception>
	public DiagnosticsRenderer(TextView textView)
	{
		ArgumentNullException.ThrowIfNull(textView);

		_textView = textView;

		_errorPenSource = new ThemePenSource(
			owner: textView,
			brushKey: EditorResourceKeys.DiagnosticsRendererErrorBrush,
			fallbackBrush: s_fallbackErrorBrush,
			thickness: SquiggleThickness
		);

		_warningPenSource = new ThemePenSource(
			owner: textView,
			brushKey: EditorResourceKeys.DiagnosticsRendererWarningBrush,
			fallbackBrush: s_fallbackWarningBrush,
			thickness: SquiggleThickness
		);

		_informationPenSource = new ThemePenSource(
			owner: textView,
			brushKey: EditorResourceKeys.DiagnosticsRendererInformationBrush,
			fallbackBrush: s_fallbackInformationBrush,
			thickness: SquiggleThickness
		);

		_hintPenSource = new ThemePenSource(
			owner: textView,
			brushKey: EditorResourceKeys.DiagnosticsRendererHintBrush,
			fallbackBrush: s_fallbackHintBrush,
			thickness: HintThickness,
			dashPattern: s_hintDashPattern
		);

		void Redraw(object? sender, EventArgs e) => Invalidate();

		_errorPenSource.Changed += Redraw;
		_warningPenSource.Changed += Redraw;
		_informationPenSource.Changed += Redraw;
		_hintPenSource.Changed += Redraw;
	}

	/// <summary>The layer the renderer draws in when it is a background renderer of the view.</summary>
	/// <remarks>
	/// Defaults to <see cref="KnownLayer.Selection"/>; assign a different layer before attaching when the view
	/// has no text area. <see cref="DiagnosticsControllerFactory"/> adds a renderer whose layer the host assigned, even
	/// to <see cref="KnownLayer.Selection"/>, to the background renderers of the view, so that assignment keeps the underlines in
	/// that layer, below the selection.
	/// </remarks>
	public KnownLayer Layer
	{
		get => _layer ?? KnownLayer.Selection;
		set => _layer = value;
	}

	/// <summary>Whether the host assigned <see cref="Layer"/>, even to its default, which a factory reads to leave the drawing in that layer.</summary>
	public bool HasAssignedLayer => _layer is not null;

	/// <summary>Whether <see cref="AttachAboveSelection"/> drew the underlines in the layer above the selection and nothing has removed it.</summary>
	public bool IsAboveSelection => _overlay is not null;

	/// <summary>The number of times the underline geometry was built from the visible segments.</summary>
	internal int GeometryBuildCount { get; private set; }

	/// <summary>
	/// Draws the underlines in a layer of their own above the selection of the view, so a selection never hides them,
	/// instead of in <see cref="Layer"/>.
	/// </summary>
	/// <returns>A subscription whose disposal removes the layer, after which the renderer draws in <see cref="Layer"/> again.</returns>
	/// <exception cref="InvalidOperationException">
	/// The caller is not on the thread that owns the text view, or the layer is attached already.
	/// </exception>
	/// <remarks>
	/// The layer draws below the text, like <see cref="Layer"/>, and above the selection, like the underlines of Visual Studio Code.
	/// A renderer that is also in the <c>BackgroundRenderers</c> of the view draws nothing there while the layer is attached.
	/// </remarks>
	public IDisposable AttachAboveSelection()
	{
		_textView.Dispatcher.VerifyAccess();

		if (_overlay is not null)
			throw new InvalidOperationException("The underlines are drawn above the selection already.");

		var overlay = new DiagnosticsOverlay(_textView, DrawUnderlines);

		_textView.InsertLayer(overlay, KnownLayer.Selection, LayerInsertionPosition.Above);
		_overlay = overlay;

		// The pass that the background renderers made no longer draws the underlines, so both layers repaint.
		_textView.InvalidateLayer(Layer);
		overlay.InvalidateVisual();

		return new ActionSubscription(() => DetachOverlay(overlay));
	}

	private void DetachOverlay(DiagnosticsOverlay overlay)
	{
		if (!ReferenceEquals(_overlay, overlay))
			return;

		_overlay = null;

		_textView.Layers.Remove(overlay);
		overlay.Dispose();

		_textView.InvalidateLayer(Layer);
	}

	// Repaints the layer that draws the underlines.
	private void Invalidate()
	{
		if (_overlay is { } overlay)
			overlay.InvalidateVisual();
		else
			_textView.InvalidateLayer(Layer);
	}

	/// <summary>
	/// Replaces the underlined segments with a new set, anchored to the document
	/// the view shows now, and redraws the layer.
	/// </summary>
	/// <param name="segments">
	/// The segments to underline; the renderer copies them, and an empty list underlines nothing.
	/// </param>
	/// <exception cref="ArgumentNullException"><paramref name="segments"/> is <see langword="null"/>.</exception>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// Each range is clamped to the document. A range that is empty
	/// after the clamp marks a position, which underlines one character and survives every edit, while a range
	/// that a deletion empties underlines nothing, so replacing the whole text empties every span. The offsets are read
	/// against the document as it is when the call runs, so a set computed for older text underlines at its offsets
	/// in the current text until the next set. A view without a document holds no segments.
	/// </remarks>
	public void ApplySegments(IReadOnlyList<DiagnosticSegment> segments)
	{
		ArgumentNullException.ThrowIfNull(segments);

		_textView.Dispatcher.VerifyAccess();

		if (_textView.Document is not TextDocument document)
		{
			ClearSegments();
			return;
		}

		// The set changes below, so a geometry built for the earlier one must not match any key from here on, even if the call throws part-way.
		_segmentGeneration++;

		TextSegmentCollection<UnderlineSegment> anchored =
			_segments is not null && ReferenceEquals(_segmentsDocument, document) ? _segments : new TextSegmentCollection<UnderlineSegment>(document);

		anchored.Clear();

		int textLength = document.TextLength;
		var byIndex = new UnderlineSegment[segments.Count];

		for (int index = 0; index < segments.Count; index++)
		{
			DiagnosticSegment segment = segments[index];

			int startOffset = Math.Min(segment.Range.Offset, textLength);
			int endOffset = Math.Min(segment.Range.EndOffset, textLength);

			byIndex[index] = new UnderlineSegment(index, segment.Severity, marksPosition: endOffset == startOffset)
			{
				StartOffset = startOffset,
				EndOffset = endOffset,
			};

			anchored.Add(byIndex[index]);
		}

		_segments = anchored;
		_segmentsByIndex = byIndex;
		_segmentsDocument = document;

		Invalidate();
	}

	/// <summary>Removes every underlined segment and redraws the layer.</summary>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	public void ClearSegments()
	{
		_textView.Dispatcher.VerifyAccess();

		if (_segments is null)
			return;

		_segmentGeneration++;
		_segments = null;
		_segmentsByIndex = [];
		_segmentsDocument = null;

		// Nothing draws until the next apply, so the geometry of the cleared set is released.
		_geometryKey = null;
		_errorGeometry = null;
		_warningGeometry = null;
		_informationGeometry = null;
		_hintGeometry = null;

		Invalidate();
	}

	/// <summary>Returns where an applied segment sits in the document as it is now.</summary>
	/// <param name="index">The position of the segment in the list that <see cref="ApplySegments"/> took.</param>
	/// <param name="range">
	/// Receives the anchored range of the segment; an empty range at its offset for a position.
	/// </param>
	/// <returns>
	/// <see langword="true"/> when the segment still has text to underline, or marks a position;
	/// <see langword="false"/> when a deletion removed its text, the index is outside the applied list, or the view
	/// shows another document.
	/// </returns>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	public bool TryGetSegmentRange(int index, out TextRange range)
	{
		_textView.Dispatcher.VerifyAccess();

		range = default;

		if (_segments is null || !ReferenceEquals(_textView.Document, _segmentsDocument) || index < 0 || index >= _segmentsByIndex.Length)
			return false;

		UnderlineSegment segment = _segmentsByIndex[index];

		if (segment.Length == 0 && !segment.MarksPosition)
			return false;

		range = new TextRange(segment.StartOffset, segment.Length);
		return true;
	}

	/// <summary>Finds the applied segment that covers an offset of the document as it is now.</summary>
	/// <param name="offset">The zero-based offset in the current document.</param>
	/// <param name="index">
	/// Receives the position of the segment in the list that <see cref="ApplySegments"/> took,
	/// or <c>-1</c> when no segment covers the offset.
	/// </param>
	/// <returns><see langword="true"/> when a segment covers the offset; otherwise, <see langword="false"/>.</returns>
	/// <exception cref="InvalidOperationException">The caller is not on the thread that owns the text view.</exception>
	/// <remarks>
	/// A segment covers the offsets from its anchored start up to its anchored end,
	/// and a position covers its own offset, as <c>Diagnostic.ContainsOffset</c> reads a range; a position at the end
	/// of the document also covers the last character, where it is painted. Where several segments cover the offset,
	/// the first one in the applied list answers.
	/// </remarks>
	public bool TryFindSegmentAt(int offset, out int index)
	{
		_textView.Dispatcher.VerifyAccess();

		index = -1;

		if (_segments is null || _textView.Document is not TextDocument document || !ReferenceEquals(document, _segmentsDocument))
			return false;

		foreach (UnderlineSegment segment in _segments.FindSegmentsContaining(offset))
		{
			if (segment.Covers(offset) && (index < 0 || segment.Index < index))
				index = segment.Index;
		}

		// A position at the end of the document has no character of its own, so it is painted on the last one and found there too.
		int textLength = document.TextLength;

		if (textLength > 0 && offset == textLength - 1)
		{
			foreach (UnderlineSegment segment in _segments.FindSegmentsContaining(textLength))
			{
				if (segment.MarksPosition && segment.StartOffset == textLength && (index < 0 || segment.Index < index))
					index = segment.Index;
			}
		}

		return index >= 0;
	}

	/// <inheritdoc/>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="textView"/> or <paramref name="drawingContext"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A position at the end of the document paints its last character.
	/// A range paints only the rows that hold one of its characters, so a range that ends at the first
	/// column of a row, as one over a line break does, paints nothing on that row. Error, Warning, and Information draw
	/// a zig-zag underline, Hint draws a straight one, and None draws nothing; a host that needs different
	/// underline shapes adds its own <see cref="IBackgroundRenderer"/>. A pass reuses the previous underline geometry
	/// until the view lays out again or scrolls, the document changes, or the applied segments change; a pen assigned
	/// between passes applies to the next pass.
	/// </remarks>
	public void Draw(TextView textView, DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(textView);
		ArgumentNullException.ThrowIfNull(drawingContext);

		// The overlay draws while it is attached, so the layer pass of a renderer that is also in the background renderers adds nothing.
		if (_overlay is null)
			DrawUnderlines(textView, drawingContext);
	}

	// Draws the underlines of the applied segments that the view shows.
	private void DrawUnderlines(TextView textView, DrawingContext drawingContext)
	{
		// The renderer runs inside a render pass; a view that has not completed a layout pass
		// (its visual lines are invalid) or has no document cannot be drawn against.
		if (!textView.VisualLinesValid || textView.Document is null)
			return;

		// Anchors of another document describe text this view does not show.
		if (_segments is null || _segments.Count == 0 || !ReferenceEquals(textView.Document, _segmentsDocument))
			return;

		// The visual-line list is captured once, right after the validity check, and shared by every
		// visibility test below instead of being re-read through the view per segment.
		ReadOnlyCollection<VisualLine> visualLines = textView.VisualLines;

		// A valid visual-line state can still be empty (for example before layout completed), and the
		// render pass must draw nothing in that case instead of indexing an empty list.
		if (visualLines.Count == 0)
			return;

		TextDocument document = textView.Document;
		Vector scrollOffset = textView.ScrollOffset;

		// Invariant: the rectangles that the view reports for the applied segments are a function of exactly these inputs, so a geometry
		// built for a key that matches is the geometry this pass would build. A document change moves the anchored segments, and a new
		// applied set advances the generation.

		// The view replaces its visual-line collection whenever it lays out again (text, font, wrapping, size, and flow changes all do),
		// but it moves the scroll offset before that, so the offset is part of the key.

		// The pens are not inputs: the geometry holds no pen, and every pass strokes it with the pen the renderer holds at that time.
		var key = new UnderlineCacheKey(
			visualLines,
			scrollOffsetX: scrollOffset.X,
			scrollOffsetY: scrollOffset.Y,
			documentVersion: document.Version,
			segmentGeneration: _segmentGeneration
		);

		if (_geometryKey is not UnderlineCacheKey builtKey || !builtKey.Matches(key))
		{
			RebuildGeometries(textView, document, visualLines, segments: _segments);
			_geometryKey = key;
		}

		DrawUnderline(drawingContext, _errorGeometry, ErrorPen);
		DrawUnderline(drawingContext, _warningGeometry, WarningPen);
		DrawUnderline(drawingContext, _informationGeometry, InformationPen);
		DrawUnderline(drawingContext, _hintGeometry, HintPen);
	}

	/// <summary>
	/// Collects the visible rectangles of the applied segments per severity and builds one batched geometry
	/// for each severity.
	/// </summary>
	/// <param name="textView">The text view the rectangles are measured in.</param>
	/// <param name="document">The document the view shows.</param>
	/// <param name="visualLines">The visual lines of the view, which bound the visible offset range.</param>
	/// <param name="segments">The applied segments of the document.</param>
	private void RebuildGeometries(
		TextView textView,
		TextDocument document,
		ReadOnlyCollection<VisualLine> visualLines,
		TextSegmentCollection<UnderlineSegment> segments
	)
	{
		int visibleStartOffset = visualLines[0].FirstDocumentLine.Offset;
		int visibleEndOffset = visualLines[^1].LastDocumentLine.EndOffset;

		// Rectangles are collected per severity so each pen strokes one geometry per severity
		// instead of one geometry per segment; the fields are cleared instead of reallocated.
		_errorRects.Clear();
		_warningRects.Clear();
		_informationRects.Clear();
		_hintRects.Clear();

		// The collection answers the segments that touch the visible range, so the segments of the lines off screen cost nothing.
		foreach (UnderlineSegment segment in segments.FindOverlappingSegments(visibleStartOffset, visibleEndOffset - visibleStartOffset))
		{
			List<Rect>? rects = segment.Severity switch
			{
				DiagnosticSeverity.Error => _errorRects,
				DiagnosticSeverity.Warning => _warningRects,
				DiagnosticSeverity.Information => _informationRects,
				DiagnosticSeverity.Hint => _hintRects,
				_ => null,
			};

			// A deletion that covered the whole segment left no text to underline.
			if (rects is null || (segment.Length == 0 && !segment.MarksPosition))
				continue;

			// Normalization runs before the visibility test: a position becomes a length-1
			// segment, and the test must use the normalized offsets because those are the
			// offsets the underline is drawn for.
			if (TextRange.Normalize(new TextRange(segment.StartOffset, segment.Length), document.TextLength) is not TextRange normalizedRange)
				continue;

			int startOffset = normalizedRange.Offset;
			int endOffset = normalizedRange.EndOffset;

			if (!IntersectsVisibleRange(visibleStartOffset, visibleEndOffset, startOffset, endOffset))
				continue;

			_segment.StartOffset = startOffset;
			_segment.EndOffset = endOffset;

			int firstRect = rects.Count;

			foreach (Rect rect in BackgroundGeometryBuilder.GetRectsForSegment(textView, _segment, false))
			{
				if (rect.Height <= 0.0)
					continue;

				// Rectangles narrower than the minimum (end-of-file diagnostics, empty lines, thin glyphs)
				// are widened instead of dropped so the underline stays visible.
				rects.Add(EnsureRenderableWidth(rect));
			}

			DropRectanglesOfTheRowWhereTheRangeEnds(textView, document, endOffset, rects, firstRect);
		}

		// The geometries are assigned together after every build step succeeded, so a throwing rectangle query leaves the previous build whole.
		StreamGeometry? errorGeometry = CreateGeometry(_errorRects, FigureBuilderFor(DiagnosticSeverity.Error));
		StreamGeometry? warningGeometry = CreateGeometry(_warningRects, FigureBuilderFor(DiagnosticSeverity.Warning));
		StreamGeometry? informationGeometry = CreateGeometry(_informationRects, FigureBuilderFor(DiagnosticSeverity.Information));
		StreamGeometry? hintGeometry = CreateGeometry(_hintRects, FigureBuilderFor(DiagnosticSeverity.Hint));

		_errorGeometry = errorGeometry;
		_warningGeometry = warningGeometry;
		_informationGeometry = informationGeometry;
		_hintGeometry = hintGeometry;

		GeometryBuildCount++;
	}

	/// <summary>
	/// Removes the rectangles that the text view measured on the row where a range ends at the row's first column,
	/// because no character of the range lies on that row.
	/// </summary>
	/// <param name="textView">The text view the rectangles are measured in.</param>
	/// <param name="document">The document the view shows.</param>
	/// <param name="endOffset">The exclusive end of the normalized range.</param>
	/// <param name="rects">The collected rectangles of one severity.</param>
	/// <param name="firstRect">The index in <paramref name="rects"/> of the first rectangle of this range.</param>
	/// <remarks>
	/// The view measures a zero-width rectangle at the first column of the row that a range ends at, which a range
	/// over a line break or over a whole wrapped row does. A single rectangle is the mark of a position,
	/// such as one at the end of the document, so it stays.
	/// </remarks>
	private static void DropRectanglesOfTheRowWhereTheRangeEnds(
		TextView textView,
		TextDocument document,
		int endOffset,
		List<Rect> rects,
		int firstRect
	)
	{
		if (rects.Count - firstRect < 2)
			return;

		DocumentLine line = document.GetLineByOffset(endOffset);

		if (textView.GetVisualLine(line.LineNumber) is not VisualLine visualLine)
			return;

		int visualColumn = visualLine.GetVisualColumn(endOffset - line.Offset);
		var row = visualLine.GetTextLine(visualColumn);

		if (visualColumn != visualLine.GetTextLineVisualStartColumn(row))
			return;

		// The view puts each rectangle at the top of its row, so the rectangles of the row match that top within rounding.
		double rowTop = visualLine.GetTextLineVisualYPosition(row, VisualYPosition.LineTop) - textView.ScrollOffset.Y;

		for (int index = rects.Count - 1; index >= firstRect; index--)
		{
			if (Math.Abs(rects[index].Y - rowTop) < 0.5)
				rects.RemoveAt(index);
		}
	}

	/// <summary>
	/// Returns the figure builder that the options select for a severity; a kind that is not defined draws
	/// as a squiggle.
	/// </summary>
	private Func<Rect, IReadOnlyList<Point>> FigureBuilderFor(DiagnosticSeverity severity) =>
		_figureBuilder.Options.ShapeSelector(severity) == UnderlineShapeKind.Straight ? _figureBuilder.BuildStraight : _figureBuilder.BuildSquiggle;

	/// <summary>
	/// Determines whether the normalized segment can intersect the document range that is currently visible.
	/// </summary>
	private static bool IntersectsVisibleRange(int visibleStartOffset, int visibleEndOffset, int startOffset, int endOffset)
	{
		// Segment ends are exclusive, so a segment ending where the visible range starts cannot be visible.
		// The upper bound is inclusive: a segment that begins on the last visible line is still visible.
		return endOffset > visibleStartOffset && startOffset <= visibleEndOffset;
	}

	/// <summary>
	/// Widens a rectangle narrower than <see cref="MinimumRenderableRectangleWidth"/> (an end-of-file diagnostic,
	/// an empty line, or a thin glyph) so the underline stays visible, and returns one at least that wide unchanged.
	/// </summary>
	/// <param name="rect">The rectangle measured for the diagnostic segment.</param>
	/// <returns>The rectangle to draw.</returns>
	internal static Rect EnsureRenderableWidth(Rect rect)
	{
		return rect.Width >= MinimumRenderableRectangleWidth
			? rect
			: new Rect(x: rect.X, y: rect.Y, width: MinimumRenderableRectangleWidth, height: rect.Height);
	}

	/// <summary>
	/// Writes one figure per rectangle into one geometry that stays immutable, so every later pass can stroke
	/// the same instance.
	/// </summary>
	/// <param name="rects">The rectangles to underline.</param>
	/// <param name="buildFigure">Builds the open polyline of one rectangle.</param>
	/// <returns>The finished geometry, or <see langword="null"/> when there is no rectangle to underline.</returns>
	private static StreamGeometry? CreateGeometry(List<Rect> rects, Func<Rect, IReadOnlyList<Point>> buildFigure)
	{
		if (rects.Count == 0)
			return null;

		var geometry = new StreamGeometry();

		using (StreamGeometryContext context = geometry.Open())
		{
			foreach (Rect rect in rects)
			{
				IReadOnlyList<Point> figure = buildFigure(rect);

				StreamGeometrySeam.BeginFigure(context, figure[0]);

				for (int index = 1; index < figure.Count; index++)
					StreamGeometrySeam.LineTo(context, figure[index]);

				StreamGeometrySeam.EndFigure(context);
			}
		}

		StreamGeometrySeam.Freeze(geometry);
		return geometry;
	}

	/// <summary>Strokes a batched underline geometry with a pen.</summary>
	/// <param name="drawingContext">The drawing context of the render pass.</param>
	/// <param name="geometry">The geometry to stroke; <see langword="null"/> draws nothing.</param>
	/// <param name="pen">The pen that strokes the geometry.</param>
	private static void DrawUnderline(DrawingContext drawingContext, StreamGeometry? geometry, Pen pen)
	{
		if (geometry is not null)
			drawingContext.DrawGeometry(null, pen, geometry);
	}

	/// <summary>One applied segment, whose offsets the collection moves with the edits of its document.</summary>
	private sealed class UnderlineSegment(int index, DiagnosticSeverity severity, bool marksPosition) : TextSegment
	{
		/// <summary>The position of the segment in the list that <see cref="ApplySegments"/> took.</summary>
		internal int Index { get; } = index;

		internal DiagnosticSeverity Severity { get; } = severity;

		/// <summary>
		/// Whether the applied range was empty, so the segment marks a position that no deletion removes.
		/// </summary>
		internal bool MarksPosition { get; } = marksPosition;

		internal bool Covers(int offset) => MarksPosition ? offset == StartOffset : offset >= StartOffset && offset < EndOffset;
	}
}
