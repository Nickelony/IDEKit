using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>
/// Gives the shared color picker its WPF calls: brushes, pointer capture, subscriptions, the popup and the focus.
/// </summary>
/// <remarks>
/// The two toolkit packages declare the same members, so the shared controls read one set of names. A WPF popup
/// is a topmost window of its own that resolves resources through its placement target, so the popup needs no wiring
/// beyond the target.
/// </remarks>
internal static class ColorPickerSeam
{
	/// <summary>Creates the brush that paints a color.</summary>
	/// <param name="color">The color.</param>
	internal static Brush CreateBrush(ArgbColor color)
	{
		var brush = new SolidColorBrush(ToColor(color));
		brush.Freeze();

		return brush;
	}

	/// <summary>Creates the brush that paints a gradient from the left to the right.</summary>
	/// <param name="stops">The offsets, between 0 and 1, and the color at each.</param>
	internal static Brush CreateGradient(IReadOnlyList<(double Offset, ArgbColor Color)> stops)
	{
		var brush = new LinearGradientBrush { StartPoint = new Point(0.0, 0.5), EndPoint = new Point(1.0, 0.5) };

		foreach ((double offset, ArgbColor color) in stops)
			brush.GradientStops.Add(new GradientStop(ToColor(color), offset));

		brush.Freeze();

		return brush;
	}

	/// <summary>Reads the color of a solid brush.</summary>
	/// <param name="brush">The brush.</param>
	/// <returns>The color, or <see langword="null"/> when the brush is no solid color brush.</returns>
	internal static ArgbColor? ReadColor(Brush? brush) =>
		brush is SolidColorBrush { Color: var color } ? new ArgbColor(A: color.A, R: color.R, G: color.G, B: color.B) : null;

	/// <summary>
	/// Creates the brush that tiles a checkerboard of two colors, with a color drawn over it when one is given.
	/// </summary>
	/// <param name="first">The color of the cells at the top left and the bottom right of a tile.</param>
	/// <param name="second">The color of the other two cells of a tile.</param>
	/// <param name="cellSize">The edge of one cell.</param>
	/// <param name="over">
	/// The color to draw over the tiles, or <see langword="null"/> for the checkerboard alone.
	/// </param>
	internal static Brush CreateCheckerboard(ArgbColor first, ArgbColor second, double cellSize, ArgbColor? over)
	{
		double tile = cellSize * 2.0;
		var bounds = new Rect(x: 0.0, y: 0.0, width: tile, height: tile);

		var drawing = new DrawingGroup();

		drawing.Children.Add(new GeometryDrawing(CreateBrush(first), pen: null, new RectangleGeometry(bounds)));

		drawing.Children.Add(
			new GeometryDrawing(
				CreateBrush(second),
				pen: null,

				new GeometryGroup
				{
					Children =
					[
						new RectangleGeometry(new Rect(x: cellSize, y: 0.0, width: cellSize, height: cellSize)),
						new RectangleGeometry(new Rect(x: 0.0, y: cellSize, width: cellSize, height: cellSize)),
					],
				}
			)
		);

		if (over is { } color)
			drawing.Children.Add(new GeometryDrawing(CreateBrush(color), pen: null, new RectangleGeometry(bounds)));

		var brush = new DrawingBrush(drawing)
		{
			TileMode = TileMode.Tile,
			Stretch = Stretch.None,
			Viewbox = bounds,
			ViewboxUnits = BrushMappingMode.Absolute,
			Viewport = bounds,
			ViewportUnits = BrushMappingMode.Absolute,
		};

		brush.Freeze();

		return brush;
	}

	/// <summary>
	/// Creates the brush that paints another brush over a checkerboard, for a surface of a known size.
	/// </summary>
	/// <param name="paint">The brush that may be translucent.</param>
	/// <param name="first">The color of the first cell of the checkerboard.</param>
	/// <param name="second">The color of the second cell.</param>
	/// <param name="cellSize">The edge of one cell.</param>
	/// <param name="width">The width of the surface.</param>
	/// <param name="height">The height of the surface.</param>
	internal static Brush CreateOverCheckerboard(Brush paint, ArgbColor first, ArgbColor second, double cellSize, double width, double height)
	{
		var bounds = new Rect(x: 0.0, y: 0.0, width, height);

		var drawing = new DrawingGroup();

		drawing.Children.Add(new GeometryDrawing(CreateCheckerboard(first, second, cellSize, over: null), pen: null, new RectangleGeometry(bounds)));
		drawing.Children.Add(new GeometryDrawing(paint, pen: null, new RectangleGeometry(bounds)));

		var brush = new DrawingBrush(drawing) { Stretch = Stretch.Fill };

		brush.Freeze();

		return brush;
	}

	/// <summary>Reads the size that an element was laid out at.</summary>
	/// <param name="element">The element.</param>
	internal static (double Width, double Height) GetSize(FrameworkElement element) => (element.ActualWidth, element.ActualHeight);

	/// <summary>Calls back when an element is laid out at another size.</summary>
	/// <param name="element">The element.</param>
	/// <param name="changed">The callback.</param>
	internal static IDisposable TrackSize(FrameworkElement element, Action changed)
	{
		void Handler(object sender, SizeChangedEventArgs e) => changed();

		element.SizeChanged += Handler;

		return new ActionSubscription(() => element.SizeChanged -= Handler);
	}

	/// <summary>
	/// Reports a press of the left button on an element, the moves while it stays pressed, and its end,
	/// with the pointer captured in between.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="pressed">The callback for the press, with the position in the coordinates of the element.</param>
	/// <param name="moved">The callback for a move while the button is held.</param>
	/// <param name="ended">The callback for the release of the button and for the loss of the capture.</param>
	internal static IDisposable TrackPointer(FrameworkElement element, Action<double, double> pressed, Action<double, double> moved, Action ended)
	{
		void Down(object sender, MouseButtonEventArgs e)
		{
			if (e.ChangedButton != MouseButton.Left || !element.CaptureMouse())
				return;

			Point point = e.GetPosition(element);

			pressed(point.X, point.Y);
			e.Handled = true;
		}

		void Move(object sender, MouseEventArgs e)
		{
			if (!element.IsMouseCaptured)
				return;

			Point point = e.GetPosition(element);

			moved(point.X, point.Y);
		}

		void Up(object sender, MouseButtonEventArgs e)
		{
			if (e.ChangedButton != MouseButton.Left || !element.IsMouseCaptured)
				return;

			element.ReleaseMouseCapture();
			e.Handled = true;
		}

		void Lost(object sender, MouseEventArgs e) => ended();

		element.MouseLeftButtonDown += Down;
		element.MouseMove += Move;
		element.MouseLeftButtonUp += Up;
		element.LostMouseCapture += Lost;

		return new ActionSubscription(() =>
		{
			element.MouseLeftButtonDown -= Down;
			element.MouseMove -= Move;
			element.MouseLeftButtonUp -= Up;
			element.LostMouseCapture -= Lost;
		});
	}

	/// <summary>Finds the model of the swatch that holds an element of its template.</summary>
	/// <param name="source">The element that the pointer pressed.</param>
	internal static ColorSwatchModel? FindSwatch(object? source)
	{
		var current = source as DependencyObject;

		while (current is not null)
		{
			if (current is FrameworkElement { DataContext: ColorSwatchModel model })
				return model;

			current = current is Visual ? VisualTreeHelper.GetParent(current) : LogicalTreeHelper.GetParent(current);
		}

		return null;
	}

	/// <summary>Calls back when a text box loses the keyboard focus.</summary>
	/// <param name="field">The text box.</param>
	/// <param name="lost">The callback.</param>
	internal static IDisposable SubscribeLostFocus(TextBox field, Action lost)
	{
		void Handler(object sender, RoutedEventArgs e) => lost();

		field.LostKeyboardFocus += Handler;

		return new ActionSubscription(() => field.LostKeyboardFocus -= Handler);
	}

	/// <summary>Tells whether a text box holds the keyboard focus, which the wheel needs before it steps the field.</summary>
	/// <param name="field">The text box.</param>
	internal static bool HasFocus(TextBox field) => field.IsKeyboardFocusWithin;

	/// <summary>Calls back when the wheel turns over a text box, before the text box scrolls its text.</summary>
	/// <param name="field">The text box.</param>
	/// <param name="turned">
	/// The callback, which receives the notches of the turn, positive away from the user, and answers whether it used
	/// them, which handles the event.
	/// </param>
	internal static IDisposable SubscribeWheel(TextBox field, Func<double, bool> turned)
	{
		void Handler(object sender, MouseWheelEventArgs e)
		{
			if (turned(e.Delta / 120.0))
				e.Handled = true;
		}

		field.PreviewMouseWheel += Handler;

		return new ActionSubscription(() => field.PreviewMouseWheel -= Handler);
	}

	/// <summary>Calls back when a button is clicked.</summary>
	/// <param name="button">The button.</param>
	/// <param name="clicked">The callback.</param>
	internal static IDisposable SubscribeClick(Button button, Action clicked)
	{
		void Handler(object sender, RoutedEventArgs e) => clicked();

		button.Click += Handler;

		return new ActionSubscription(() => button.Click -= Handler);
	}

	/// <summary>Calls back with the value of a slider when it changes.</summary>
	/// <param name="slider">The slider.</param>
	/// <param name="changed">The callback.</param>
	internal static IDisposable SubscribeValue(Slider slider, Action<double> changed)
	{
		void Handler(object sender, RoutedPropertyChangedEventArgs<double> e) => changed(e.NewValue);

		slider.ValueChanged += Handler;

		return new ActionSubscription(() => slider.ValueChanged -= Handler);
	}

	/// <summary>Marks a field whose text is no value, which the template shows with the error border.</summary>
	/// <param name="field">The field.</param>
	/// <param name="isInvalid">Whether the text is no value.</param>
	internal static void SetInvalid(TextBox field, bool isInvalid) => ColorPicker.SetIsInvalid(field, isInvalid);

	/// <summary>Creates the popup that shows a picker below its placement target.</summary>
	/// <param name="placementTarget">The element that the popup is placed against.</param>
	/// <param name="picker">The content of the popup.</param>
	internal static Popup CreatePopup(UIElement placementTarget, ColorPicker picker)
	{
		var popup = new Popup
		{
			PlacementTarget = placementTarget,
			Placement = PlacementMode.Bottom,
			StaysOpen = false,
			AllowsTransparency = false,
			PopupAnimation = PopupAnimation.None,
			Child = picker,
		};

		KeyboardNavigation.SetTabNavigation(picker, KeyboardNavigationMode.Cycle);

		return popup;
	}

	/// <summary>Anchors the popup to a rectangle of its target, or to the whole target.</summary>
	/// <param name="popup">The popup.</param>
	/// <param name="anchor">The rectangle in the coordinates of the target, or <see langword="null"/>.</param>
	internal static void Place(Popup popup, Rect? anchor) => popup.PlacementRectangle = anchor ?? Rect.Empty;

	/// <summary>Lets go of the placement target, which holds a popup that has no parent, and of the picker.</summary>
	/// <param name="popup">The popup.</param>
	internal static void ReleasePopup(Popup popup)
	{
		popup.PlacementTarget = null;
		popup.Child = null;
	}

	/// <summary>Reads the element that holds the keyboard focus.</summary>
	/// <param name="placementTarget">The placement target, which WPF does not need to find the focus.</param>
	internal static object? GetFocusedElement(UIElement placementTarget) => Keyboard.FocusedElement;

	/// <summary>Gives the focus back to the element that held it before a popup opened.</summary>
	/// <param name="element">The element that held the focus.</param>
	/// <param name="placementTarget">The placement target.</param>
	internal static void RestoreFocus(object? element, UIElement placementTarget)
	{
		if (element is UIElement { IsVisible: true, IsEnabled: true, Focusable: true } focusable)
			Keyboard.Focus(focusable);
	}

	/// <summary>Moves the focus into the picker once the popup laid it out.</summary>
	/// <param name="picker">The picker.</param>
	internal static void FocusLater(ColorPicker picker)
	{
		picker.Dispatcher.BeginInvoke(
			DispatcherPriority.Input,

			() =>
			{
				if (picker.IsVisible && picker.FocusEntry())
					return;

				Keyboard.Focus(picker);
			}
		);
	}

	private static Color ToColor(ArgbColor color) => Color.FromArgb(a: color.A, r: color.R, g: color.G, b: color.B);

	private sealed class ActionSubscription(Action dispose) : IDisposable
	{
		public void Dispose() => dispose();
	}
}
