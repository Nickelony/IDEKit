#if AVALONIADRAGDROP
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Styling;
using Nickelony.Toolkit.Theming.Avalonia;
using Element = Avalonia.Controls.Control;

namespace Nickelony.Toolkit.DragDrop.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Media;
using Element = System.Windows.FrameworkElement;

namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;

#endif // AVALONIADRAGDROP
/// <summary>Reads the values that the theme of the drag and drop package gives a control, in the one call shape that both engines share.</summary>
internal static class DragDropLookTestHelpers
{
	/// <summary>Reads the color of a solid brush.</summary>
	internal static Color ColorOf(object? brush)
	{
#if AVALONIADRAGDROP
		return ((ISolidColorBrush)brush!).Color;
#else
		return ((SolidColorBrush)brush!).Color;
#endif // AVALONIADRAGDROP
	}

	/// <summary>Applies the template of a control that has none yet, which does nothing when the control has one.</summary>
	internal static void ApplyTemplate(Element element)
	{
#if AVALONIADRAGDROP
		element.ApplyTemplate();
#else
		_ = element.ApplyTemplate();
#endif // AVALONIADRAGDROP
	}

	/// <summary>Reads the value of a key as the element sees it now.</summary>
	internal static object? Lookup(Element element, object key)
	{
#if AVALONIADRAGDROP
		_ = element.TryFindResource(key, element.ActualThemeVariant, out object? value);
		return value;
#else
		return element.TryFindResource(key);
#endif // AVALONIADRAGDROP
	}

	/// <summary>Reads the Dark value of a key.</summary>
	internal static object? DarkValue(Element element, object key)
	{
#if AVALONIADRAGDROP
		_ = element.TryFindResource(key, ThemeVariant.Dark, out object? value);
		return value;
#else
		ResourceDictionary dark = new() { Source = DragDropResourceKeys.DarkThemeUri };
		return dark[key];
#endif // AVALONIADRAGDROP
	}

	/// <summary>Reads the value of a key under high contrast: the fixed palette in Avalonia and the system colors in WPF.</summary>
	internal static object? HighContrastValue(Element element, object key)
	{
#if AVALONIADRAGDROP
		_ = element.TryFindResource(key, ThemeVariantResolver.HighContrast, out object? value);
		return value;
#else
		ResourceDictionary classic = new() { Source = new Uri("pack://application:,,,/Nickelony.Toolkit.DragDrop.Wpf;component/Themes/Classic.xaml") };
		return classic[key];
#endif // AVALONIADRAGDROP
	}
}
