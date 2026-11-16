using System.IO;
using Avalonia.Threading;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Avalonia;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Samples.Avalonia.Tests;

/// <summary>
/// Covers how the explorer of the window keeps its scroll position and its selected row when its folder is read again.
/// </summary>
[TestClass]
public sealed class SampleWindowExplorerScrollTests
{
	[TestMethod]
	public async Task Explorer_KeepsItsScrollPosition_WhenItIsRefreshed()
	{
		using var directory = new TemporaryDirectory("sample-");

		for (int index = 0; index < 80; index++)
			File.WriteAllText(Path.Combine(directory.Path, $"zfile{index:D2}.txt"), "x");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				window.Width = 800;
				window.Height = 500;

				window.UpdateLayout();

				TreeListController<FileTreeItem, string> controller = window.Workbench.Explorer.Controller;

				await SampleTestHost.WaitUntilAsync(() => controller.RowCount > 80, "The explorer did not list the files.");

				window.ExplorerView.ScrollIntoView(controller.RowCount - 1);
				await SettleAsync();

				int before = window.ExplorerView.FirstVisibleRow;

				Assert.IsGreaterThan(0, before, "The explorer must hold more rows than its viewport for the premise to hold.");

				// The tree is read again after a change of the folder, and the read must leave the scroll position alone.
				window.Workbench.Explorer.Refresh();
				await SettleAsync();

				Assert.AreEqual(before, window.ExplorerView.FirstVisibleRow);
			}
		);
	}

	[TestMethod]
	public async Task Explorer_KeepsTheRowOfAFileWhereItIsWhileItIsInView_AndScrollsItIntoViewWhenItIsNot()
	{
		using var directory = new TemporaryDirectory("sample-");

		for (int index = 0; index < 80; index++)
			File.WriteAllText(Path.Combine(directory.Path, $"zfile{index:D2}.txt"), "x");

		await SampleTestHost.RunWindowAsync(
			directory,

			async window =>
			{
				window.Width = 800;
				window.Height = 500;

				window.UpdateLayout();

				TreeListController<FileTreeItem, string> controller = window.Workbench.Explorer.Controller;
				TreeListView view = window.ExplorerView;

				await SampleTestHost.WaitUntilAsync(() => controller.RowCount > 80, "The explorer did not list the files.");

				// The window reveals the file of the first tab as it opens, which selects the row and scrolls to it; the test starts after that.
				await SampleTestHost.WaitUntilAsync(
					() => window.Workbench.Explorer.SelectedPath == window.Workbench.Files.LuaPath,
					"The explorer did not reveal the file of the first tab."
				);

				view.ScrollIntoView(controller.RowCount - 1);
				await SettleAsync();

				// A row in the middle of the view is the selected one, as it is when its file opens from a double-click.
				int middle = view.FirstVisibleRow + (view.VisibleRowCount / 2);
				string middlePath = controller.GetRowSnapshot(middle)!.Key;

				controller.SelectKeys([middlePath]);
				await SettleAsync();

				int before = view.FirstVisibleRow;

				window.Workbench.Explorer.Refresh();
				await SettleAsync();

				Assert.AreEqual(before, view.FirstVisibleRow, "The row of the selected file moved.");

				// A file whose row is in view opens without moving the list, as a double-click opens it.
				await window.Workbench.Tabs.OpenAsync(middlePath);
				await SettleAsync();

				Assert.AreEqual(before, view.FirstVisibleRow, "The row of the opened file moved.");

				// A file above the view scrolls into view when it opens.
				string first = Path.Combine(directory.Path, "zfile00.txt");
				await window.Workbench.Tabs.OpenAsync(first);

				await SampleTestHost.WaitUntilAsync(
					() =>
					{
						int row = controller.FindRowIndex(first);
						return row >= view.FirstVisibleRow && row < view.FirstVisibleRow + view.VisibleRowCount;
					},

					"The row of the opened file is out of view."
				);
			}
		);
	}

	/// <summary>
	/// Returns once every job queued at a higher priority than the background, such as a layout pass
	/// or a scroll into view, has run.
	/// </summary>
	private static Task SettleAsync() => Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background).GetTask();
}
