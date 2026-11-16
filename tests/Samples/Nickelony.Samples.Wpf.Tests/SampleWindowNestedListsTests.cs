using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Nickelony.Samples.Wpf.Tests;

/// <summary>Covers the tree of the Nested lists tab, whose template binds the members of a group by name.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class SampleWindowNestedListsTests
{
	[TestMethod]
	public async Task TheGroupRows_ShowTheirNamesAndExpandersOnceTheTabIsShown()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				TreeView tree = window.GroupTree;
				TabControl tabs = ParentOfType<TabControl>(tree);

				tabs.SelectedItem = tabs.Items.OfType<TabItem>().Single(tab => tab.Content is DependencyObject content && IsInside(tree, content));
				tabs.UpdateLayout();

				Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, static () => { });

				// WPF binds public properties only, so a template that bound the internal members of a group showed an empty row that had no expander.
				var heroes = (TreeViewItem)tree.ItemContainerGenerator.ContainerFromIndex(0);
				var texts = new List<string>();

				CollectText(heroes, texts);

				CollectionAssert.Contains(texts, "Heroes");
				Assert.IsTrue(heroes.HasItems, "A group with models has children for the expander to open.");

				return Task.CompletedTask;
			}
		);
	}

	private static bool IsInside(DependencyObject child, DependencyObject ancestor)
	{
		for (DependencyObject? node = child; node is not null; node = LogicalTreeHelper.GetParent(node))
		{
			if (node == ancestor)
				return true;
		}

		return false;
	}

	private static T ParentOfType<T>(DependencyObject child)
		where T : DependencyObject
	{
		for (DependencyObject? node = LogicalTreeHelper.GetParent(child); node is not null; node = LogicalTreeHelper.GetParent(node))
		{
			if (node is T match)
				return match;
		}

		throw new InvalidOperationException("No ancestor of the requested type.");
	}

	private static void CollectText(DependencyObject root, List<string> texts)
	{
		for (int index = 0; index < VisualTreeHelper.GetChildrenCount(root); index++)
		{
			DependencyObject child = VisualTreeHelper.GetChild(root, index);

			if (child is TextBlock block)
				texts.Add(block.Text);

			CollectText(child, texts);
		}
	}
}
