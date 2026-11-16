using System.IO;
using AvalonDock.Core;
using AvalonDock.Layout;
using Nickelony.CodeKit.Documents.Views.Layout;

namespace Nickelony.Samples.Wpf.Tests;

/// <summary>
/// Covers the layouts that a person saves by name, switches between and deletes, which the Layout menu
/// of the window runs.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class SampleWindowLayoutTests
{
	private static EditorLayout LayoutOf(SampleWindow window) => window.Workbench.Tabs.Layout;

	private static LayoutAnchorable ListsOf(SampleWindow window) =>
		window.DockManager.Layout.Descendents().OfType<LayoutAnchorable>().Single(anchorable => anchorable.ContentId == "lists");

	private static string Shape(SampleWindow window)
	{
		return string.Join(
			' ',

			LayoutOf(window)
				.Groups.Select(group => "[" + string.Join(' ', group.Tabs.Select(tab => Path.GetFileName(tab.DocumentUri.ToString()))) + "]")
		);
	}

	[TestMethod]
	public async Task ALayoutSavedByName_ComesBackWhenItIsSwitchedTo_AndADeletedOneLeavesTheDefault()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				EditorLayout layout = LayoutOf(window);
				SampleDockState state = window.DockState;

				Assert.AreEqual(1, layout.Groups.Count);

				state.SaveLayout("single");

				EditorTab first = layout.Groups[0].Tabs[0];
				EditorTab second = layout.Groups[0].Tabs[1];

				_ = layout.MoveToNewGroup(second, first.Group!, EditorSplitKind.Right);

				state.SaveLayout("side by side");

				Assert.AreEqual("side by side", state.Layouts.ActiveName);
				Assert.AreEqual(2, layout.Groups.Count);

				Assert.IsTrue(state.SwitchLayout("single"));
				Assert.AreEqual(1, layout.Groups.Count, Shape(window));

				Assert.IsTrue(state.SwitchLayout("SIDE BY SIDE"));
				Assert.AreEqual(2, layout.Groups.Count, Shape(window));
				Assert.AreEqual("side by side", state.Layouts.ActiveName);

				Assert.IsFalse(state.SwitchLayout("missing"));
				Assert.AreEqual("side by side", state.Layouts.ActiveName);

				Assert.IsTrue(state.DeleteLayout());
				Assert.IsNull(state.Layouts.ActiveName);
				Assert.IsNull(state.Layouts.Find("side by side"));
				Assert.IsFalse(state.DeleteLayout(), "The default layout cannot be deleted.");

				await Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task TheLayoutMenu_ListsTheSavedLayoutsAndChecksTheOneInForce()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				window.DockState.SaveLayout("review");

				System.Windows.Controls.MenuItem layoutMenu = window.LayoutMenu;

				layoutMenu.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.MenuItem.SubmenuOpenedEvent));

				System.Windows.Controls.MenuItem[] items = [.. layoutMenu.Items.OfType<System.Windows.Controls.MenuItem>()];

				Assert.AreSequenceEqual(
					["_Default layout", "review", "_Save layout as...", "De_lete layout"],
					[.. items.Select(item => (string)item.Header)]
				);

				Assert.IsTrue(items[1].IsChecked);
				Assert.IsFalse(items[0].IsChecked);
				Assert.IsTrue(items[3].IsEnabled);

				return Task.CompletedTask;
			}
		);
	}

	[TestMethod]
	public async Task SwitchingBackToTheDefaultLayout_BringsAnAutoHiddenPanelBack()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWindowAsync(
			directory,

			window =>
			{
				SampleDockState state = window.DockState;
				LayoutAnchorable lists = ListsOf(window);

				Assert.IsFalse(lists.IsAutoHidden);

				lists.ToggleAutoHide();
				Assert.IsTrue(lists.IsAutoHidden);

				state.SaveLayout("Hidden Lists");
				Assert.IsTrue(state.SwitchLayout(null));

				LayoutAnchorable after = ListsOf(window);

				Assert.IsFalse(after.IsAutoHidden, "The default layout shows the Lists panel docked.");

				return Task.CompletedTask;
			}
		);
	}
}
