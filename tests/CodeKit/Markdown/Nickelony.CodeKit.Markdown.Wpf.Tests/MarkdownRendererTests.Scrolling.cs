using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using static Nickelony.CodeKit.Markdown.Wpf.Tests.MarkdownRendererTestHelpers;
using EditorControl = ICSharpCode.AvalonEdit.TextEditor;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

public sealed partial class MarkdownRendererTests
{
	protected override void AssumeWheelScrollingEnabled()
	{
		if (SystemParameters.WheelScrollLines == 0)
			Assert.Inconclusive("The test requires wheel scrolling, which this machine has disabled.");
	}

	[TestMethod]
	public void CreateContent_ScrollingDisabled_WheelDoesNotScrollViewer()
	{
		AssumeWheelScrollingEnabled();

		string body = CreateScrollableBody();
		MarkdownRenderTheme theme = MarkdownRenderTheme.Default with { MaxHeight = 150.0 };

		var options = new MarkdownRenderOptions { AllowScrolling = false };
		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent(body, theme, options);

		using HostWindow window = WpfTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();
		WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

		ScrollViewer innerScrollViewer = WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First();

		Assert.IsGreaterThan(0.0, innerScrollViewer.ScrollableHeight, "The viewer must be scrollable for this test.");

		double initialOffset = innerScrollViewer.VerticalOffset;

		RaiseMouseWheel(innerScrollViewer, -Mouse.MouseWheelDeltaForOneLine);
		WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(initialOffset, innerScrollViewer.VerticalOffset);
	}

	[TestMethod]
	public void CreateContent_WheelChainingDisabled_ViewerKeepsTheWheel()
	{
		AssumeWheelScrollingEnabled();

		string body = CreateScrollableBody();
		MarkdownRenderTheme theme = MarkdownRenderTheme.Default with { MaxHeight = 150.0 };

		var options = new MarkdownRenderOptions { AllowWheelChaining = false };
		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent(body, theme, options);

		using HostWindow window = ShowContentInsideHostScroller(viewer, out ScrollViewer hostScrollViewer);

		ScrollViewer viewerScrollViewer = WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First();

		double hostOffsetBeforeWheel = hostScrollViewer.VerticalOffset;

		// The wheel is raised on the viewer's own scroll surface, as a real routed wheel event would
		// reach it; with chaining disabled nothing forwards it to the host scroller.
		RaiseMouseWheel(viewerScrollViewer, -Mouse.MouseWheelDeltaForOneLine);
		WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

		Assert.AreEqual(hostOffsetBeforeWheel, hostScrollViewer.VerticalOffset);
	}

	[TestMethod]
	public void CreateContent_WheelScrollsClampedCodeBlock_TracksTheEditorScrollBar()
	{
		AssumeWheelScrollingEnabled();

		(HostWindow window, FlowDocumentScrollViewer viewer, EditorControl editor, _) = CreateScrollableTooltipWithCodeBlock(
			(FlowDocumentScrollViewer)CreateScrollableCodeBlockViewer()
		);

		using (window)
		{
			var editorScrollInfo = (IScrollInfo)editor.TextArea;

			editorScrollInfo.SetVerticalOffset(0.0);
			WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

			RaiseMouseWheel(editor, -Mouse.MouseWheelDeltaForOneLine);
			WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

			ScrollBar editorScrollBar = WpfTestHost
				.FindVisualDescendants<ScrollBar>(editor)
				.First(scrollBar => scrollBar.Orientation == Orientation.Vertical);

			Assert.IsGreaterThan(0.0, editorScrollInfo.VerticalOffset);
			Assert.IsGreaterThan(0.0, editorScrollBar.Value, "The editor's scroll bar must track a wheel scroll, not only the text surface offset.");
		}
	}

	[DataRow(120, 3, 1.0, false, false)]
	[DataRow(240, 3, 2.0, false, false)]
	[DataRow(-120, 3, 1.0, false, false)]
	[DataRow(60, 3, 0.5, false, false)]
	[DataRow(180, 3, 1.5, false, false)]
	[DataRow(120, 0, 1.0, true, false)]
	[DataRow(120, -1, 1.0, false, true)]
	[TestMethod]
	public void WheelStep_FromDelta_MapsNotchesAndWheelSettings(
		int delta,
		int linesPerNotch,
		double expectedNotches,
		bool expectedDisabled,
		bool expectedPageStep
	)
	{
		var step = MarkdownScrollChaining.WheelStep.FromDelta(delta, linesPerNotch);

		Assert.AreEqual(expectedNotches, step.Notches, 1e-9);
		Assert.AreEqual(expectedDisabled, step.IsDisabled);
		Assert.AreEqual(expectedPageStep, step.IsPageStep);
	}

	[TestMethod]
	public void WheelStep_FromDelta_ExtremeDelta_DoesNotOverflow()
	{
		// Math.Abs(int.MinValue) overflows; the helper computes the magnitude on the widened value, so even
		// the most negative delta maps to a positive notch count instead of throwing.
		var step = MarkdownScrollChaining.WheelStep.FromDelta(int.MinValue, 3);

		Assert.AreEqual(2147483648.0 / 120.0, step.Notches, 1e-6);
		Assert.IsFalse(step.IsDisabled);
		Assert.IsFalse(step.IsPageStep);
	}

	// The operating system's setting that one notch scrolls one page reads as a negative lines-per-notch value, and a machine's own setting is
	// not the test's to change, so these scenarios hand the wheel step to the scroll routine.
	private const int PageScrollLinesPerNotch = -1;

	[DataRow(-1.0, 1.0, DisplayName = "OneNotchDown")]
	[DataRow(-0.5, 0.5, DisplayName = "HalfANotchDown")]
	[DataRow(-2.0, 2.0, DisplayName = "TwoNotchesDown")]
	[TestMethod]
	public void ScrollByWheel_PageScrolling_MovesTheViewerByThePagesOfTheNotches(double notchesTowardTheEnd, double expectedPages)
	{
		ScrollViewer scrollViewer = ShowTallScrollViewer(out HostWindow window);

		using (window)
		{
			int delta = (int)Math.Round(notchesTowardTheEnd * Mouse.MouseWheelDeltaForOneLine);

			bool applied = MarkdownScrollChaining.ScrollByWheel(
				scrollViewer,
				delta,
				MarkdownScrollChaining.WheelStep.FromDelta(delta, PageScrollLinesPerNotch)
			);

			WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);

			Assert.IsTrue(applied);
			Assert.AreEqual(expectedPages * scrollViewer.ViewportHeight, scrollViewer.VerticalOffset, 0.5);
		}
	}

	[TestMethod]
	public void ScrollByWheel_PageScrollingTowardTheStart_MovesTheViewerBackOnePage()
	{
		ScrollViewer scrollViewer = ShowTallScrollViewer(out HostWindow window);

		using (window)
		{
			scrollViewer.ScrollToVerticalOffset(2.0 * scrollViewer.ViewportHeight);
			WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);

			int delta = Mouse.MouseWheelDeltaForOneLine;

			MarkdownScrollChaining.ScrollByWheel(scrollViewer, delta, MarkdownScrollChaining.WheelStep.FromDelta(delta, PageScrollLinesPerNotch));
			WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);

			Assert.AreEqual(scrollViewer.ViewportHeight, scrollViewer.VerticalOffset, 0.5);
		}
	}

	[TestMethod]
	public void ScrollByWheel_ThreeLinesPerNotch_MovesTheViewerByThreeLineUnits()
	{
		ScrollViewer scrollViewer = ShowTallScrollViewer(out HostWindow window);

		using (window)
		{
			int delta = -Mouse.MouseWheelDeltaForOneLine;

			MarkdownScrollChaining.ScrollByWheel(scrollViewer, delta, MarkdownScrollChaining.WheelStep.FromDelta(delta, linesPerNotch: 3));
			WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);

			// WPF's own wheel step: three lines of the 16-DIP line unit.
			Assert.AreEqual(48.0, scrollViewer.VerticalOffset, 0.5);
		}
	}

	[TestMethod]
	public void ScrollByWheel_WheelScrollingDisabled_ScrollsNothingAndReportsTheWheelUnused()
	{
		ScrollViewer scrollViewer = ShowTallScrollViewer(out HostWindow window);

		using (window)
		{
			int delta = -Mouse.MouseWheelDeltaForOneLine;

			bool applied = MarkdownScrollChaining.ScrollByWheel(
				scrollViewer,
				delta,
				MarkdownScrollChaining.WheelStep.FromDelta(delta, linesPerNotch: 0)
			);

			WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);

			Assert.IsFalse(applied);
			Assert.AreEqual(0.0, scrollViewer.VerticalOffset);
		}
	}

	[TestMethod]
	public void ScrollEditorByWheel_PageScrolling_MovesTheCodeBlockByOnePagePerNotch()
	{
		(HostWindow window, FlowDocumentScrollViewer viewer, EditorControl editor, _) = CreateScrollableTooltipWithCodeBlock(
			(FlowDocumentScrollViewer)CreateScrollableCodeBlockViewer()
		);

		using (window)
		{
			var scrollInfo = (IScrollInfo)editor.TextArea;

			scrollInfo.SetVerticalOffset(0.0);
			WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

			Assert.IsGreaterThan(
				scrollInfo.ViewportHeight,
				scrollInfo.ExtentHeight - scrollInfo.ViewportHeight,
				"The block must be scrollable by more than a page."
			);

			int delta = -Mouse.MouseWheelDeltaForOneLine;

			bool scrolled = MarkdownScrollChaining.ScrollEditorByWheel(
				editor,
				delta,
				MarkdownScrollChaining.WheelStep.FromDelta(delta, PageScrollLinesPerNotch)
			);

			Assert.IsTrue(scrolled);
			Assert.AreEqual(scrollInfo.ViewportHeight, scrollInfo.VerticalOffset, 0.5);
		}
	}

	[TestMethod]
	public void ScrollEditorByWheel_WheelScrollingDisabled_ScrollsNothingAndReportsTheWheelUnused()
	{
		(HostWindow window, FlowDocumentScrollViewer viewer, EditorControl editor, _) = CreateScrollableTooltipWithCodeBlock(
			(FlowDocumentScrollViewer)CreateScrollableCodeBlockViewer()
		);

		using (window)
		{
			var scrollInfo = (IScrollInfo)editor.TextArea;

			scrollInfo.SetVerticalOffset(0.0);
			WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

			int delta = -Mouse.MouseWheelDeltaForOneLine;

			bool scrolled = MarkdownScrollChaining.ScrollEditorByWheel(
				editor,
				delta,
				MarkdownScrollChaining.WheelStep.FromDelta(delta, linesPerNotch: 0)
			);

			Assert.IsFalse(scrolled);
			Assert.AreEqual(0.0, scrollInfo.VerticalOffset);
		}
	}

	private static ScrollViewer ShowTallScrollViewer(out HostWindow window)
	{
		var scrollViewer = new ScrollViewer
		{
			Content = new Border { Height = 2000.0 },
			Height = 200.0,
			VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
			HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled,
		};

		window = WpfTestHost.ShowInHostWindow(scrollViewer);

		scrollViewer.UpdateLayout();
		WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);

		Assert.IsGreaterThan(scrollViewer.ViewportHeight, scrollViewer.ScrollableHeight, "The viewer must be scrollable by more than a page.");

		return scrollViewer;
	}

	protected override IDisposable ShowInHostWindow(FrameworkElement content)
	{
		HostWindow window = WpfTestHost.ShowInHostWindow(content);

		content.UpdateLayout();
		WpfTestHost.PumpDispatcher(content.Dispatcher, DispatcherPriority.Background);

		return window;
	}

	protected override IDisposable ShowInHostScroller(FrameworkElement content, out ScrollSurface hostScroller)
	{
		HostWindow window = ShowContentInsideHostScroller(content, out ScrollViewer scrollViewer);

		hostScroller = CreateSurface(scrollViewer);
		return window;
	}

	protected override ScrollSurface GetViewerSurface(FrameworkElement viewer) =>
		CreateSurface(WpfTestHost.FindVisualDescendants<ScrollViewer>(viewer).First());

	protected override ScrollSurface GetEditorSurface(EditorControl editor)
	{
		var scrollInfo = (IScrollInfo)editor.TextArea;

		return new ScrollSurface(
			readOffset: () => scrollInfo.VerticalOffset,

			writeOffset: offset =>
			{
				scrollInfo.SetVerticalOffset(offset);
				WpfTestHost.PumpDispatcher(editor.Dispatcher, DispatcherPriority.Background);
			},

			readScrollableHeight: () => scrollInfo.ExtentHeight - scrollInfo.ViewportHeight
		);
	}

	protected override void RaiseWheel(FrameworkElement target, bool down, double notches = 1.0)
	{
		int delta = (int)Math.Round(notches * Mouse.MouseWheelDeltaForOneLine);

		RaiseMouseWheel(target, down ? -delta : delta);
		WpfTestHost.PumpDispatcher(target.Dispatcher, DispatcherPriority.Background);
	}

	private static ScrollSurface CreateSurface(ScrollViewer scrollViewer)
	{
		return new ScrollSurface(
			readOffset: () => scrollViewer.VerticalOffset,

			writeOffset: offset =>
			{
				scrollViewer.ScrollToVerticalOffset(offset);
				WpfTestHost.PumpDispatcher(scrollViewer.Dispatcher, DispatcherPriority.Background);
			},

			readScrollableHeight: () => scrollViewer.ScrollableHeight
		);
	}
}
