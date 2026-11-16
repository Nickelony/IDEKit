using System.Windows.Controls;
using System.Windows.Documents;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

public sealed partial class MarkdownRendererTests
{
	private const int ColumnsBeyondTheThemeWidth = 45;

	[TestMethod]
	public void CreateContent_WideTableWhenScrollingHorizontally_ScrollsToItsColumns()
	{
		using HostWindow window = ShowWideTable(
			new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally },
			out FlowDocumentScrollViewer viewer
		);

		ScrollViewer inner = WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First();

		Assert.AreEqual(ScrollBarVisibility.Auto, viewer.HorizontalScrollBarVisibility);
		Assert.AreEqual(MarkdownRenderTheme.Default.MaxWidth, viewer.ActualWidth, 1.0);
		Assert.IsGreaterThan(ColumnsBeyondTheThemeWidth * 30.0, inner.ExtentWidth, "The columns must keep a width of their own.");
		Assert.IsGreaterThan(0.0, inner.ScrollableWidth);
	}

	[TestMethod]
	public void CreateContent_WideTableByDefault_ClipsAtTheThemeWidthAndKeepsAViewer()
	{
		using HostWindow window = ShowWideTable(MarkdownRenderOptions.Default, out FlowDocumentScrollViewer viewer);

		ScrollViewer inner = WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First();

		Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);

		Assert.AreEqual(
			expected: MarkdownRenderTheme.Default.MaxWidth,
			actual: viewer.ActualWidth,
			delta: 1.0,
			message: "The viewer must not shrink to nothing around a table that wraps no further."
		);

		Assert.AreEqual(0.0, inner.ScrollableWidth);
	}

	[TestMethod]
	public void CreateContent_WideTableWhenScrollingHorizontallyWithScrollingOff_ClipsAtTheThemeWidth()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally, AllowScrolling = false };
		using HostWindow window = ShowWideTable(options, out FlowDocumentScrollViewer viewer);

		ScrollViewer inner = WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First();

		Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);
		Assert.AreEqual(MarkdownRenderTheme.Default.MaxWidth, viewer.ActualWidth, 1.0);

		// The paragraph before the table wraps at the viewer width. A page as wide as the table would lay it out wider and clip it.
		Assert.AreEqual(viewer.ActualWidth, inner.ExtentWidth, 1.0);
		Assert.AreEqual(0.0, ((FlowDocument)viewer.Document).MinPageWidth);
	}

	[TestMethod]
	public void CreateContent_NarrowTableWhenScrollingHorizontally_WrapsAtTheViewerWidth()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally };
		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent("| a | b |\n|---|---|\n| 1 | 2 |", options: options);

		using HostWindow window = WpfTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();

		Assert.AreEqual(ScrollBarVisibility.Disabled, viewer.HorizontalScrollBarVisibility);
		Assert.AreEqual(0.0, ((FlowDocument)viewer.Document).MinPageWidth);
	}

	[TestMethod]
	public void CreateContentTree_WideTableWhenScrollingHorizontally_ReportsTheWidthOfItsColumnsAsTheMinimumPageWidth()
	{
		var options = new MarkdownRenderOptions { WideContent = MarkdownWideContentMode.ScrollHorizontally };
		FlowDocument document = MarkdownRenderer.CreateContentTree(WideTableMarkdown(), options: options);

		Assert.IsGreaterThan(MarkdownRenderTheme.Default.MaxWidth, document.MinPageWidth);
	}

	private static HostWindow ShowWideTable(MarkdownRenderOptions options, out FlowDocumentScrollViewer viewer)
	{
		viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent(WideTableMarkdown(), options: options);

		HostWindow window = WpfTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();

		return window;
	}

	private static string WideTableMarkdown()
	{
		string header = "| " + string.Join(" | ", Enumerable.Range(0, ColumnsBeyondTheThemeWidth).Select(column => "h" + column)) + " |";
		string separator = "|" + string.Concat(Enumerable.Repeat("---|", ColumnsBeyondTheThemeWidth));
		string row = "| " + string.Join(" | ", Enumerable.Range(0, ColumnsBeyondTheThemeWidth).Select(column => "v" + column)) + " |";

		string paragraph = string.Join(' ', Enumerable.Repeat("A sentence of prose that is longer than the width of the viewer.", 20));

		return string.Join('\n', paragraph, string.Empty, header, separator, row);
	}
}
