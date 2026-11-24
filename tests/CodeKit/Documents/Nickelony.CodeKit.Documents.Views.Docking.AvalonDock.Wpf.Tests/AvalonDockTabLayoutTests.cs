using System.Diagnostics;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Nickelony.Testing;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf.Tests;

/// <summary>
/// Pins what the tabs of the editor area cost the layout of WPF when a document pane holds thirty of them: how many elements a tab
/// holds and how many tabs a new tab makes measure again.
/// </summary>
/// <remarks>
/// The time that a new tab takes to show grows with the number of open tabs, and none of that growth comes from the templates of this package: a
/// tab template that holds only its content, the tab strip panel of AvalonDock in place of the one of the adapter, and the header template
/// of AvalonDock in place of the one of the adapter each left the time of a new tab at thirty tabs where it was. The tests therefore bound what the
/// templates decide, the size of a tab and the tabs that a change invalidates, and leave the time that the library spends to the library.
/// </remarks>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockTabLayoutTests
{
	private const int TabCount = 30;

	// A tab holds the item of the strip, its border and accent, the library's header with its close button, and the header of the adapter; the
	// bound leaves room for a theme to add a few elements and fails for a tab that holds a nested panel of its own.
	private const int MaximumElementsPerTab = 30;

	private static IEnumerable<T> Find<T>(DependencyObject root)
		where T : DependencyObject
	{
		for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);

			if (child is T match)
				yield return match;

			foreach (T inner in Find<T>(child))
				yield return inner;
		}
	}

	private static int CountElements(DependencyObject root)
	{
		int count = 1;

		for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
			count += CountElements(VisualTreeHelper.GetChild(root, index));

		return count;
	}

	[TestMethod]
	public async Task ATab_HoldsFewElements_SoThirtyTabsStayCheapToMeasure()
	{
		await using var scene = new AvalonDockTestHost();

		for (int index = 0; index < TabCount; index++)
			_ = scene.Open($"tab{index}");

		AvalonDockTestHost.Settle();
		scene.Window.UpdateLayout();

		List<TabItem> tabs = [.. Find<TabItem>(scene.Window)];

		Assert.HasCount(TabCount, tabs);

		foreach (TabItem tab in tabs)
			Assert.IsLessThanOrEqualTo(MaximumElementsPerTab, CountElements(tab), "The elements of the tab " + tab.Header);
	}

	[TestMethod]
	public async Task ANewTab_InvalidatesTheMeasureOfTheTabItChangesOnly_NotOfTheOtherTabs()
	{
		await using var scene = new AvalonDockTestHost();

		for (int index = 0; index < TabCount - 1; index++)
		{
			_ = scene.Open($"tab{index}");
			AvalonDockTestHost.Settle();
		}

		_ = scene.Open("last");

		// The reconcile ran and the layout has not: the tabs that a layout pass would measure again are the ones that are not valid now.
		Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.Normal, static () => { });

		List<TabItem> tabs = [.. Find<TabItem>(scene.Window)];

		Assert.HasCount(TabCount, tabs);

		// The new tab, and the tab that was selected before, whose margin and accent change with the selection.
		Assert.IsLessThanOrEqualTo(2, tabs.Count(static tab => !tab.IsMeasureValid), "The tabs whose measure is invalid after a new tab.");
	}

	[TestMethod]
	[TestCategory(TestCategories.Performance)]
	public async Task ThirtyTabs_OpenedOneByOne_ShowWithinTheBudgetOfAFewSeconds()
	{
		await using var scene = new AvalonDockTestHost();

		var stopwatch = Stopwatch.StartNew();

		for (int index = 0; index < TabCount; index++)
		{
			_ = scene.Open($"tab{index}");
			AvalonDockTestHost.Settle();
		}

		scene.Window.UpdateLayout();

		// A tab takes about 5 to 8 milliseconds to reconcile and 13 to 20 to lay out at thirty open tabs, nearly all of it inside AvalonDock, and the
		// thirty together about a second with the settles, so the budget is for a runaway cost of the templates, which a tenth of it would not tell
		// from noise.
		Assert.IsLessThan(TimeSpan.FromSeconds(8.0), stopwatch.Elapsed);
	}
}
