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
using Nickelony.CodeKit.Editor.Avalonia.Media;

namespace Nickelony.CodeKit.Editor.Avalonia.Overview;

[SuppressMessage(
	"Design",
	"CA1001:Types that own disposable fields should be disposable",
	Justification = "The ruler releases its bitmap when it leaves the visual tree, which is the one end of its life, so it has no second end to dispose."
)]
public partial class OverviewRuler : Control
{
	private IBrush? _background = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 32, r: 128, g: 128, b: 128));

	private IBrush _viewportBrush = BrushAndPenFactory.CreateBrush(Color.FromArgb(a: 56, r: 128, g: 128, b: 128));
	private IBrush _errorBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 220, g: 76, b: 60));
	private IBrush _warningBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 226, g: 165, b: 44));
	private IBrush _informationBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 88, g: 170, b: 255));
	private IBrush _hintBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 166, g: 166, b: 166));
	private IBrush _findMatchBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 245, g: 130, b: 32));
	private IBrush _caretBrush = BrushAndPenFactory.CreateBrush(Color.FromRgb(r: 150, g: 150, b: 150));

	private WriteableBitmap? _bitmap;

	/// <summary>The brush behind the ruler and the minimap, or <see langword="null"/> to paint none.</summary>
	public IBrush? Background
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
	public IBrush ViewportBrush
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
	public IBrush ErrorBrush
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
	public IBrush WarningBrush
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
	public IBrush InformationBrush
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
	public IBrush HintBrush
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
	public IBrush FindMatchBrush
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
	public IBrush CaretBrush
	{
		get => _caretBrush;
		set
		{
			ArgumentNullException.ThrowIfNull(value);
			Assign(ref _caretBrush, value);
		}
	}

	private double ViewportHeight => TextView.Bounds.Height;

	private void Assign(ref IBrush field, IBrush value)
	{
		field = value;
		InvalidateVisual();
	}

	private void InitializeVisual()
	{
		ClipToBounds = true;

		PointerPressed += (_, e) => HandlePointerPressed(e);
		PointerMoved += (_, e) => HandlePointerMoved(e);
		PointerReleased += (_, e) => HandlePointerReleased(e);

		// A press the system takes the capture from, such as an Alt+Tab or a touch cancel, ends with no release event.
		PointerCaptureLost += (_, _) => EndDrag();

		DetachedFromVisualTree += (_, _) => ReleaseBitmap();
	}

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
		context.DrawRectangle(_background ?? Brushes.Transparent, null, area);

		RulerFrame frame = BuildFrame(height);

		if (frame.ShowsMinimap)
			DrawMinimap(context, frame);

		double left = frame.StripLeft;
		double laneWidth = StripWidth / 3.0;

		context.DrawRectangle(_viewportBrush, null, new Rect(x: left, y: frame.Viewport.Top, width: StripWidth, height: frame.Viewport.Height));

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
			_bitmap = new WriteableBitmap(size: new PixelSize(_surface.Width, _surface.Height), dpi: new Vector(96.0, 96.0), format: PixelFormat.Bgra8888, alphaFormat: AlphaFormat.Unpremul);
			dirtyRows = (0, _surface.Height);
		}

		if (dirtyRows is { RowCount: > 0 } rows)
			CopyRows(_bitmap, rows.FirstRow, rows.RowCount);

		var rectangle = new Rect(x: 0.0, y: 0.0, width: _surface.Width, height: _surface.Height);

		context.DrawImage(_bitmap, rectangle, rectangle);
		context.DrawRectangle(_viewportBrush, null, new Rect(x: 0.0, y: frame.MinimapSlider.Top, width: frame.MinimapWidth, height: frame.MinimapSlider.Height));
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
		if (!ReferenceEquals(e.Pointer.Captured, this))
			return;

		Point position = e.GetPosition(this);

		ScrollToPoint(x: position.X, y: position.Y, height: Bounds.Height, isStart: false);
	}

	private void HandlePointerReleased(PointerReleasedEventArgs e)
	{
		EndDrag();
		e.Pointer.Capture(null);
	}
}
