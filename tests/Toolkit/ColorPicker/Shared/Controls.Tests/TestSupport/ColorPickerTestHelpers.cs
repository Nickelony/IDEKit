using Nickelony.Toolkit.ColorSpaces;
#if AVALONIA
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Nickelony.Toolkit.Theming.Avalonia;
using Brush = Avalonia.Media.IBrush;
using Element = Avalonia.Controls.Control;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Brush = System.Windows.Media.Brush;
using Element = System.Windows.FrameworkElement;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.ColorPicker.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// The helpers that the tests of the color picker controls share: sizing, reading a brush, and reading a key
/// in a variant.
/// </summary>
internal static class ColorPickerTestHelpers
{
	/// <summary>Realizes a control at a fixed size, so the parts that lay out have a size to compute with.</summary>
	/// <param name="control">The control, which is not initialized yet.</param>
	/// <param name="width">The width.</param>
	/// <param name="height">The height.</param>
	/// <returns>The scope to dispose when the test is done.</returns>
	internal static IDisposable RealizeAt(Element control, double width, double height)
	{
		control.Width = width;
		control.Height = height;

		IDisposable scope = TestHost.Realize(control);

#if AVALONIA
		control.UpdateLayout();
#else
		control.Measure(new Size(width, height));
		control.Arrange(new Rect(x: 0, y: 0, width, height));
		control.UpdateLayout();
#endif // AVALONIA

		return scope;
	}

	/// <summary>
	/// Runs the work that the dispatcher of an element queued, such as the event that a popup raises after it closed.
	/// </summary>
	/// <param name="element">An element of the thread.</param>
	internal static void Pump(Element element) => TestHost.PumpDispatcher(element.Dispatcher, DispatcherPriority.Background);

	/// <summary>Reads the color of a solid brush as an 8-bit color.</summary>
	/// <param name="brush">The brush.</param>
	internal static ArgbColor ColorOf(Brush? brush)
	{
#if AVALONIA
		Color color = ((ISolidColorBrush)brush!).Color;
#else
		Color color = ((SolidColorBrush)brush!).Color;
#endif // AVALONIA

		return new ArgbColor(A: color.A, R: color.R, G: color.G, B: color.B);
	}

	/// <summary>
	/// Reads the stops of a linear gradient brush as offsets and 8-bit colors, also when the gradient is drawn
	/// over a checkerboard.
	/// </summary>
	/// <param name="brush">The brush.</param>
	internal static IReadOnlyList<(double Offset, ArgbColor Color)> StopsOf(Brush? brush)
	{
#if AVALONIA
		var gradient = (IGradientBrush)DrawnBrushesOf(brush).First(drawn => drawn is IGradientBrush);
#else
		var gradient = (GradientBrush)DrawnBrushesOf(brush).First(drawn => drawn is GradientBrush);
#endif // AVALONIA

		return
		[
			.. gradient.GradientStops.Select(stop =>
				(stop.Offset, new ArgbColor(A: stop.Color.A, R: stop.Color.R, G: stop.Color.G, B: stop.Color.B))
			),
		];
	}

	/// <summary>
	/// Lists the brushes that a brush paints with, in the order they are drawn:
	/// the brush itself when it draws nothing, and otherwise the brushes of each drawing of its tile, where a brush
	/// that is a tile of its own stands in place of the brushes it draws.
	/// </summary>
	/// <param name="brush">The brush.</param>
	internal static IReadOnlyList<Brush> DrawnBrushesOf(Brush? brush)
	{
		List<Brush> drawn = [];

		Collect(brush, drawn);

		return drawn;

		static void Collect(Brush? brush, List<Brush> into)
		{
			if (brush is null)
				return;

			if (brush is not DrawingBrush { Drawing: { } drawing })
			{
				into.Add(brush);
				return;
			}

			CollectDrawing(drawing, into);
		}

		static void CollectDrawing(Drawing drawing, List<Brush> into)
		{
			switch (drawing)
			{
				case DrawingGroup group:
					foreach (Drawing child in group.Children)
						CollectDrawing(child, into);

					break;

				case GeometryDrawing { Brush: { } painted }:
					Collect(painted, into);
					break;
			}
		}
	}

	/// <summary>
	/// Lists the solid colors that a brush paints with, in the order they are drawn, so the last one is the color
	/// over the checkerboard.
	/// </summary>
	/// <param name="brush">The brush.</param>
	internal static IReadOnlyList<ArgbColor> DrawnColorsOf(Brush? brush)
	{
#if AVALONIA
		return [.. DrawnBrushesOf(brush).Where(drawn => drawn is ISolidColorBrush).Select(ColorOf)];
#else
		return [.. DrawnBrushesOf(brush).Where(drawn => drawn is SolidColorBrush).Select(ColorOf)];
#endif // AVALONIA
	}

	/// <summary>Reads the edge of the tile that a brush repeats, which is two cells of a checkerboard.</summary>
	/// <param name="brush">The brush, which is a tiled drawing.</param>
	internal static double TileSizeOf(Brush? brush)
	{
#if AVALONIA
		return ((DrawingBrush)brush!).DestinationRect.Rect.Width;
#else
		return ((DrawingBrush)brush!).Viewport.Width;
#endif // AVALONIA
	}

	/// <summary>
	/// Reads the value of a key under high contrast: the fixed palette in Avalonia and the system colors of the Classic
	/// dictionary in WPF.
	/// </summary>
	/// <param name="control">A control that resolves the theme.</param>
	/// <param name="key">The key of <see cref="ColorPickerResourceKeys"/>.</param>
	internal static object? HighContrastValueOf(Element control, object key)
	{
#if AVALONIA
		_ = control.TryFindResource(key, ThemeVariantResolver.HighContrast, out object? value);
		return value;
#else
		var classic = new ResourceDictionary
		{
			Source = new Uri("pack://application:,,,/Nickelony.Toolkit.ColorPicker.Wpf;component/Themes/Classic.xaml"),
		};

		return classic[key];
#endif // AVALONIA
	}

	/// <summary>Reads a resource through a control, which resolves the theme variant that the control shows.</summary>
	/// <param name="control">The control.</param>
	/// <param name="key">The key of <see cref="ColorPickerResourceKeys"/>.</param>
	internal static object? Lookup(Element control, object key)
	{
#if AVALONIA
		control.TryFindResource(key, control.ActualThemeVariant, out object? value);
		return value;
#else
		return control.TryFindResource(key);
#endif // AVALONIA
	}

	/// <summary>
	/// Reads the Dark value of a key, with no application merged: Avalonia resolves the Dark variant and WPF reads
	/// the Dark dictionary.
	/// </summary>
	/// <param name="key">The key of <see cref="ColorPickerResourceKeys"/>.</param>
	internal static ArgbColor DarkValueOf(object key)
	{
#if AVALONIA
		var control = new ColorSquare();

		using IDisposable scope = TestHost.Realize(control);

		control.TryFindResource(key, ThemeVariant.Dark, out object? value);

		return ColorOf((Brush?)value);
#else
		var dark = new ResourceDictionary { Source = ColorPickerResourceKeys.DarkThemeUri };

		return ColorOf((Brush?)dark[key]);
#endif // AVALONIA
	}

	/// <summary>Tells whether an element shows.</summary>
	/// <param name="element">The element.</param>
	internal static bool IsShown(Element element)
	{
#if AVALONIA
		return element.IsVisible;
#else
		return element.Visibility == Visibility.Visible;
#endif // AVALONIA
	}

	/// <summary>
	/// Creates an element that stands for a part of the template of a swatch, which holds the model of the swatch
	/// as its data.
	/// </summary>
	/// <param name="model">The model.</param>
	internal static Element SourceOf(ColorSwatchModel model) => new Border { DataContext = model };

	/// <summary>Clicks a button the way a pointer or a key does, which raises its click event.</summary>
	/// <param name="button">The button.</param>
	internal static void Click(Button button)
	{
#if AVALONIA
		button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
#else
		button.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
#endif // AVALONIA
	}

	/// <summary>
	/// Reads the rectangle that a popup is anchored to, or <see langword="null"/> when it is anchored
	/// to its whole target.
	/// </summary>
	/// <param name="popup">The popup.</param>
	internal static Rect? AnchorOf(Popup popup)
	{
#if AVALONIA
		return popup.PlacementRect;
#else
		return popup.PlacementRectangle.IsEmpty ? null : popup.PlacementRectangle;
#endif // AVALONIA
	}

	/// <summary>
	/// Presses the primary button on the swatch of a grid. Avalonia finds the element under the pointer, so a swatch
	/// that cannot be hit fails the call; WPF raises the press on the element of the swatch, because a realized control
	/// has no window to hit-test.
	/// </summary>
	/// <param name="picker">The realized picker that holds the grid.</param>
	/// <param name="grid">The grid.</param>
	/// <param name="index">The index of the swatch.</param>
	internal static void PressSwatch(Element picker, ColorSwatchGrid grid, int index)
	{
		Element swatch = TestHost
			.FindVisualDescendants<Border>(grid)
			.First(border => border.DataContext is ColorSwatchModel model && model.Index == index);

#if AVALONIA
		TopLevel window = TopLevel.GetTopLevel(picker)!;
		Point center = swatch.TranslatePoint(new Point(swatch.Bounds.Width / 2, swatch.Bounds.Height / 2), window)!.Value;

		window.MouseDown(center, MouseButton.Left);
		window.MouseUp(center, MouseButton.Left);
#else
		swatch.RaiseEvent(
			new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left)
			{
				RoutedEvent = Mouse.MouseDownEvent,
				Source = swatch,
			}
		);
#endif // AVALONIA
	}

	/// <summary>Reads the margin of an element as its left and top offsets.</summary>
	/// <param name="element">The element.</param>
	internal static (double Left, double Top) OffsetOf(Element element) => (element.Margin.Left, element.Margin.Top);
}
