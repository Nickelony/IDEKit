using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Nickelony.CodeKit.Editor.Wpf.Media;

namespace Nickelony.CodeKit.Editor.Wpf.Overview;

public partial class OverviewRuler : FrameworkElement
{
	private Brush? _background = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 32, r: 128, g: 128, b: 128));

	private Brush _viewportBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 56, r: 128, g: 128, b: 128));
	private Brush _errorBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 220, g: 76, b: 60));
	private Brush _warningBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 226, g: 165, b: 44));
	private Brush _informationBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 88, g: 170, b: 255));
	private Brush _hintBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 166, g: 166, b: 166));
	private Brush _findMatchBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 245, g: 130, b: 32));
	private Brush _caretBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 150, g: 150, b: 150));

	private WriteableBitmap? _bitmap;

	/// <summary>The brush behind the ruler and the minimap, or <see langword="null"/> to paint none.</summary>
	public Brush? Background
	{
		get => _background;
		set
		{
			_background = value;
			InvalidateVisual();
		}
	}

	/// <summary>The brush of the band that shows the viewport of the editor, in the strip and over the minimap.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush ViewportBrush
	{
		get => _viewportBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _viewportBrush, value);
		}
	}

	/// <summary>The brush of the marks of error diagnostics.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush ErrorBrush
	{
		get => _errorBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _errorBrush, value);
		}
	}

	/// <summary>The brush of the marks of warning diagnostics.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush WarningBrush
	{
		get => _warningBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _warningBrush, value);
		}
	}

	/// <summary>The brush of the marks of information diagnostics.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush InformationBrush
	{
		get => _informationBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _informationBrush, value);
		}
	}

	/// <summary>The brush of the marks of hint diagnostics.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush HintBrush
	{
		get => _hintBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _hintBrush, value);
		}
	}

	/// <summary>The brush of the marks of find matches.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush FindMatchBrush
	{
		get => _findMatchBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _findMatchBrush, value);
		}
	}

	/// <summary>The brush of the mark of the caret line.</summary>
	/// <exception cref="ArgumentNullException">The assigned brush is <see langword="null"/>.</exception>
	public Brush CaretBrush
	{
		get => _caretBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _caretBrush, value);
		}
	}

	private double ViewportHeight => TextView.ActualHeight;

	private void Assign(ref Brush field, Brush value)
	{
		field = value;
		InvalidateVisual();
	}

	private void InitializeVisual()
	{
		ClipToBounds = true;
		SnapsToDevicePixels = true;

		MouseLeftButtonDown += (_, e) => HandleMouseDown(e);
		MouseMove += (_, e) => HandleMouseMove(e);
		MouseLeftButtonUp += (_, _) => HandleMouseUp();

		// A press the system takes the capture from, such as an Alt+Tab or a dialog, ends with no button-up event.
		LostMouseCapture += (_, _) => EndDrag();
	}

	private void RequestRender() => InvalidateVisual();

	private void RequestMeasure()
	{
		InvalidateMeasure();
		InvalidateVisual();
	}

	private void ReleaseBitmap() => _bitmap = null;

	private void PostAction(Action action) => Dispatcher.BeginInvoke(DispatcherPriority.Background, action);

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size availableSize) =>
		new(ContentWidth, double.IsInfinity(availableSize.Height) ? 0.0 : availableSize.Height);

	/// <inheritdoc/>
	protected override void OnRender(DrawingContext drawingContext)
	{
		ArgumentNullException.ThrowIfNull(drawingContext);

		double height = ActualHeight;
		var area = new Rect(x: 0.0, y: 0.0, width: ActualWidth, height);

		// A transparent fill still takes the pointer, so the ruler scrolls the editor whatever its background.
		drawingContext.DrawRectangle(_background ?? Brushes.Transparent, null, area);

		RulerFrame frame = BuildFrame(height);

		if (frame.ShowsMinimap)
			DrawMinimap(drawingContext, frame);

		double left = frame.StripLeft;
		double laneWidth = StripWidth / 3.0;

		drawingContext.DrawRectangle(_viewportBrush, null, new Rect(x: left, y: frame.Viewport.Top, width: StripWidth, height: frame.Viewport.Height));

		foreach (RulerMark mark in frame.Marks)
		{
			double x = mark.Lane == 3 ? left : left + (mark.Lane * laneWidth);
			double width = mark.Lane == 3 ? StripWidth : laneWidth;

			drawingContext.DrawRectangle(mark.Brush, null, new Rect(x, y: mark.Band.Top, width, height: Math.Max(mark.Band.Height, 1.0)));
		}
	}

	private void DrawMinimap(DrawingContext drawingContext, RulerFrame frame)
	{
		(int FirstRow, int RowCount)? dirtyRows = RenderMinimapRows();

		if (_surface.Height <= 0)
			return;

		if (_bitmap is null || _bitmap.PixelWidth != _surface.Width || _bitmap.PixelHeight != _surface.Height)
		{
			_bitmap = new WriteableBitmap(pixelWidth: _surface.Width, pixelHeight: _surface.Height, dpiX: 96.0, dpiY: 96.0, pixelFormat: PixelFormats.Bgra32, palette: null);
			dirtyRows = (0, _surface.Height);
		}

		if (dirtyRows is { RowCount: > 0 } rows)
		{
			_bitmap.WritePixels(
				sourceRect: new Int32Rect(x: 0, y: rows.FirstRow, width: _surface.Width, height: rows.RowCount),
				pixels: ReadRows(rows.FirstRow, rows.RowCount),
				stride: _surface.Width * 4,
				offset: 0
			);
		}

		drawingContext.DrawImage(_bitmap, new Rect(x: 0.0, y: 0.0, width: _surface.Width, height: _surface.Height));
		drawingContext.DrawRectangle(_viewportBrush, null, new Rect(x: 0.0, y: frame.MinimapSlider.Top, width: frame.MinimapWidth, height: frame.MinimapSlider.Height));
	}

	private void HandleMouseDown(MouseButtonEventArgs e)
	{
		Point position = e.GetPosition(this);

		CaptureMouse();
		ScrollToPoint(x: position.X, y: position.Y, height: ActualHeight, isStart: true);

		e.Handled = true;
	}

	private void HandleMouseMove(MouseEventArgs e)
	{
		if (!IsMouseCaptured)
			return;

		Point position = e.GetPosition(this);

		ScrollToPoint(x: position.X, y: position.Y, height: ActualHeight, isStart: false);
	}

	private void HandleMouseUp()
	{
		EndDrag();
		ReleaseMouseCapture();
	}
}
