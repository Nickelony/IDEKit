using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;

namespace Nickelony.CodeKit.Editor.Avalonia.Overview;

[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The ruler releases its bitmap when it leaves the visual tree, which is the one end of its life, so it has no second end to dispose."
)]
public sealed partial class OverviewRuler : Control
{
	private WriteableBitmap? _bitmap;
	private TopLevel? _topLevel;

	private double ViewportHeight => TextView.Bounds.Height;

	private double HostWidth => _editor.Bounds.Width + Bounds.Width;

	// The pixels of the minimap follow the device pixels of the element, so the bitmap shows with one of its pixels for each device pixel.
	private double DeviceScale => TopLevel.GetTopLevel(this)?.RenderScaling ?? 1.0;

	private void InitializeVisual()
	{
		ClipToBounds = true;

		// The minimap is a bitmap of pixels that the editor means, so a scaled draw keeps its cells sharp instead of blending them.
		RenderOptions.SetBitmapInterpolationMode(this, BitmapInterpolationMode.None);

		PointerPressed += (_, e) => HandlePointerPressed(e);
		PointerMoved += (_, e) => HandlePointerMoved(e);
		PointerReleased += (_, e) => HandlePointerReleased(e);
		PointerExited += (_, _) => ClearMinimapHover();

		// A press the system takes the capture from, such as an Alt+Tab or a touch cancel, ends with no release event.
		PointerCaptureLost += (_, _) => EndDrag();

		// A window that moves to a screen with another scale repaints the minimap for it.
		AttachedToVisualTree += (_, _) => ObserveTopLevel();
		DetachedFromVisualTree += (_, _) => ReleaseTopLevel();
	}

	private void ObserveTopLevel()
	{
		ReleaseTopLevel();

		_topLevel = TopLevel.GetTopLevel(this);

		if (_topLevel is not null)
			_topLevel.ScalingChanged += HandleScalingChanged;

		RequestRender();
	}

	private void ReleaseTopLevel()
	{
		if (_topLevel is not null)
			_topLevel.ScalingChanged -= HandleScalingChanged;

		_topLevel = null;

		ReleaseBitmap();
	}

	private void HandleScalingChanged(object? sender, EventArgs e) => RequestRender();

	private void RequestRender() => InvalidateVisual();

	private void RequestMeasure()
	{
		InvalidateMeasure();
		InvalidateVisual();
	}

	private void ReleaseBitmap()
	{
		_bitmap?.Dispose();
		_bitmap = null;
	}

	private static void PostAction(Action action) => Dispatcher.UIThread.Post(action, DispatcherPriority.Background);

	/// <inheritdoc/>
	protected override Size MeasureOverride(Size availableSize) =>
		new(ContentWidth, double.IsInfinity(availableSize.Height) ? 0.0 : availableSize.Height);

	/// <inheritdoc/>
	public override void Render(DrawingContext context)
	{
		ArgumentNullException.ThrowIfNull(context);

		double height = Bounds.Height;
		var area = new Rect(x: 0.0, y: 0.0, width: Bounds.Width, height);

		// A transparent fill still takes the pointer, so the ruler scrolls the editor whatever its background.
		context.DrawRectangle(Background, null, area);

		RulerFrame frame = BuildFrame(height);

		if (frame.ShowsMinimap)
			DrawMinimap(context, frame);

		double left = frame.StripLeft;
		double laneWidth = StripWidth / 3.0;

		context.DrawRectangle(ViewportBrush, null, new Rect(x: left, y: frame.Viewport.Top, width: StripWidth, height: frame.Viewport.Height));

		foreach (RulerMark mark in frame.Marks)
		{
			double x = mark.Lane == 3 ? left : left + (mark.Lane * laneWidth);
			double width = mark.Lane == 3 ? StripWidth : laneWidth;

			context.DrawRectangle(mark.Brush, null, new Rect(x, y: mark.Band.Top, width, height: Math.Max(mark.Band.Height, 1.0)));
		}
	}

	private void DrawMinimap(DrawingContext context, RulerFrame frame)
	{
		(int FirstRow, int RowCount)? dirtyRows = RenderMinimapRows();

		if (_surface.Height <= 0)
			return;

		if (_bitmap is null || _bitmap.PixelSize.Width != _surface.Width || _bitmap.PixelSize.Height != _surface.Height)
		{
			_bitmap = new WriteableBitmap(
				size: new PixelSize(_surface.Width, _surface.Height),
				dpi: new Vector(96.0, 96.0),
				format: PixelFormat.Bgra8888,
				alphaFormat: AlphaFormat.Unpremul
			);

			dirtyRows = (0, _surface.Height);
		}

		if (dirtyRows is { RowCount: > 0 } rows)
			CopyRows(_bitmap, rows.FirstRow, rows.RowCount);

		// The bitmap holds device pixels, so it shows at its size in device-independent pixels, with no stretch. A narrow editor shows the first
		// columns of each line, so the picture is cropped at a device pixel and never squeezed.
		double deviceScale = _surface.DeviceScale;
		int shownWidth = Math.Min((int)Math.Round(frame.MinimapWidth * deviceScale, MidpointRounding.AwayFromZero), _surface.Width);

		context.DrawImage(
			_bitmap,
			sourceRect: new Rect(x: 0.0, y: 0.0, width: shownWidth, height: _surface.Height),
			destRect: new Rect(x: 0.0, y: 0.0, width: shownWidth / deviceScale, height: _surface.Height / deviceScale)
		);

		if (!frame.ShowsMinimapSlider)
			return;

		context.DrawRectangle(
			ViewportBrush,
			null,
			new Rect(x: 0.0, y: frame.MinimapSlider.Top, width: frame.MinimapWidth, height: frame.MinimapSlider.Height)
		);
	}

	private void CopyRows(WriteableBitmap bitmap, int firstRow, int rowCount)
	{
		using ILockedFramebuffer framebuffer = bitmap.Lock();

		int[] pixels = Unsafe.As<int[]>(ReadRows(firstRow, rowCount));

		for (int row = 0; row < rowCount; row++)
		{
			Marshal.Copy(
				source: pixels,
				startIndex: row * _surface.Width,
				destination: framebuffer.Address + ((firstRow + row) * framebuffer.RowBytes),
				length: _surface.Width
			);
		}
	}

	private void HandlePointerPressed(PointerPressedEventArgs e)
	{
		if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
			return;

		Point position = e.GetPosition(this);

		e.Pointer.Capture(this);
		ScrollToPoint(x: position.X, y: position.Y, height: Bounds.Height, isStart: true);

		e.Handled = true;
	}

	private void HandlePointerMoved(PointerEventArgs e)
	{
		Point position = e.GetPosition(this);

		UpdateMinimapHover(position.X, position.Y, Bounds.Height);

		if (!ReferenceEquals(e.Pointer.Captured, this))
			return;

		ScrollToPoint(x: position.X, y: position.Y, height: Bounds.Height, isStart: false);
	}

	private void HandlePointerReleased(PointerReleasedEventArgs e)
	{
		EndDrag();
		e.Pointer.Capture(null);
	}
}
