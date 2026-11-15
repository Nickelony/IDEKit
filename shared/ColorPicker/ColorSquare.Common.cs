using Nickelony.Toolkit.ColorSpaces;

#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Nickelony.Toolkit.Theming.Avalonia;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.Theming.Wpf;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// A lookless square that edits the saturation and the value of an <see cref="HsvColor"/> with a thumb, over a surface that its hue tints.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts: <c>PART_Surface</c> (a panel) and <c>PART_Thumb</c> (an element that the control moves with its margin
/// and aligns to the top left of its parent). The control paints the background of the surface with the hue, and the template holds the two fixed
/// overlays that fade it to white and to black. A template that lacks the surface logs one warning for the type, and a template that lacks the thumb
/// loses the thumb.
/// </para>
/// <para>
/// A press or a drag on the surface sets the saturation from the horizontal position and the value from the vertical one, and keeps the hue.
/// With the focus, the arrow keys change the saturation and the value by 1 percent, 10 percent with Shift, Home and End
/// set the saturation to its ends, and the page keys change the value by 10 percent. <see cref="IsDragging"/> is the state a template reads:
/// WPF triggers on it and Avalonia selects <c>:dragging</c>.
/// </para>
/// </remarks>
public sealed partial class ColorSquare
{
	internal const string SurfacePartName = "PART_Surface";
	internal const string ThumbPartName = "PART_Thumb";

	private const double SmallStep = 0.01;
	private const double LargeStep = 0.1;

	private Panel? _surface;
	private Element? _thumb;

	private IDisposable? _pointerTracking;
	private IDisposable? _sizeTracking;

	/// <summary>Raised after <see cref="Color"/> changed, whether a person or the host changed it.</summary>
	public event EventHandler? ColorChanged;

	/// <summary>The surface that the hue tints and that takes the pointer, or <see langword="null"/> while the template lacks it.</summary>
	internal Panel? SurfacePart => _surface;

	/// <summary>The thumb, or <see langword="null"/> while the template lacks it.</summary>
	internal Element? ThumbPart => _thumb;

	private void AttachParts(Panel? surface, Element? thumb)
	{
		_pointerTracking?.Dispose();
		_sizeTracking?.Dispose();

		_pointerTracking = null;
		_sizeTracking = null;

		_surface = surface;
		_thumb = thumb;

		if (surface is null)
			MissingTemplateReporter.ReportMissingPart(this, SurfacePartName);

		if (thumb is not null)
		{
			thumb.HorizontalAlignment = HorizontalAlignment.Left;
			thumb.VerticalAlignment = VerticalAlignment.Top;
		}

		if (surface is not null)
		{
			_pointerTracking = ColorPickerSeam.TrackPointer(element: surface, pressed: BeginDrag, moved: DragTo, ended: EndDrag);
			_sizeTracking = ColorPickerSeam.TrackSize(surface, UpdateThumb);
		}

		UpdateSurface();
		UpdateThumb();
	}

	private void HandleColorChanged()
	{
		UpdateSurface();
		UpdateThumb();

		ColorChanged?.Invoke(this, EventArgs.Empty);
	}

	// The surface shows the hue at full saturation and value, and the template fades it to white along the saturation and to black along the value.
	private void UpdateSurface()
	{
		if (_surface is null)
			return;

		ArgbColor hue = new HsvColor(Hue: Color.Hue, Saturation: 1.0, Value: 1.0).ToRgb().ToArgb();

		_surface.Background = ColorPickerSeam.CreateBrush(hue);
	}

	private void UpdateThumb()
	{
		if (_surface is null || _thumb is null)
			return;

		(double width, double height) = ColorPickerSeam.GetSize(_surface);
		(double thumbWidth, double thumbHeight) = ColorPickerSeam.GetSize(_thumb);

		if (width <= 0.0 || height <= 0.0)
			return;

		double left = (Color.Saturation * width) - (thumbWidth / 2.0);
		double top = ((1.0 - Color.Value) * height) - (thumbHeight / 2.0);

		_thumb.Margin = new Thickness(left, top, right: 0.0, bottom: 0.0);
	}

	internal void BeginDrag(double x, double y)
	{
		Focus();
		SetIsDragging(true);
		SetFromPoint(x, y);
	}

	internal void DragTo(double x, double y) => SetFromPoint(x, y);

	internal void EndDrag() => SetIsDragging(false);

	private void SetFromPoint(double x, double y)
	{
		if (_surface is null)
			return;

		(double width, double height) = ColorPickerSeam.GetSize(_surface);

		if (width <= 0.0 || height <= 0.0)
			return;

		Color = Color with { Saturation = Math.Clamp(x / width, 0.0, 1.0), Value = 1.0 - Math.Clamp(y / height, 0.0, 1.0) };
	}

	// The arrow keys move the thumb on the square, and the keys that move a slider by a page move the value.
	internal bool HandleKey(Key key, bool isCoarse)
	{
		double step = isCoarse ? LargeStep : SmallStep;
		HsvColor color = Color;

		switch (key)
		{
			case Key.Left:
				color = color with { Saturation = Math.Clamp(color.Saturation - step, 0.0, 1.0) };
				break;

			case Key.Right:
				color = color with { Saturation = Math.Clamp(color.Saturation + step, 0.0, 1.0) };
				break;

			case Key.Up:
				color = color with { Value = Math.Clamp(color.Value + step, 0.0, 1.0) };
				break;

			case Key.Down:
				color = color with { Value = Math.Clamp(color.Value - step, 0.0, 1.0) };
				break;

			case Key.Home:
				color = color with { Saturation = 0.0 };
				break;

			case Key.End:
				color = color with { Saturation = 1.0 };
				break;

			case Key.PageUp:
				color = color with { Value = Math.Clamp(color.Value + LargeStep, 0.0, 1.0) };
				break;

			case Key.PageDown:
				color = color with { Value = Math.Clamp(color.Value - LargeStep, 0.0, 1.0) };
				break;

			default:
				return false;
		}

		Color = color;

		return true;
	}
}
