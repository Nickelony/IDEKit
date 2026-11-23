#if !AVALONIA
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

/// <summary>
/// Reads the template of a context menu, whose platform default wraps the items in a grid that draws a gutter
/// for icons.
/// </summary>
internal static class MenuTemplateTestHelpers
{
	/// <summary>Reports whether the scroll viewer of a menu holds the items presenter and nothing around it.</summary>
	internal static bool ShowsOnlyItems(ContextMenu menu)
	{
		menu.ApplyTemplate();
		menu.Measure(new Size(400.0, 400.0));

		return FindScrollViewer(menu)?.Content is ItemsPresenter;
	}

	/// <summary>Reads when the scroll viewer of a menu shows its vertical scroll bar.</summary>
	internal static ScrollBarVisibility? VerticalScrollBarVisibilityOf(ContextMenu menu)
	{
		menu.ApplyTemplate();
		menu.Measure(new Size(400.0, 400.0));

		return FindScrollViewer(menu)?.VerticalScrollBarVisibility;
	}

	private static ScrollViewer? FindScrollViewer(DependencyObject root)
	{
		for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, i);

			if (child is ScrollViewer viewer)
				return viewer;

			if (FindScrollViewer(child) is { } found)
				return found;
		}

		return null;
	}
}
#endif // !AVALONIA
