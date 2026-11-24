using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Threading;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

public sealed partial class MarkdownRendererTests
{
	private const string ScrollBarBody =
		"```lua\nfunction Flow.SetStatistics(statistics: Statistics)\n```\n\nSet game or level statistics.\n\n@param statistics - The object to set.\n\nMore text.";

	// The height that the body takes when nothing limits it.
	private static double MeasureNaturalHeight()
	{
		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent(ScrollBarBody, MarkdownRenderTheme.Default with { MaxHeight = 5000.0 });

		using HostWindow window = WpfTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();

		return viewer.DesiredSize.Height;
	}

	private static ScrollBarVisibility ShowAndReadVerticalScrollBar(double maxHeight)
	{
		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent(ScrollBarBody, MarkdownRenderTheme.Default with { MaxHeight = maxHeight });

		using HostWindow window = WpfTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();
		WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

		ScrollViewer scrollViewer = WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First();

		return scrollViewer.ComputedVerticalScrollBarVisibility == System.Windows.Visibility.Visible ? ScrollBarVisibility.Visible : ScrollBarVisibility.Hidden;
	}

	[TestMethod]
	public void CreateContent_ContentThatFitsTheMaximumHeight_ShowsNoScrollBar()
	{
		double natural = MeasureNaturalHeight();

		Assert.AreEqual(ScrollBarVisibility.Hidden, ShowAndReadVerticalScrollBar(natural));
		Assert.AreEqual(ScrollBarVisibility.Hidden, ShowAndReadVerticalScrollBar(natural + 1.0));
	}

	[TestMethod]
	public void CreateContent_ContentTallerThanTheMaximumHeight_ShowsTheScrollBar()
	{
		double natural = MeasureNaturalHeight();

		Assert.AreEqual(ScrollBarVisibility.Visible, ShowAndReadVerticalScrollBar(natural - 20.0));
	}
}
