using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;

namespace Nickelony.CodeKit.Editor.Wpf.Overview;

public sealed partial class OverviewRuler : FrameworkElement
{
	private WriteableBitmap? _bitmap;

	private readonly PointerPrimitives _pointer = PointerPrimitives.Default;

	/// <summary>Creates a ruler that reads the position of the pointer through <paramref name="pointer"/>.</summary>
	/// <param name="editor">The editor the ruler shows and scrolls.</param>
	/// <param name="pointer">The call that reads the position of the pointer.</param>
	internal OverviewRuler(TextEditor editor, PointerPrimitives pointer)
		: this(editor) => _pointer = pointer;

	private double ViewportHeight => TextView.ActualHeight;

	private double HostWidth => _editor.ActualWidth + ActualWidth;

	// The pixels of the minimap follow the device pixels of the element, so the bitmap shows with one of its pixels for each device pixel.
	private double DeviceScale => VisualTreeHelper.GetDpi(this).DpiScaleX;

	private void InitializeVisual()
	{
		ClipToBounds = true;
		SnapsToDevicePixels = true;

		// The minimap is a bitmap of pixels that the editor means, so a scaled draw keeps its cells sharp instead of blending them.
		RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor);

		MouseLeftButtonDown += (_, e) => HandleMouseDown(e);
		MouseMove += (_, e) => HandleMouseMove(e);
		MouseLeftButtonUp += (_, _) => HandleMouseUp();
		MouseLeave += (_, _) => ClearMinimapHover();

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
	protected override void OnDpiChanged(DpiScale oldDpi, DpiScale newDpi)
	{
		base.OnDpiChanged(oldDpi, newDpi);

		// The next render reads the new scale, and the surface paints its pixels again for it.
		RequestRender();
	}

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
		drawingContext.DrawRectangle(Background, null, area);

		RulerFrame frame = BuildFrame(height);

		if (frame.ShowsMinimap)
			DrawMinimap(drawingContext, frame);

		double left = frame.StripLeft;
		double laneWidth = StripWidth / 3.0;

		drawingContext.DrawRectangle(ViewportBrush, null, new Rect(x: left, y: frame.Viewport.Top, width: StripWidth, height: frame.Viewport.Height));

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
			_bitmap = new WriteableBitmap(
				pixelWidth: _surface.Width,
				pixelHeight: _surface.Height,
				dpiX: 96.0,
				dpiY: 96.0,
				pixelFormat: PixelFormats.Bgra32,
				palette: null
			);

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

		// The bitmap holds device pixels, so it shows at its size in device-independent pixels, with no stretch. A narrow editor shows the first
		// columns of each line, so the picture is clipped at a device pixel and never squeezed.
		double deviceScale = _surface.DeviceScale;
		double imageWidth = _surface.Width / deviceScale;
		double imageHeight = _surface.Height / deviceScale;
		double clipWidth = Math.Min(Math.Round(frame.MinimapWidth * deviceScale, MidpointRounding.AwayFromZero) / deviceScale, imageWidth);

		drawingContext.PushClip(new RectangleGeometry(new Rect(x: 0.0, y: 0.0, width: clipWidth, height: imageHeight)));
		drawingContext.DrawImage(_bitmap, new Rect(x: 0.0, y: 0.0, width: imageWidth, height: imageHeight));
		drawingContext.Pop();

		if (!frame.ShowsMinimapSlider)
			return;

		drawingContext.DrawRectangle(
			ViewportBrush,
			null,
			new Rect(x: 0.0, y: frame.MinimapSlider.Top, width: frame.MinimapWidth, height: frame.MinimapSlider.Height)
		);
	}

	private void HandleMouseDown(MouseButtonEventArgs e)
	{
		Point position = _pointer.GetPosition(e, this);

		CaptureMouse();
		ScrollToPoint(x: position.X, y: position.Y, height: ActualHeight, isStart: true);

		e.Handled = true;
	}

	private void HandleMouseMove(MouseEventArgs e)
	{
		Point position = _pointer.GetPosition(e, this);

		UpdateMinimapHover(position.X, position.Y, ActualHeight);

		if (!IsMouseCaptured)
			return;

		ScrollToPoint(x: position.X, y: position.Y, height: ActualHeight, isStart: false);
	}

	private void HandleMouseUp()
	{
		EndDrag();
		ReleaseMouseCapture();
	}
}
