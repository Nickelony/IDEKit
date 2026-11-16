using System.Windows;
using System.Windows.Controls;
using AvalonDock.Controls;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf;

/// <summary>
/// The panel of the tab strip of a document pane, which hides the tabs that do not fit and never reorders the tabs
/// of the model.
/// </summary>
/// <remarks>
/// <para>
/// The panel of AvalonDock moves the selected tab of an overflowing strip to the front
/// of the model, which fights the strip order that the editor layout owns, and loops against the pin border.
/// This panel scrolls instead: it shows the first tab that fits and the tabs after it, and when the selected tab
/// is among the ones that do not, it starts the run at the first tab from which the selected one fits.
/// </para>
/// </remarks>
internal sealed class EditorTabStrip : DocumentPaneTabPanel
{
	protected override Size ArrangeOverride(Size finalSize)
	{
		List<TabItem> tabs = [.. Children.OfType<TabItem>().Where(static tab => tab.Visibility != Visibility.Collapsed)];

		int selected = tabs.FindIndex(static tab => tab.IsSelected);
		int first = 0;

		// Moves the start of the run past the tabs in front of the selected one until the selected tab ends inside the strip.
		while (selected > first && RunWidth(tabs, first, selected) > finalSize.Width)
			first++;

		double offset = 0;

		for (int i = 0; i < tabs.Count; i++)
		{
			TabItem tab = tabs[i];
			double width = tab.DesiredSize.Width + tab.Margin.Left + tab.Margin.Right;

			if (i < first || (offset + width > finalSize.Width && i != selected))
			{
				tab.Visibility = Visibility.Hidden;
				continue;
			}

			tab.Visibility = Visibility.Visible;
			tab.Arrange(new Rect(x: offset, y: 0, width: tab.DesiredSize.Width, height: finalSize.Height));

			offset += width;
		}

		return finalSize;
	}

	// The width of the tabs from the first one to the last one, both included.
	private static double RunWidth(List<TabItem> tabs, int first, int last)
	{
		double width = 0;

		for (int i = first; i <= last; i++)
			width += tabs[i].DesiredSize.Width + tabs[i].Margin.Left + tabs[i].Margin.Right;

		return width;
	}
}
