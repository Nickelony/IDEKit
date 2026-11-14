using System.Collections.Specialized;
using System.Diagnostics;
#if AVALONIAEDIT
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using AvaloniaEdit;
using AvaloniaEdit.Editing;
using AvaloniaEdit.Folding;
using AvaloniaEdit.Rendering;
using AvaloniaEdit.Utils;
using Nickelony.CodeKit.Editor.Avalonia.Folding;
using Nickelony.Toolkit.AsyncCoordination.Avalonia;
using Nickelony.Toolkit.Theming.Avalonia;
#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Editing;
using ICSharpCode.AvalonEdit.Folding;
using ICSharpCode.AvalonEdit.Rendering;
using ICSharpCode.AvalonEdit.Utils;
using Nickelony.CodeKit.Editor.Wpf.Folding;
using Nickelony.Toolkit.AsyncCoordination.Wpf;
using Nickelony.Toolkit.Theming.Wpf;
#endif // AVALONIAEDIT

namespace Nickelony.Samples;

/// <summary>
/// Replaces the chevron margin of one editor with a margin that fades the chevrons of the expanded folds in and out as the pointer enters and
/// leaves the gutter, while the chevrons of the collapsed folds stay.
/// </summary>
/// <remarks>
/// The margin of the library draws an expanded fold's chevron only while the pointer is over the margin itself, and draws it at once. The
/// replacement takes the folds and the chevron pen from the library's margin, which stays in the gutter with no width. The gutter refuses a
/// change while it raises its change event, so a margin that joins or leaves is replaced or released after the event, and a joining margin is
/// hidden at once so that it never draws a frame.
/// </remarks>
internal sealed class SampleFadingFoldMargins : IDisposable
{
	/// <summary>The time of a full fade, which is the transition of the folding controls in the style sheet of Visual Studio Code.</summary>
	private const double FadeSeconds = 0.5;

	private readonly TextArea _textArea;
	private readonly UiDispatcher _dispatcher;
	private readonly Dictionary<FoldingChevronMargin, FadingChevronMargin> _replacements = [];
	private readonly SampleFrameTimer _timer;
	private readonly Stopwatch _clock = Stopwatch.StartNew();

	private TimeSpan _lastFrame;

	private double _progress;
	private double _direction;

	private bool _isReconcilePending;
	private bool _isDisposed;

	/// <param name="editor">The editor whose chevron margins get the fade.</param>
	internal SampleFadingFoldMargins(TextEditor editor)
	{
		_textArea = editor.TextArea;
		_dispatcher = UiDispatcher.From(editor.Dispatcher);
		_timer = new SampleFrameTimer(HandleFrame);

		foreach (FoldingChevronMargin margin in _textArea.LeftMargins.OfType<FoldingChevronMargin>().ToList())
			Attach(margin);

		_textArea.LeftMargins.CollectionChanged += HandleMarginsChanged;

#if AVALONIAEDIT
		_textArea.PointerMoved += HandlePointerMoved;
		_textArea.PointerExited += HandlePointerExited;
#else
		_textArea.MouseMove += HandleMouseMove;
		_textArea.MouseLeave += HandleMouseLeave;
#endif
	}

	/// <summary>Redraws the chevrons, whose pen follows the theme the margin of the library holds.</summary>
	internal void ApplyTheme(SampleTheme theme)
	{
		foreach (FadingChevronMargin replacement in _replacements.Values)
			replacement.InvalidateVisual();
	}

	public void Dispose()
	{
		_isDisposed = true;
		_timer.Stop();
		_textArea.LeftMargins.CollectionChanged -= HandleMarginsChanged;

#if AVALONIAEDIT
		_textArea.PointerMoved -= HandlePointerMoved;
		_textArea.PointerExited -= HandlePointerExited;
#else
		_textArea.MouseMove -= HandleMouseMove;
		_textArea.MouseLeave -= HandleMouseLeave;
#endif

		foreach (FoldingChevronMargin margin in _replacements.Keys.ToList())
			Detach(margin);
	}

	private void Attach(FoldingChevronMargin margin)
	{
		var replacement = new FadingChevronMargin(margin) { ExpandedOpacity = Eased(_progress) };
		var margins = _textArea.LeftMargins;

		margins.Insert(margins.IndexOf(margin), replacement);
		_replacements[margin] = replacement;

		SetShown(margin, shown: false);
	}

	private void Detach(FoldingChevronMargin margin)
	{
		if (!_replacements.Remove(margin, out FadingChevronMargin? replacement))
			return;

		_textArea.LeftMargins.Remove(replacement);

		SetShown(margin, shown: true);
	}

	private static void SetShown(FoldingChevronMargin margin, bool shown)
	{
#if AVALONIAEDIT
		margin.IsVisible = shown;
#else
		margin.Visibility = shown ? Visibility.Visible : Visibility.Collapsed;
#endif
	}

	private void HandleMarginsChanged(object? sender, NotifyCollectionChangedEventArgs e)
	{
		if (e.NewItems is not null)
		{
			foreach (FoldingChevronMargin margin in e.NewItems.OfType<FoldingChevronMargin>())
				SetShown(margin, shown: false);
		}

		if (_isReconcilePending)
			return;

		_isReconcilePending = true;
		_dispatcher.Post(Reconcile);
	}

	private void Reconcile()
	{
		_isReconcilePending = false;

		if (_isDisposed)
			return;

		var margins = _textArea.LeftMargins;

		foreach (FoldingChevronMargin margin in _replacements.Keys.Where(margin => !margins.Contains(margin)).ToList())
			Detach(margin);

		foreach (FoldingChevronMargin margin in margins.OfType<FoldingChevronMargin>().Where(margin => !_replacements.ContainsKey(margin)).ToList())
			Attach(margin);
	}

#if AVALONIAEDIT
	private void HandlePointerMoved(object? sender, PointerEventArgs e) => FadeTo(IsOverGutter(e.GetPosition(_textArea).X));

	private void HandlePointerExited(object? sender, PointerEventArgs e) => FadeTo(visible: false);

	private bool IsOverGutter(double x) => x < (_textArea.TextView.TranslatePoint(new Point(0, 0), _textArea)?.X ?? 0.0);
#else
	private void HandleMouseMove(object sender, MouseEventArgs e) => FadeTo(IsOverGutter(e.GetPosition(_textArea).X));

	private void HandleMouseLeave(object sender, MouseEventArgs e) => FadeTo(visible: false);

	private bool IsOverGutter(double x) => x < _textArea.TextView.TranslatePoint(new Point(0, 0), _textArea).X;
#endif // AVALONIAEDIT

	private void FadeTo(bool visible)
	{
		double direction = visible ? 1.0 : -1.0;

		if (_direction == direction || (visible && _progress >= 1.0) || (!visible && _progress <= 0.0))
			return;

		// A user who turned animation effects off sees the chevrons appear and disappear at once.
		if (!MotionPreference.AreAnimationsEnabled)
		{
			_direction = 0.0;
			_timer.Stop();
			_progress = visible ? 1.0 : 0.0;

			ApplyProgress();

			return;
		}

		_direction = direction;
		_lastFrame = _clock.Elapsed;

		_timer.Start();
	}

	private void HandleFrame()
	{
		TimeSpan now = _clock.Elapsed;
		double seconds = (now - _lastFrame).TotalSeconds;

		_lastFrame = now;
		_progress = Math.Clamp(_progress + (_direction * seconds / FadeSeconds), 0.0, 1.0);

		ApplyProgress();

		if ((_direction > 0.0 && _progress >= 1.0) || (_direction < 0.0 && _progress <= 0.0))
		{
			_direction = 0.0;
			_timer.Stop();
		}
	}

	private void ApplyProgress()
	{
		foreach (FadingChevronMargin replacement in _replacements.Values)
		{
			replacement.ExpandedOpacity = Eased(_progress);
			replacement.InvalidateVisual();
		}
	}

	private static double Eased(double progress) => progress * progress * (3.0 - (2.0 * progress));

	/// <summary>Draws the chevrons of the folds that the margin of the library holds, and toggles a fold on a press of its first row.</summary>
	private sealed class FadingChevronMargin : AbstractMargin
	{
		// The same extent rule as the margin of the library: a fraction of the reserved width, clamped.
		private const double ChevronExtentFactor = 0.28;
		private const double MinimumChevronExtent = 2.0;
		private const double MaxChevronExtent = 4.0;

		private readonly FoldingChevronMargin _source;

		internal FadingChevronMargin(FoldingChevronMargin source) => _source = source;

		/// <summary>How much of the chevrons of the expanded folds shows, from <c>0</c> to <c>1</c>.</summary>
		internal double ExpandedOpacity { get; set; }

		/// <inheritdoc/>
		protected override Size MeasureOverride(Size availableSize)
		{
			// The gutter keeps the width the margin of the library reserved, so replacing it moves no text.
			double width = PixelSnapHelpers.RoundToOdd((double)GetValue(TextBlock.FontSizeProperty), PixelSnapHelpers.GetPixelSize(this).Width);
			return new Size(width, 0.0);
		}

#if AVALONIAEDIT
		/// <inheritdoc/>
		public override void Render(DrawingContext drawingContext)
		{
			// A margin draws nothing that a press can hit unless it fills its area.
			drawingContext.DrawRectangle(Brushes.Transparent, pen: null, new Rect(Bounds.Size));
			Draw(drawingContext, Bounds.Width);
		}

		/// <inheritdoc/>
		protected override void OnPointerPressed(PointerPressedEventArgs e)
		{
			base.OnPointerPressed(e);

			if (!e.Handled && e.GetCurrentPoint(this).Properties.PointerUpdateKind == PointerUpdateKind.LeftButtonPressed && ToggleFoldAt(e.GetPosition(this).Y))
				e.Handled = true;
		}
#else
		/// <inheritdoc/>
		protected override void OnRender(DrawingContext drawingContext) => Draw(drawingContext, RenderSize.Width);

		/// <inheritdoc/>
		protected override HitTestResult HitTestCore(PointHitTestParameters hitTestParameters) =>
			new PointHitTestResult(this, hitTestParameters.HitPoint);

		/// <inheritdoc/>
		protected override void OnMouseLeftButtonDown(MouseButtonEventArgs e)
		{
			base.OnMouseLeftButtonDown(e);

			if (!e.Handled && ToggleFoldAt(e.GetPosition(this).Y))
				e.Handled = true;
		}
#endif // AVALONIAEDIT

		/// <inheritdoc/>
#if AVALONIAEDIT
		protected override void OnTextViewChanged(TextView? oldTextView, TextView? newTextView)
#else
		protected override void OnTextViewChanged(TextView oldTextView, TextView newTextView)
#endif
		{
			if (oldTextView is not null)
			{
				oldTextView.VisualLinesChanged -= HandleVisualLinesChanged;
				oldTextView.ScrollOffsetChanged -= HandleVisualLinesChanged;
			}

			base.OnTextViewChanged(oldTextView, newTextView);

			if (newTextView is not null)
			{
				newTextView.VisualLinesChanged += HandleVisualLinesChanged;
				newTextView.ScrollOffsetChanged += HandleVisualLinesChanged;
			}
		}

		private void HandleVisualLinesChanged(object? sender, EventArgs e) => InvalidateVisual();

		private void Draw(DrawingContext drawingContext, double width)
		{
			if (_source.FoldingManager is not { } manager || TextView is not { } textView || !textView.VisualLinesValid || !(width > 0.0))
				return;

			Size pixelSize = PixelSnapHelpers.GetPixelSize(this);

			double centerX = PixelSnapHelpers.PixelAlign(width / 2.0, pixelSize.Width);
			double extent = Math.Clamp(width * ChevronExtentFactor, MinimumChevronExtent, MaxChevronExtent);

			foreach (VisualLine visualLine in textView.VisualLines)
			{
				FoldingSection? fold = FindFoldStartingOn(manager, visualLine);

				if (fold is null)
					continue;

				double opacity = fold.IsFolded ? 1.0 : ExpandedOpacity;

				if (opacity <= 0.01)
					continue;

				double centerY = GetChevronCenterY(visualLine, textView, pixelSize);

				DrawChevron(drawingContext, centerX, centerY, extent, pointsRight: fold.IsFolded, opacity);
			}
		}

		private bool ToggleFoldAt(double pointerY)
		{
			if (_source.FoldingManager is not { } manager || TextView is not { VisualLinesValid: true } textView)
				return false;

			if (textView.GetVisualLineFromVisualTop(pointerY + textView.VerticalOffset) is not { } visualLine || FindFoldStartingOn(manager, visualLine) is not { } fold)
				return false;

			fold.IsFolded = !fold.IsFolded;
			InvalidateVisual();

			return true;
		}

		private static FoldingSection? FindFoldStartingOn(FoldingManager manager, VisualLine visualLine)
		{
			FoldingSection? fold = manager.GetNextFolding(visualLine.FirstDocumentLine.Offset);
			return fold is not null && fold.StartOffset <= visualLine.LastDocumentLine.EndOffset ? fold : null;
		}

		private static double GetChevronCenterY(VisualLine visualLine, TextView textView, Size pixelSize)
		{
			double middle =
				visualLine.TextLines.Count > 0
					? visualLine.GetTextLineVisualYPosition(visualLine.TextLines[0], VisualYPosition.TextMiddle)
					: visualLine.VisualTop + (visualLine.Height / 2.0);

			return PixelSnapHelpers.PixelAlign(middle - textView.VerticalOffset, pixelSize.Height);
		}

		private void DrawChevron(DrawingContext drawingContext, double centerX, double centerY, double extent, bool pointsRight, double opacity)
		{
			double half = extent / 2.0;

			Point[] points = pointsRight
				? [new(centerX - half, centerY - extent), new(centerX + half, centerY), new(centerX - half, centerY + extent)]
				: [new(centerX - extent, centerY - half), new(centerX, centerY + half), new(centerX + extent, centerY - half)];

			var geometry = new StreamGeometry();

#if AVALONIAEDIT
			using (StreamGeometryContext context = geometry.Open())
			{
				context.BeginFigure(points[0], isFilled: false);

				context.LineTo(points[1]);
				context.LineTo(points[2]);

				context.EndFigure(isClosed: false);
			}

			using (drawingContext.PushOpacity(opacity))
				drawingContext.DrawGeometry(brush: null, _source.ChevronPen, geometry);
#else
			using (StreamGeometryContext context = geometry.Open())
			{
				context.BeginFigure(points[0], isFilled: false, isClosed: false);
				context.PolyLineTo(points[1..], isStroked: true, isSmoothJoin: true);
			}

			geometry.Freeze();

			drawingContext.PushOpacity(opacity);
			drawingContext.DrawGeometry(brush: null, _source.ChevronPen, geometry);
			drawingContext.Pop();
#endif // AVALONIAEDIT
		}
	}
}
