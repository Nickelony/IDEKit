using System.Diagnostics.CodeAnalysis;
using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia.Automation;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Utils;
using Nickelony.CodeKit.Editor.Avalonia.Media;
using Nickelony.CodeKit.Editor.Avalonia.Rendering;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Brush = Avalonia.Media.IBrush;
using Pen = Avalonia.Media.IPen;

namespace Nickelony.CodeKit.Editor.Avalonia.Folding;

#else
using System.Windows.Automation;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Utils;
using Nickelony.CodeKit.Editor.Wpf.Media;
using Nickelony.CodeKit.Editor.Wpf.Rendering;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Brush = System.Windows.Media.Brush;
using Pen = System.Windows.Media.Pen;

namespace Nickelony.CodeKit.Editor.Wpf.Folding;

#endif // AVALONIA

public sealed partial class FoldingChevronMargin
{
	// The chevron's half extent as a fraction of the reserved width, clamped so it stays legible in a narrow margin and modest in a wide one.
	private const double ChevronExtentFactor = 0.28;
	private const double MinimumChevronExtent = 2.0;
	private const double MaxChevronExtent = 4.0;

	private const double FallbackThickness = 1.4;

	/// <summary>
	/// The time of a full fade of the chevrons of the expanded folds, which is the transition of the folding controls
	/// of Visual Studio Code.
	/// </summary>
	internal static TimeSpan DefaultFadeDuration => TimeSpan.FromMilliseconds(500);

	private static readonly Brush s_fallbackBrush = new ArgbColor(A: 0xB4, R: 0x80, G: 0x80, B: 0x80).ToBrush();

	// The pen of the keys, which an unset ChevronPen coerces to.
	private readonly ThemePenSource _penSource;

	// How much of the chevrons of the expanded folds shows, which follows whether the pointer rests on the gutter.
	private readonly FadeTransition _fade;

	private FoldingManager? _foldingManager;

	// Whether the pointer rests anywhere on the gutter, which shows the chevron of every fold that starts on a visible line.
	private bool _isPointerOverGutter;

	/// <summary>
	/// Creates a margin
	/// whose chevrons take the pen of the keys <see cref="EditorResourceKeys.FoldingChevronMarginBrush"/>
	/// and <see cref="EditorResourceKeys.FoldingChevronMarginThickness"/>.
	/// </summary>
	public FoldingChevronMargin()
	{
		AutomationProperties.SetName(this, "Code folding");

		_penSource = new ThemePenSource(
			owner: this,
			brushKey: EditorResourceKeys.FoldingChevronMarginBrush,
			fallbackBrush: s_fallbackBrush,
			thicknessKey: EditorResourceKeys.FoldingChevronMarginThickness,
			FallbackThickness
		);

		_fade = new FadeTransition(InvalidateVisual);

		_penSource.Changed += (_, _) => CoerceValue(ChevronPenProperty);
		CoerceValue(ChevronPenProperty);
	}

	/// <include file="../../docs/FoldingChevronMargin.xml" path="doc/members/member[@name='FoldingManager']/*"/>
	public FoldingManager? FoldingManager
	{
		get => _foldingManager;
		set
		{
			if (ReferenceEquals(_foldingManager, value))
				return;

			_foldingManager = value;
			ForgetPointer();
			InvalidateVisual();
		}
	}

	/// <summary>Resolves the pen of the keys, which an unset <c>ChevronPen</c> coerces to.</summary>
	private Pen GetThemedChevronPen() => _penSource.Value;

	/// <summary>Reads the width the margin was last rendered at.</summary>
	/// <returns>The rendered width in device-independent units.</returns>
	private partial double GetRenderedWidth();

	/// <summary>
	/// Follows the pointer over the text area that holds the text view, which is the whole gutter, and stops following
	/// the previous one.
	/// </summary>
	/// <param name="textView">
	/// The text view the margin is attached to, or <see langword="null"/> when it is attached to none.
	/// </param>
	private partial void ListenToGutter(TextView? textView);

	/// <summary>Draws a geometry with the pen at a fraction of its opacity.</summary>
	/// <param name="drawingContext">The context to draw into.</param>
	/// <param name="pen">The pen that strokes the geometry.</param>
	/// <param name="geometry">The geometry to stroke.</param>
	/// <param name="opacity">The opacity from above <c>0</c> to below <c>1</c>.</param>
	private static partial void DrawFaded(DrawingContext drawingContext, Pen pen, StreamGeometry geometry, double opacity);

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size availableSize)
	{
		// The gutter keeps the width the editor's own folding margin reserved, so replacing that margin moves no text.
		double width = PixelSnapHelpers.RoundToOdd((double)GetValue(TextBlock.FontSizeProperty), PixelSnapHelpers.GetPixelSize(this).Width);
		return new Size(width, 0.0);
	}

	/// <summary>Draws the chevron of every fold that shows one in the pass.</summary>
	/// <param name="drawingContext">The context the margin draws into.</param>
	internal void Draw(DrawingContext drawingContext)
	{
		if (_foldingManager is not { } manager || TextView is not { } textView || !textView.VisualLinesValid)
			return;

		double width = GetRenderedWidth();

		if (!(width > 0.0))
			return;

		Size pixelSize = PixelSnapHelpers.GetPixelSize(this);

		double centerX = PixelSnapHelpers.PixelAlign(width / 2.0, pixelSize.Width);
		double extent = Math.Clamp(width * ChevronExtentFactor, MinimumChevronExtent, MaxChevronExtent);

		Pen pen = ChevronPen;
		double expandedOpacity = GetExpandedOpacity();

		foreach (VisualLine visualLine in textView.VisualLines)
		{
			FoldingSection? fold = FindFoldStartingOn(manager, visualLine);

			// Only a fold that starts on a visible line has a chevron, and a collapsed fold keeps its chevron so that it can be expanded again.
			if (fold is null)
				continue;

			double opacity = fold.IsFolded ? 1.0 : expandedOpacity;

			if (opacity <= 0.0)
				continue;

			double centerY = GetChevronCenterY(visualLine, textView, pixelSize);

			DrawChevron(drawingContext, pen, centerX, centerY, extent, pointsRight: fold.IsFolded, opacity);
		}
	}

	/// <summary>
	/// Records that the pointer rests on the gutter, which reveals the chevron of every expanded fold in the view.
	/// </summary>
	internal void TrackPointer()
	{
		if (_isPointerOverGutter)
			return;

		_isPointerOverGutter = true;
		_fade.FadeTo(visible: true, FadeDuration);
		InvalidateVisual();
	}

	/// <summary>Forgets the pointer, which hides the chevrons of the expanded folds.</summary>
	internal void ForgetPointer()
	{
		if (!_isPointerOverGutter)
			return;

		_isPointerOverGutter = false;
		_fade.FadeTo(visible: false, FadeDuration);
		InvalidateVisual();
	}

	/// <summary>
	/// Moves the fade of the chevrons on by a time, so a test passes time without waiting for the frames of the clock.
	/// </summary>
	/// <param name="elapsed">The time that passed.</param>
	internal void AdvanceFade(TimeSpan elapsed) => _fade.Advance(elapsed);

	/// <summary>Reads how much of the chevrons of the expanded folds shows.</summary>
	/// <returns>From <c>0</c>, hidden, to <c>1</c>, shown.</returns>
	internal double GetExpandedOpacity()
	{
		return ExpandedChevrons switch
		{
			FoldingChevronMode.Always => 1.0,
			FoldingChevronMode.Never => 0.0,
			_ => _fade.Value,
		};
	}

	/// <summary>Returns the text area that holds a text view, which owns the gutter that the margin sits in.</summary>
	/// <param name="textView">The text view, or <see langword="null"/> when the margin is attached to none.</param>
	/// <returns>The text area the text view serves; otherwise, <see langword="null"/>.</returns>
	private static TextArea? FindTextArea(TextView? textView) => (textView as IServiceProvider)?.GetService(typeof(TextArea)) as TextArea;

	/// <summary>
	/// Decides from the position of the pointer in the text area whether it rests on the gutter, which is left
	/// of the text view.
	/// </summary>
	/// <param name="pointerX">The horizontal position of the pointer in the space of the text area.</param>
	/// <param name="textViewLeft">
	/// The horizontal position of the left edge of the text view in the space of the text area.
	/// </param>
	private void HandleGutterPointer(double pointerX, double textViewLeft)
	{
		if (pointerX < textViewLeft)
			TrackPointer();
		else
			ForgetPointer();
	}

	/// <summary>Toggles the fold that starts on the line under the pointer.</summary>
	/// <param name="pointerY">The pointer position in the margin's vertical space.</param>
	/// <returns>
	/// <see langword="true"/> when a fold started on that line and was toggled; otherwise, <see langword="false"/>.
	/// </returns>
	internal bool ToggleFoldAt(double pointerY)
	{
		if (_foldingManager is not { } manager || !TryResolveVisualLine(pointerY, out VisualLine? visualLine))
			return false;

		// The chevron sits on the first line of its fold, so a press on any other row belongs to the editor.
		if (FindFoldStartingOn(manager, visualLine) is not { } fold)
			return false;

		fold.IsFolded = !fold.IsFolded;
		InvalidateVisual();

		return true;
	}

	/// <summary>Follows the visual lines of the text view the margin was attached to or detached from.</summary>
	/// <param name="oldTextView">
	/// The text view the margin was detached from, or <see langword="null"/> when it was attached to none.
	/// </param>
	/// <param name="newTextView">
	/// The text view the margin is attached to, or <see langword="null"/> when it is attached to none.
	/// </param>
	internal void Connect(TextView? oldTextView, TextView? newTextView)
	{
		if (oldTextView is not null)
		{
			oldTextView.VisualLinesChanged -= HandleVisualLinesChanged;
			oldTextView.ScrollOffsetChanged -= HandleVisualLinesChanged;
		}

		if (newTextView is not null)
		{
			// A scroll moves the folds that start in the view, and a relayout moves their rows, so both redraw the margin.
			newTextView.VisualLinesChanged += HandleVisualLinesChanged;
			newTextView.ScrollOffsetChanged += HandleVisualLinesChanged;
		}

		ListenToGutter(newTextView);

		_isPointerOverGutter = false;
		_fade.Jump(progress: 0.0);
		InvalidateVisual();
	}

	/// <summary>
	/// Returns the fold that starts on a visible line, or <see langword="null"/> when the line starts none.
	/// </summary>
	/// <param name="manager">The manager whose folds are searched.</param>
	/// <param name="visualLine">The visible line that may start a fold.</param>
	/// <returns>The first fold that starts on the line; otherwise, <see langword="null"/>.</returns>
	private static FoldingSection? FindFoldStartingOn(FoldingManager manager, VisualLine visualLine)
	{
		FoldingSection? fold = manager.GetNextFolding(visualLine.FirstDocumentLine.Offset);

		// A wrapped line holds several text rows, so a fold that starts on any of them belongs to this visual line.
		return fold is not null && fold.StartOffset <= visualLine.LastDocumentLine.EndOffset ? fold : null;
	}

	/// <summary>
	/// Returns the vertical middle of the first text row of a visible line, moved into the viewport's space.
	/// </summary>
	/// <param name="visualLine">The visible line whose first row is measured.</param>
	/// <param name="textView">The view that holds the line.</param>
	/// <param name="pixelSize">The size of a device pixel in the view.</param>
	/// <returns>The pixel-aligned vertical center the chevron is drawn on.</returns>
	private static double GetChevronCenterY(VisualLine visualLine, TextView textView, Size pixelSize)
	{
		double middle =
			visualLine.TextLines.Count > 0
				? visualLine.GetTextLineVisualYPosition(visualLine.TextLines[0], VisualYPosition.TextMiddle)
				: visualLine.VisualTop + (visualLine.Height / 2.0);

		// A stroke on a fractional coordinate spreads over two device pixels, so the center is moved onto a pixel boundary.
		return PixelSnapHelpers.PixelAlign(middle - textView.VerticalOffset, pixelSize.Height);
	}

	/// <summary>Draws a chevron whose tip points down for an expanded fold, or right for a collapsed one.</summary>
	/// <param name="drawingContext">The context to draw into.</param>
	/// <param name="pen">The pen that strokes the chevron.</param>
	/// <param name="centerX">The horizontal center of the chevron.</param>
	/// <param name="centerY">The vertical center of the chevron.</param>
	/// <param name="extent">Half the span of the arms, which is also how far the tip lies beyond them.</param>
	/// <param name="pointsRight">Whether the chevron points right instead of down.</param>
	/// <param name="opacity">The opacity of the chevron from above <c>0</c> to <c>1</c>.</param>
	private static void DrawChevron(
		DrawingContext drawingContext,
		Pen pen,
		double centerX,
		double centerY,
		double extent,
		bool pointsRight,
		double opacity
	)
	{
		double half = extent / 2.0;

		Point[] points = pointsRight
			? [new(centerX - half, centerY - extent), new(centerX + half, centerY), new(centerX - half, centerY + extent)]
			: [new(centerX - extent, centerY - half), new(centerX, centerY + half), new(centerX + extent, centerY - half)];

		// One open figure, so the pen's line join forms the tip instead of two strokes meeting at it.
		var geometry = new StreamGeometry();

		using (StreamGeometryContext context = geometry.Open())
		{
			StreamGeometrySeam.BeginFigure(context, points[0]);

			for (int index = 1; index < points.Length; index++)
				StreamGeometrySeam.LineTo(context, points[index]);

			StreamGeometrySeam.EndFigure(context);
		}

		StreamGeometrySeam.Freeze(geometry);

		if (opacity >= 1.0)
			drawingContext.DrawGeometry(null, pen, geometry);
		else
			DrawFaded(drawingContext, pen, geometry, opacity);
	}

	/// <summary>Resolves the visible line under a pointer position.</summary>
	/// <param name="pointerY">The pointer position in the margin's vertical space.</param>
	/// <param name="visualLine">The line under the position when one was found.</param>
	/// <returns><see langword="true"/> when a line was found; otherwise, <see langword="false"/>.</returns>
	private bool TryResolveVisualLine(double pointerY, [NotNullWhen(true)] out VisualLine? visualLine)
	{
		if (TextView is not { } textView || !textView.VisualLinesValid)
		{
			visualLine = null;
			return false;
		}

		visualLine = textView.GetVisualLineFromVisualTop(pointerY + textView.VerticalOffset);
		return visualLine is not null;
	}

	private void HandleVisualLinesChanged(object? sender, EventArgs e) => InvalidateVisual();
}
