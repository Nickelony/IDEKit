using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Nickelony.Toolkit.SpacedPanels.Wpf.Tests;

/// <summary>Lays a panel out without a window and reads back the rectangles its parent gave its children.</summary>
internal static class SpacedPanelTestHelpers
{
	/// <summary>
	/// Measures the panel with the given room and arranges it at the room, or at its desired size
	/// along an unbounded axis.
	/// </summary>
	internal static T Layout<T>(this T panel, double width, double height)
		where T : FrameworkElement
	{
		panel.Measure(new Size(width, height));

		panel.Arrange(
			new Rect(
				x: 0,
				y: 0,
				width: double.IsInfinity(width) ? panel.DesiredSize.Width : width,
				height: double.IsInfinity(height) ? panel.DesiredSize.Height : height
			)
		);

		return panel;
	}

	/// <summary>
	/// Makes the panel round to whole pixels at 100 percent scale, as the Avalonia panels do at the scale
	/// of their root.
	/// </summary>
	internal static T AtWholePixels<T>(this T panel)
		where T : FrameworkElement
	{
		panel.UseLayoutRounding = true;
		VisualTreeHelper.SetRootDpi(panel, new DpiScale(1, 1));

		return panel;
	}

	/// <summary>Adds the child at a grid cell and returns it.</summary>
	internal static TChild AddAt<TChild>(this Panel panel, TChild child, int row = 0, int column = 0, int rowSpan = 1, int columnSpan = 1)
		where TChild : UIElement
	{
		Grid.SetRow(child, row);
		Grid.SetColumn(child, column);
		Grid.SetRowSpan(child, rowSpan);
		Grid.SetColumnSpan(child, columnSpan);
		panel.Children.Add(child);

		return child;
	}

	/// <summary>
	/// The rectangle a parent arranged a child at, as <c>[x,y,width,height]</c>,
	/// or <c>collapsed</c> for a collapsed child.
	/// </summary>
	internal static string Slot(UIElement child)
	{
		if (child.Visibility == Visibility.Collapsed)
			return "collapsed";

		Rect slot = LayoutInformation.GetLayoutSlot((FrameworkElement)child);

		return string.Create(CultureInfo.InvariantCulture, $"[{slot.X:0.##},{slot.Y:0.##},{slot.Width:0.##},{slot.Height:0.##}]");
	}

	/// <summary>The rectangles of all children of the panel, separated by a space.</summary>
	internal static string Slots(Panel panel) => string.Join(' ', panel.Children.Cast<UIElement>().Select(Slot));

	/// <summary>The desired size of an element as <c>WxH</c>.</summary>
	internal static string Desired(UIElement element) =>
		string.Create(CultureInfo.InvariantCulture, $"{element.DesiredSize.Width:0.##}x{element.DesiredSize.Height:0.##}");
}
