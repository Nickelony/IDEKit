using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Dock.Avalonia.Controls;
using Nickelony.Toolkit.TreeList;
using Nickelony.Toolkit.TreeList.Files;

namespace Nickelony.Samples.Avalonia.Tests;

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
	/// Finds the group of tabs that shows the editor of the pane, which is the document dock of the dock control.
	/// </summary>
	/// <remarks>
	/// The dock puts a document in its tree from a queued job, so the queue runs once first.
	/// </remarks>
	internal static object? TabGroupOf(SamplePane pane)
	{
		Dispatcher.UIThread.RunJobs();
		return pane.Editor.FindAncestorOfType<DocumentControl>()?.DataContext;
	}

	/// <summary>Reads the tool tip of the status line.</summary>
	internal static object? StatusLineToolTip(SampleWindow window) => ToolTip.GetTip(window.StatusLine);
}
