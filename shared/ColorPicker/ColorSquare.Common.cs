using System.Globalization;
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
/// A lookless square that edits the saturation and the value of an <see cref="HsvColor"/> with a thumb, over a surface
/// that its hue tints.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts: <c>PART_Surface</c> (a panel)
/// and <c>PART_Thumb</c> (an element that the control moves with its margin and aligns to the top left of its parent).
/// The control paints the background of the surface with the hue, and the template holds the two fixed overlays
/// that fade it to white and to black. A template that lacks the surface logs one warning for the type, and a template
/// that lacks the thumb loses the thumb.
/// </para>
/// <para>
/// A press or a drag on the surface sets the saturation from the horizontal position and the value
/// from the vertical one, and keeps the hue. With the focus, the arrow keys change the saturation and the value
/// by 1 percent, 10 percent with Shift, Home and End set the saturation to its ends, and the page keys change
/// the value by 10 percent. <see cref="IsDragging"/> is the state a template reads: WPF triggers on it and Avalonia
/// selects <c>:dragging</c>.
/// </para>
/// </remarks>
public sealed partial class ColorSquare
{
	internal const string SurfacePartName = "PART_Surface";
	internal const string ThumbPartName = "PART_Thumb";

	private const double SmallStep = 0.01;
	private const double LargeStep = 0.1;

	private IDisposable? _pointerTracking;
	private IDisposable? _sizeTracking;

	/// <summary>Raised after <see cref="Color"/> changed, whether a person or the host changed it.</summary>
	public event EventHandler? ColorChanged;

	/// <summary>The name that UI Automation announces when the host sets none.</summary>
	internal static string AutomationName => "Saturation and value";

	/// <summary>
	/// The saturation and the value in percent, in that order, as UI Automation reads them, such as <c>80%, 55%</c>.
	/// </summary>
	internal string AutomationValueText =>
		string.Create(CultureInfo.InvariantCulture, $"{Math.Round(Color.Saturation * 100.0)}%, {Math.Round(Color.Value * 100.0)}%");

	/// <summary>
	/// The surface that the hue tints and that takes the pointer, or <see langword="null"/> while the template
	/// lacks it.
	/// </summary>
	internal Panel? SurfacePart { get; private set; }

	/// <summary>The thumb, or <see langword="null"/> while the template lacks it.</summary>
	internal Element? ThumbPart { get; private set; }

	private void AttachParts(Panel? surface, Element? thumb)
	{
		_pointerTracking?.Dispose();
		_sizeTracking?.Dispose();

		_pointerTracking = null;
		_sizeTracking = null;

		SurfacePart = surface;
		ThumbPart = thumb;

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
		if (SurfacePart is null)
			return;

		ArgbColor hue = new HsvColor(Hue: Color.Hue, Saturation: 1.0, Value: 1.0).ToRgb().ToArgb();

		SurfacePart.Background = ColorPickerSeam.CreateBrush(hue);
	}

	private void UpdateThumb()
	{
		if (SurfacePart is null || ThumbPart is null)
			return;

		(double width, double height) = ColorPickerSeam.GetSize(SurfacePart);
		(double thumbWidth, double thumbHeight) = ColorPickerSeam.GetSize(ThumbPart);

		if (width <= 0.0 || height <= 0.0)
			return;

		double left = (Color.Saturation * width) - (thumbWidth / 2.0);
		double top = ((1.0 - Color.Value) * height) - (thumbHeight / 2.0);

		ThumbPart.Margin = new Thickness(left, top, right: 0.0, bottom: 0.0);
	}

	/// <summary>
	/// Sets the saturation and the value from two percentages, in that order, which a space,
	/// a comma or a semicolon separates.
	/// </summary>
	/// <param name="text">The text, such as <c>80%, 55%</c>; the percent signs are optional.</param>
	/// <exception cref="ArgumentException"><paramref name="text"/> does not hold two numbers from 0 to 100.</exception>
	internal void SetAutomationValueText(string text)
	{
		string[] parts = text.Split([',', ';', ' ', '%'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

		if (
			parts.Length != 2
			|| !double.TryParse(s: parts[0], style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out double saturation)
			|| !double.TryParse(s: parts[1], style: NumberStyles.Float, provider: CultureInfo.InvariantCulture, result: out double value)
			|| !(saturation >= 0.0 && saturation <= 100.0 && value >= 0.0 && value <= 100.0)
		)
		{
			throw new ArgumentException(
				"The value is the saturation and the value in percent, from 0 to 100 each, such as '80%, 55%'.",
				nameof(text)
			);
		}

		Color = Color with { Saturation = saturation / 100.0, Value = value / 100.0 };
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
		if (SurfacePart is null)
			return;

		(double width, double height) = ColorPickerSeam.GetSize(SurfacePart);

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
