using System.Windows;
using System.Windows.Media;
using System.Windows.Threading;
using AvalonDock.Controls;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Samples.Wpf.Tests;

/// <summary>
/// Reads the parts of the window that the toolkit decides: the rows of the explorer, the groups of tabs
/// and the tool tips.
/// </summary>
internal static class SampleWindowTestHelpers
{
	/// <summary>
	/// Reads the path of the file that the selected explorer row stands for, or <see langword="null"/> when no row
	/// is selected.
	/// </summary>
	internal static string? SelectedExplorerPath(SampleWindow window) => window.Workbench.Explorer.SelectedPath;

	/// <summary>Reports whether the folder row above the selected explorer row is expanded.</summary>
	internal static bool SelectedExplorerRowIsInAnExpandedFolder(SampleWindow window)
	{
		TreeListController<FileTreeItem, string> controller = window.Workbench.Explorer.Controller;

		return controller.GetSelectedRows() is [{ HasParent: true, ParentKey: { } parent }, ..]
			&& controller.GetRowSnapshot(controller.FindRowIndex(parent)) is { IsExpanded: true };
	}

	/// <summary>
	/// Finds the group of tabs that shows the editor of the pane, which is the document pane of AvalonDock
	/// that holds it.
	/// </summary>
	/// <remarks>
	/// The dock makes the controls of a new pane from queued work and puts the selected document in the tree
	/// of its pane, so the queue runs once first, and the editor of a tab that is not shown has no group.
	/// </remarks>
	internal static object? TabGroupOf(SamplePane pane)
	{
		Dispatcher.CurrentDispatcher.Invoke(DispatcherPriority.ApplicationIdle, static () => { });

		for (
			DependencyObject? parent = pane.Editor;
			parent is not null;
			parent = VisualTreeHelper.GetParent(parent) ?? LogicalTreeHelper.GetParent(parent)
		)
		{
			if (parent is LayoutDocumentPaneControl control)
				return control.Model;
		}

		return null;
	}

	/// <summary>Reads the tool tip of the status line.</summary>
	internal static object? StatusLineToolTip(SampleWindow window) => window.StatusLine.ToolTip;
}
