using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace Nickelony.CodeKit.Markdown.Avalonia.Tests;

public sealed partial class MarkdownRendererTests
{
	private const int ColumnsBeyondTheThemeWidth = 45;

	[TestMethod]
	public void CreateContent_WideTableWhenScrollingHorizontally_ScrollsToItsColumns()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally };
		using HostWindow window = ShowWideTable(options, out ScrollViewer viewer);

		Assert.AreEqual(ScrollBarVisibility.Auto, viewer.HorizontalScrollBarVisibility);
		Assert.AreEqual(MarkdownRenderTheme.Default.MaxWidth, viewer.Viewport.Width, 1.0);
		Assert.IsGreaterThan(ColumnsBeyondTheThemeWidth * 30.0, viewer.Extent.Width, "The columns must keep a width of their own.");
	}

	[TestMethod]
	public void CreateContent_WideTableByDefault_ClipsAtTheThemeWidth()
	{
		using HostWindow window = ShowWideTable(MarkdownRenderOptions.Default, out ScrollViewer viewer);

		Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);
		Assert.AreEqual(viewer.Viewport.Width, viewer.Extent.Width, 1.0);
	}

	[TestMethod]
	public void CreateContent_WideTableWhenScrollingHorizontallyWithScrollingOff_ClipsAtTheThemeWidth()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally, AllowScrolling = false };
		using HostWindow window = ShowWideTable(options, out ScrollViewer viewer);

		Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);
	}

	[TestMethod]
	public void CreateContent_NarrowTableWhenScrollingHorizontally_WrapsAtTheViewerWidth()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally };
		var viewer = (ScrollViewer)MarkdownRenderer.CreateContent("| a | b |\n|---|---|\n| 1 | 2 |", options: options);

		Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);
		Assert.IsTrue(double.IsNaN(((Control)viewer.Content!).Width));
	}

	[TestMethod]
	public void CreateContentTree_WideTableWhenScrollingHorizontally_GivesThePanelTheWidthOfItsColumns()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally };
		Control panel = MarkdownRenderer.CreateContentTree(WideTableMarkdown(), options: options);

		Assert.IsGreaterThan(MarkdownRenderTheme.Default.MaxWidth, panel.Width);
	}

	private static HostWindow ShowWideTable(MarkdownRenderOptions options, out ScrollViewer viewer)
	{
		viewer = (ScrollViewer)MarkdownRenderer.CreateContent(WideTableMarkdown(), options: options);

		HostWindow window = AvaloniaTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();

		return window;
	}

	private static string WideTableMarkdown()
	{
		string header = "| " + string.Join(" | ", Enumerable.Range(0, ColumnsBeyondTheThemeWidth).Select(column => "h" + column)) + " |";
		string separator = "|" + string.Concat(Enumerable.Repeat("---|", ColumnsBeyondTheThemeWidth));
		string row = "| " + string.Join(" | ", Enumerable.Range(0, ColumnsBeyondTheThemeWidth).Select(column => "v" + column)) + " |";

		return string.Join('\n', "Text before the table.", string.Empty, header, separator, row);
	}
}
