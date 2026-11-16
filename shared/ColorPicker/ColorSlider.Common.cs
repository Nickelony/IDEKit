using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using Nickelony.Toolkit.Theming.Wpf;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

#endif // AVALONIA

/// <summary>
/// A lookless slider that edits one <see cref="ColorChannel"/> of an <see cref="HsvColor"/> and paints its track
/// as the gradient of that channel.
/// </summary>
/// <remarks>
/// <para>
/// The default template names these parts: <c>PART_Track</c> (a panel)
/// and <c>PART_Thumb</c> (an element that the control moves with its margin and aligns to the left
/// of its parent). The control paints the background of the track from the color and the channel, so the gradient
/// follows the other channels. A template that lacks the track logs one warning for the type, and a template that lacks
/// the thumb loses the thumb.
/// </para>
/// <para>
/// A press or a drag on the track sets the channel from the horizontal position. With the focus, the arrow keys change
/// the channel by 1 percent, 10 percent with Shift, the page keys by 10 percent, and Home and End set it to its ends.
/// <see cref="IsDragging"/> is the state a template reads: WPF triggers on it and Avalonia selects <c>:dragging</c>.
/// </para>
/// </remarks>
public sealed partial class ColorSlider
{
	internal const string TrackPartName = "PART_Track";
	internal const string ThumbPartName = "PART_Thumb";

	private const double SmallStep = 0.01;
	private const double LargeStep = 0.1;

	private CheckerboardSource? _checkerboard;

	private IDisposable? _pointerTracking;
	private IDisposable? _sizeTracking;

	/// <summary>Raised after <see cref="Color"/> changed, whether a person or the host changed it.</summary>
	public event EventHandler? ColorChanged;

	/// <summary>The name that UI Automation announces when the host sets none, which is the channel.</summary>
	internal string AutomationName => Channel.ToString();

	/// <summary>
	/// The largest value of the channel on the scale that UI Automation reports: degrees for the hue,
	/// percent for the saturation and the value, and 0 to 255 for the others.
	/// </summary>
	internal double AutomationScaleEnd =>
		Channel switch
		{
			ColorChannel.Hue => 360.0,
			ColorChannel.Saturation or ColorChannel.Value => 100.0,
			_ => 255.0,
		};

	/// <summary>The channel on the scale of <see cref="AutomationScaleEnd"/>.</summary>
	internal double AutomationValue => Color.GetChannel(Channel) * AutomationScaleEnd;

	/// <summary>The change that an arrow key makes on the scale of <see cref="AutomationScaleEnd"/>.</summary>
	internal double AutomationSmallChange => SmallStep * AutomationScaleEnd;

	/// <summary>The change that a page key makes on the scale of <see cref="AutomationScaleEnd"/>.</summary>
	internal double AutomationLargeChange => LargeStep * AutomationScaleEnd;

	/// <summary>
	/// The track that the gradient paints and that takes the pointer, or <see langword="null"/> while the template
	/// lacks it.
	/// </summary>
	internal Panel? TrackPart { get; private set; }

	/// <summary>The thumb, or <see langword="null"/> while the template lacks it.</summary>
	internal Element? ThumbPart { get; private set; }

	private void AttachParts(Panel? track, Element? thumb)
	{
		_pointerTracking?.Dispose();
		_sizeTracking?.Dispose();

		_pointerTracking = null;
		_sizeTracking = null;

		TrackPart = track;
		ThumbPart = thumb;

		if (track is null)
			MissingTemplateReporter.ReportMissingPart(this, TrackPartName);

		if (thumb is not null)
		{
			thumb.HorizontalAlignment = HorizontalAlignment.Left;
			thumb.VerticalAlignment = VerticalAlignment.Stretch;
		}

		if (track is not null)
		{
			_pointerTracking = ColorPickerSeam.TrackPointer(element: track, pressed: BeginDrag, moved: DragTo, ended: EndDrag);
			_sizeTracking = ColorPickerSeam.TrackSize(track, HandleTrackResized);
		}

		UpdateTrack();
		UpdateThumb();
	}

	private void HandleColorChanged()
	{
		UpdateTrack();
		UpdateThumb();

		ColorChanged?.Invoke(this, EventArgs.Empty);
	}

	private void HandleChannelChanged()
	{
		UpdateTrack();
		UpdateThumb();
	}

	// The alpha track draws its gradient over the checkerboard, which needs the size of the track, so it paints again when the track is resized.
	private void HandleTrackResized()
	{
		UpdateThumb();

		if (Channel == ColorChannel.Alpha)
			UpdateTrack();
	}

	// The track shows what the channel does to the color: the rainbow for the hue, and a gradient between the two ends of any other channel while
	// the others stay as they are. The alpha gradient runs from transparent, so it is drawn over the checkerboard of the theme.
	private void UpdateTrack()
	{
		if (TrackPart is null)
			return;

		Brush gradient = ColorPickerSeam.CreateGradient(GradientStops());
		(double width, double height) = ColorPickerSeam.GetSize(TrackPart);

		TrackPart.Background =
			Channel == ColorChannel.Alpha && width > 0.0 && height > 0.0 ? GetCheckerboard().PaintOver(gradient, width, height) : gradient;
	}

	private CheckerboardSource GetCheckerboard()
	{
		if (_checkerboard is null)
		{
			_checkerboard = new CheckerboardSource(this);
			_checkerboard.Changed += (_, _) => UpdateTrack();
		}

		return _checkerboard;
	}

	private IReadOnlyList<(double Offset, ArgbColor Color)> GradientStops()
	{
		HsvColor color = Color with { Alpha = 1.0 };

		switch (Channel)
		{
			case ColorChannel.Hue:
				return
				[
					.. Enumerable
						.Range(0, 7)
						.Select(step => (step / 6.0, new HsvColor(Hue: step * 60.0, Saturation: 1.0, Value: 1.0).ToRgb().ToArgb())),
				];

			case ColorChannel.Alpha:
				ArgbColor opaque = color.ToRgb().ToArgb();
				return [(0.0, opaque with { A = 0 }), (1.0, opaque)];

			default:
				return [(0.0, color.WithChannel(Channel, 0.0).ToRgb().ToArgb()), (1.0, color.WithChannel(Channel, 1.0).ToRgb().ToArgb())];
		}
	}

	private void UpdateThumb()
	{
		if (TrackPart is null || ThumbPart is null)
			return;

		(double width, _) = ColorPickerSeam.GetSize(TrackPart);
		(double thumbWidth, _) = ColorPickerSeam.GetSize(ThumbPart);

		if (width <= 0.0)
			return;

		ThumbPart.Margin = new Thickness(left: (Color.GetChannel(Channel) * width) - (thumbWidth / 2.0), top: 0.0, right: 0.0, bottom: 0.0);
	}

	internal void BeginDrag(double x, double y)
	{
		Focus();
		SetIsDragging(true);
		SetFromPoint(x);
	}

	internal void DragTo(double x, double y) => SetFromPoint(x);

	internal void EndDrag() => SetIsDragging(false);

	private void SetFromPoint(double x)
	{
		if (TrackPart is null)
			return;

		(double width, _) = ColorPickerSeam.GetSize(TrackPart);

		if (width > 0.0)
			Color = Color.WithChannel(Channel, x / width);
	}

	/// <summary>Sets the channel from a value on the scale of <see cref="AutomationScaleEnd"/>.</summary>
	/// <param name="value">The value, from 0 to <see cref="AutomationScaleEnd"/>.</param>
	/// <exception cref="ArgumentOutOfRangeException">
	/// <paramref name="value"/> is not a number or is outside the scale.
	/// </exception>
	internal void SetAutomationValue(double value)
	{
		double maximum = AutomationScaleEnd;

		if (!(value >= 0.0 && value <= maximum))
			throw new ArgumentOutOfRangeException(nameof(value), value, $"The value of the {Channel} channel is from 0 to {maximum}.");

		Color = Color.WithChannel(Channel, value / maximum);
	}

	internal bool HandleKey(Key key, bool isCoarse)
	{
		double step = isCoarse ? LargeStep : SmallStep;
		double position = Color.GetChannel(Channel);

		switch (key)
		{
			case Key.Left:
			case Key.Down:
				position -= step;
				break;

			case Key.Right:
			case Key.Up:
				position += step;
				break;

			case Key.PageDown:
				position -= LargeStep;
				break;

			case Key.PageUp:
				position += LargeStep;
				break;

			case Key.Home:
				position = 0.0;
				break;

			case Key.End:
				position = 1.0;
				break;

			default:
				return false;
		}

		Color = Color.WithChannel(Channel, position);

		return true;
	}
}
