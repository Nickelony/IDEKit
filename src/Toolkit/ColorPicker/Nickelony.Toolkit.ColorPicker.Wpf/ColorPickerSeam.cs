using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.Toolkit.ColorPicker.Wpf;

/// <summary>Gives the shared color picker its WPF calls: brushes, pointer capture, subscriptions, the popup and the focus.</summary>
/// <remarks>
/// The two toolkit packages declare the same members, so the shared controls read one set of names. A WPF popup is a topmost window
/// of its own that resolves resources through its placement target, so the popup needs no wiring beyond the target.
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
	/// Reports a press of the left button on an element, the moves while it stays pressed, and its end, with the pointer captured in between.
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
		DependencyObject? current = source as DependencyObject;

		while (current is not null)
		{
			if ((current as FrameworkElement)?.DataContext is ColorSwatchModel model)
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
	/// <param name="target">The element that the popup is placed against.</param>
	/// <param name="picker">The content of the popup.</param>
	internal static Popup CreatePopup(UIElement target, ColorPicker picker)
	{
		var popup = new Popup
		{
			PlacementTarget = target,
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

	/// <summary>Lets go of the placement target, which holds a popup that has no parent.</summary>
	/// <param name="popup">The popup.</param>
	internal static void ReleasePopup(Popup popup) => popup.PlacementTarget = null;

	/// <summary>Reads the element that holds the keyboard focus.</summary>
	/// <param name="target">The placement target, which WPF does not need to find the focus.</param>
	internal static object? GetFocusedElement(UIElement target) => Keyboard.FocusedElement;

	/// <summary>Gives the focus back to the element that held it before a popup opened.</summary>
	/// <param name="element">The element that held the focus.</param>
	/// <param name="target">The placement target.</param>
	internal static void RestoreFocus(object? element, UIElement target)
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
