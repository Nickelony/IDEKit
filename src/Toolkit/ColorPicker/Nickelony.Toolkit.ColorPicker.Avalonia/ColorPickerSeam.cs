using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Primitives.PopupPositioning;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Media.Immutable;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Avalonia;

/// <summary>
/// Gives the shared color picker its Avalonia calls: brushes, pointer capture, subscriptions, the popup and the focus.
/// </summary>
/// <remarks>
/// The two toolkit packages declare the same members, so the shared controls read one set of names.
/// An Avalonia popup outside the logical tree takes no control themes, so the picker would render as an empty frame;
/// the popup therefore takes its placement target as its logical parent.
/// </remarks>
internal static class ColorPickerSeam
{
	/// <summary>Creates the brush that paints a color.</summary>
	/// <param name="color">The color.</param>
	internal static IBrush CreateBrush(ArgbColor color) => new ImmutableSolidColorBrush(ToColor(color));

	/// <summary>Creates the brush that paints a gradient from the left to the right.</summary>
	/// <param name="stops">The offsets, between 0 and 1, and the color at each.</param>
	internal static IBrush CreateGradient(IReadOnlyList<(double Offset, ArgbColor Color)> stops)
	{
		return new ImmutableLinearGradientBrush(
			gradientStops: [.. stops.Select(stop => new ImmutableGradientStop(stop.Offset, ToColor(stop.Color)))],
			startPoint: new RelativePoint(0.0, 0.5, RelativeUnit.Relative),
			endPoint: new RelativePoint(1.0, 0.5, RelativeUnit.Relative)
		);
	}

	/// <summary>Reads the color of a solid brush.</summary>
	/// <param name="brush">The brush.</param>
	/// <returns>The color, or <see langword="null"/> when the brush is no solid color brush.</returns>
	internal static ArgbColor? ReadColor(IBrush? brush) =>
		brush is ISolidColorBrush { Color: var color } ? new ArgbColor(A: color.A, R: color.R, G: color.G, B: color.B) : null;

	/// <summary>
	/// Creates the brush that tiles a checkerboard of two colors, with a color drawn over it when one is given.
	/// </summary>
	/// <param name="first">The color of the cells at the top left and the bottom right of a tile.</param>
	/// <param name="second">The color of the other two cells of a tile.</param>
	/// <param name="cellSize">The edge of one cell.</param>
	/// <param name="over">
	/// The color to draw over the tiles, or <see langword="null"/> for the checkerboard alone.
	/// </param>
	internal static IBrush CreateCheckerboard(ArgbColor first, ArgbColor second, double cellSize, ArgbColor? over)
	{
		double tile = cellSize * 2.0;
		var bounds = new Rect(x: 0.0, y: 0.0, width: tile, height: tile);

		var drawing = new DrawingGroup();

		drawing.Children.Add(new GeometryDrawing { Brush = CreateBrush(first), Geometry = new RectangleGeometry(bounds) });

		drawing.Children.Add(
			new GeometryDrawing
			{
				Brush = CreateBrush(second),

				Geometry = new GeometryGroup
				{
					Children =
					[
						new RectangleGeometry(new Rect(x: cellSize, y: 0.0, width: cellSize, height: cellSize)),
						new RectangleGeometry(new Rect(x: 0.0, y: cellSize, width: cellSize, height: cellSize)),
					],
				},
			}
		);

		if (over is { } color)
			drawing.Children.Add(new GeometryDrawing { Brush = CreateBrush(color), Geometry = new RectangleGeometry(bounds) });

		return new DrawingBrush(drawing)
		{
			TileMode = TileMode.Tile,
			Stretch = Stretch.None,
			SourceRect = new RelativeRect(bounds, RelativeUnit.Absolute),
			DestinationRect = new RelativeRect(bounds, RelativeUnit.Absolute),
		};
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
	internal static IBrush CreateOverCheckerboard(IBrush paint, ArgbColor first, ArgbColor second, double cellSize, double width, double height)
	{
		var bounds = new Rect(x: 0.0, y: 0.0, width, height);

		var drawing = new DrawingGroup();

		drawing.Children.Add(
			new GeometryDrawing { Brush = CreateCheckerboard(first, second, cellSize, over: null), Geometry = new RectangleGeometry(bounds) }
		);

		drawing.Children.Add(new GeometryDrawing { Brush = paint, Geometry = new RectangleGeometry(bounds) });

		return new DrawingBrush(drawing) { Stretch = Stretch.Fill };
	}

	/// <summary>Reads the size that an element was laid out at.</summary>
	/// <param name="element">The element.</param>
	internal static (double Width, double Height) GetSize(Control element) => (element.Bounds.Width, element.Bounds.Height);

	/// <summary>Calls back when an element is laid out at another size.</summary>
	/// <param name="element">The element.</param>
	/// <param name="changed">The callback.</param>
	internal static IDisposable TrackSize(Control element, Action changed)
	{
		void Handler(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == Visual.BoundsProperty)
				changed();
		}

		element.PropertyChanged += Handler;

		return new ActionSubscription(() => element.PropertyChanged -= Handler);
	}

	/// <summary>
	/// Reports a press of the left button on an element, the moves while it stays pressed, and its end,
	/// with the pointer captured in between.
	/// </summary>
	/// <param name="element">The element.</param>
	/// <param name="pressed">The callback for the press, with the position in the coordinates of the element.</param>
	/// <param name="moved">The callback for a move while the button is held.</param>
	/// <param name="ended">The callback for the release of the button and for the loss of the capture.</param>
	internal static IDisposable TrackPointer(Control element, Action<double, double> pressed, Action<double, double> moved, Action ended)
	{
		void Down(object? sender, PointerPressedEventArgs e)
		{
			PointerPoint point = e.GetCurrentPoint(element);

			if (!point.Properties.IsLeftButtonPressed)
				return;

			e.Pointer.Capture(element);
			pressed(point.Position.X, point.Position.Y);
			e.Handled = true;
		}

		void Move(object? sender, PointerEventArgs e)
		{
			if (e.Pointer.Captured != element)
				return;

			Point point = e.GetPosition(element);

			moved(point.X, point.Y);
		}

		void Up(object? sender, PointerReleasedEventArgs e)
		{
			if (e.Pointer.Captured != element)
				return;

			e.Pointer.Capture(null);
			e.Handled = true;
		}

		void Lost(object? sender, PointerCaptureLostEventArgs e) => ended();

		element.PointerPressed += Down;
		element.PointerMoved += Move;
		element.PointerReleased += Up;
		element.PointerCaptureLost += Lost;

		return new ActionSubscription(() =>
		{
			element.PointerPressed -= Down;
			element.PointerMoved -= Move;
			element.PointerReleased -= Up;
			element.PointerCaptureLost -= Lost;
		});
	}

	/// <summary>Finds the model of the swatch that holds an element of its template.</summary>
	/// <param name="source">The element that the pointer pressed.</param>
	internal static ColorSwatchModel? FindSwatch(object? source)
	{
		return (source as Visual)
			?.GetSelfAndVisualAncestors()
			.OfType<Control>()
			.Select(control => control.DataContext)
			.OfType<ColorSwatchModel>()
			.FirstOrDefault();
	}

	/// <summary>Calls back when a text box loses the keyboard focus.</summary>
	/// <param name="field">The text box.</param>
	/// <param name="lost">The callback.</param>
	internal static IDisposable SubscribeLostFocus(TextBox field, Action lost)
	{
		void Handler(object? sender, RoutedEventArgs e) => lost();

		field.LostFocus += Handler;

		return new ActionSubscription(() => field.LostFocus -= Handler);
	}

	/// <summary>Tells whether a text box holds the keyboard focus, which the wheel needs before it steps the field.</summary>
	/// <param name="field">The text box.</param>
	internal static bool HasFocus(TextBox field) => field.IsKeyboardFocusWithin;

	/// <summary>Calls back when the wheel turns over a text box, before the text box handles it.</summary>
	/// <param name="field">The text box.</param>
	/// <param name="turned">
	/// The callback, which receives the notches of the turn, positive away from the user, and answers whether it used
	/// them, which handles the event.
	/// </param>
	internal static IDisposable SubscribeWheel(TextBox field, Func<double, bool> turned)
	{
		void Handler(object? sender, PointerWheelEventArgs e)
		{
			if (turned(e.Delta.Y))
				e.Handled = true;
		}

		field.AddHandler(InputElement.PointerWheelChangedEvent, Handler, RoutingStrategies.Tunnel);

		return new ActionSubscription(() => field.RemoveHandler(InputElement.PointerWheelChangedEvent, Handler));
	}

	/// <summary>Calls back when a button is clicked.</summary>
	/// <param name="button">The button.</param>
	/// <param name="clicked">The callback.</param>
	internal static IDisposable SubscribeClick(Button button, Action clicked)
	{
		void Handler(object? sender, RoutedEventArgs e) => clicked();

		button.Click += Handler;

		return new ActionSubscription(() => button.Click -= Handler);
	}

	/// <summary>Calls back with the value of a slider when it changes.</summary>
	/// <param name="slider">The slider.</param>
	/// <param name="changed">The callback.</param>
	internal static IDisposable SubscribeValue(Slider slider, Action<double> changed)
	{
		void Handler(object? sender, AvaloniaPropertyChangedEventArgs e)
		{
			if (e.Property == RangeBase.ValueProperty && e.NewValue is double value)
				changed(value);
		}

		slider.PropertyChanged += Handler;

		return new ActionSubscription(() => slider.PropertyChanged -= Handler);
	}

	/// <summary>Marks a field whose text is no value, which the template shows with the error border.</summary>
	/// <param name="field">The field.</param>
	/// <param name="isInvalid">Whether the text is no value.</param>
	internal static void SetInvalid(TextBox field, bool isInvalid) => ColorPicker.SetIsInvalid(field, isInvalid);

	/// <summary>Creates the popup that shows a picker below its placement target.</summary>
	/// <param name="placementTarget">The element that the popup is placed against.</param>
	/// <param name="picker">The content of the popup.</param>
	internal static Popup CreatePopup(Control placementTarget, ColorPicker picker)
	{
		var popup = new Popup
		{
			PlacementTarget = placementTarget,
			Placement = PlacementMode.BottomEdgeAlignedLeft,
			IsLightDismissEnabled = true,
			Child = picker,
		};

		((ISetLogicalParent)popup).SetParent(placementTarget);
		KeyboardNavigation.SetTabNavigation(picker, KeyboardNavigationMode.Cycle);

		return popup;
	}

	/// <summary>Anchors the popup to a rectangle of its target, or to the whole target.</summary>
	/// <param name="popup">The popup.</param>
	/// <param name="anchor">The rectangle in the coordinates of the target, or <see langword="null"/>.</param>
	internal static void Place(Popup popup, Rect? anchor) => popup.PlacementRect = anchor;

	/// <summary>Lets go of the placement target, the logical parent and the picker of a popup.</summary>
	/// <param name="popup">The popup.</param>
	internal static void ReleasePopup(Popup popup)
	{
		((ISetLogicalParent)popup).SetParent(null);
		popup.PlacementTarget = null;
		popup.Child = null;
	}

	/// <summary>Reads the element that holds the keyboard focus.</summary>
	/// <param name="placementTarget">An element of the window that holds the focus.</param>
	internal static object? GetFocusedElement(Control placementTarget) => TopLevel.GetTopLevel(placementTarget)?.FocusManager?.GetFocusedElement();

	/// <summary>Gives the focus back to the element that held it before a popup opened.</summary>
	/// <param name="element">The element that held the focus.</param>
	/// <param name="placementTarget">The placement target.</param>
	internal static void RestoreFocus(object? element, Control placementTarget)
	{
		if (element is InputElement { IsVisible: true, IsEffectivelyEnabled: true, Focusable: true } focusable)
			focusable.Focus();
	}

	/// <summary>Moves the focus into the picker once the popup laid it out.</summary>
	/// <param name="picker">The picker.</param>
	internal static void FocusLater(ColorPicker picker)
	{
		Dispatcher.UIThread.Post(
			() =>
			{
				if (picker.IsEffectivelyVisible)
					picker.FocusEntry();
			},

			DispatcherPriority.Loaded
		);
	}

	private static Color ToColor(ArgbColor color) => Color.FromArgb(a: color.A, r: color.R, g: color.G, b: color.B);

	private sealed class ActionSubscription(Action dispose) : IDisposable
	{
		public void Dispose() => dispose();
	}
}
