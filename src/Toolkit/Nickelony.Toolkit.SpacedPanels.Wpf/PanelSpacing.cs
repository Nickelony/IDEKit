using System.Windows;
using System.Windows.Media;

namespace Nickelony.Toolkit.SpacedPanels.Wpf;

/// <summary>
/// The one registration and the one rounding rule of the spacing properties of every panel in this package.
/// </summary>
internal static class PanelSpacing
{
	/// <summary>
	/// Registers a spacing property: a finite <see cref="double"/> that defaults to 0 and affects measure.
	/// </summary>
	internal static DependencyProperty Register(string name, Type owner)
	{
		return DependencyProperty.Register(
			name,
			propertyType: typeof(double),
			ownerType: owner,
			typeMetadata: new FrameworkPropertyMetadata(0.0, FrameworkPropertyMetadataOptions.AffectsMeasure),
			validateValueCallback: IsFinite
		);
	}

	/// <summary>
	/// Rounds a length to a whole number of device pixels, the way WPF rounds the rectangle of a child
	/// under layout rounding.
	/// </summary>
	/// <remarks>
	/// Rounding every gap alike means that each gap of a panel covers the same number of device pixels.
	/// </remarks>
	internal static double RoundToDevicePixels(double value, double dpiScale)
	{
		double rounded = Math.Round(value * dpiScale) / dpiScale;
		return double.IsFinite(rounded) ? rounded : 0;
	}

	/// <summary>
	/// The spacing a panel lays out with: <paramref name="spacing"/> as set, or rounded to device pixels when the panel
	/// uses layout rounding.
	/// </summary>
	internal static double Resolve(FrameworkElement panel, double spacing, bool horizontal)
	{
		if (!panel.UseLayoutRounding || spacing == 0)
			return spacing;

		DpiScale dpi = VisualTreeHelper.GetDpi(panel);

		return RoundToDevicePixels(spacing, horizontal ? dpi.DpiScaleX : dpi.DpiScaleY);
	}

	/// <summary>
	/// A cell size rounded to device pixels when the panel uses layout rounding, otherwise unchanged.
	/// </summary>
	internal static double ResolveSize(FrameworkElement panel, double size, bool horizontal)
	{
		if (!panel.UseLayoutRounding)
			return size;

		DpiScale dpi = VisualTreeHelper.GetDpi(panel);

		return RoundToDevicePixels(size, horizontal ? dpi.DpiScaleX : dpi.DpiScaleY);
	}

	/// <summary>
	/// Whether a child takes part in the spacing, which a <see cref="Visibility.Collapsed"/> child does not.
	/// </summary>
	/// <remarks>
	/// A <see cref="Visibility.Hidden"/> child keeps its place and its gap, as it keeps its size.
	/// </remarks>
	internal static bool TakesPlace(UIElement child) => child.Visibility != Visibility.Collapsed;

	private static bool IsFinite(object value) => double.IsFinite((double)value);
}
