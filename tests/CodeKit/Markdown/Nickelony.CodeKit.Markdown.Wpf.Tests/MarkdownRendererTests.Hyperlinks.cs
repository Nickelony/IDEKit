using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Navigation;
using System.Windows.Threading;
using static Nickelony.CodeKit.Markdown.Wpf.Tests.MarkdownRendererTestHelpers;

namespace Nickelony.CodeKit.Markdown.Wpf.Tests;

public sealed partial class MarkdownRendererTests
{
	[TestMethod]
	public void CreateContent_HyperlinkRequestNavigate_IsSuppressed()
	{
		// The renderer owns activation, so an ambient NavigationService must never navigate the link
		// a second time; the handler marks the request as handled.
		FrameworkElement element = MarkdownRenderer.CreateContent("[docs](https://example.com)", MarkdownRenderTheme.Default, WithOpener());
		var viewer = (FlowDocumentScrollViewer)element;
		Hyperlink hyperlink = FindAll<Hyperlink>(viewer.Document).Single();

		var requestNavigateEvent = new RequestNavigateEventArgs(new Uri("https://example.com"), "https://example.com");
		hyperlink.RaiseEvent(requestNavigateEvent);

		Assert.IsTrue(requestNavigateEvent.Handled);
	}

	[TestMethod]
	public void CreateContentTree_ContentInteractionEnabled_HyperlinkTakesKeyboardFocus()
	{
		var options = new MarkdownRenderOptions { AllowContentInteraction = true, TryOpenLink = _ => true };
		FlowDocument document = MarkdownRenderer.CreateContentTree("[docs](https://example.com)", MarkdownRenderTheme.Default, options);

		Hyperlink hyperlink = FindAll<Hyperlink>(document).Single();

		Assert.IsTrue(hyperlink.Focusable);
	}

	[TestMethod]
	public void CreateContentTree_DefaultOptions_HyperlinkStaysUnfocusable()
	{
		FlowDocument document = MarkdownRenderer.CreateContentTree("[docs](https://example.com)", MarkdownRenderTheme.Default, WithOpener());

		Hyperlink hyperlink = FindAll<Hyperlink>(document).Single();

		Assert.IsFalse(hyperlink.Focusable);
	}

	[TestMethod]
	public void CreateContent_ContentInteractionEnabled_EnterOnAFocusedLinkOpensIt()
	{
		Uri? openedUri = null;

		var options = new MarkdownRenderOptions
		{
			AllowContentInteraction = true,

			TryOpenLink = uri =>
			{
				openedUri = uri;
				return true;
			},
		};

		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent("[docs](https://example.com)", MarkdownRenderTheme.Default, options);

		using HostWindow window = ShowViewer(viewer);

		Hyperlink hyperlink = FindAll<Hyperlink>(viewer.Document).Single();

		Assert.IsTrue(hyperlink.Focus(), "The link must take the keyboard focus for this test.");

		KeyEventArgs enter = RaiseKeyDown(hyperlink, Key.Enter, viewer);

		Assert.AreEqual("https://example.com/", openedUri?.AbsoluteUri);
		Assert.IsTrue(enter.Handled);
	}

	[TestMethod]
	public void CreateContent_ContentInteractionEnabled_OtherKeyOnAFocusedLinkDoesNotOpenIt()
	{
		Uri? openedUri = null;

		var options = new MarkdownRenderOptions
		{
			AllowContentInteraction = true,

			TryOpenLink = uri =>
			{
				openedUri = uri;
				return true;
			},
		};

		var viewer = (FlowDocumentScrollViewer)MarkdownRenderer.CreateContent("[docs](https://example.com)", MarkdownRenderTheme.Default, options);

		using HostWindow window = ShowViewer(viewer);

		Hyperlink hyperlink = FindAll<Hyperlink>(viewer.Document).Single();

		Assert.IsTrue(hyperlink.Focus(), "The link must take the keyboard focus for this test.");

		KeyEventArgs press = RaiseKeyDown(hyperlink, Key.A, viewer);

		Assert.IsNull(openedUri);
		Assert.IsFalse(press.Handled);
	}

	[TestMethod]
	public void CreateContent_ContentInteractionEnabled_TabVisitsTheOpenableLinksInDocumentOrder()
	{
		var options = new MarkdownRenderOptions { AllowContentInteraction = true, TryOpenLink = _ => true };

		var viewer = (FlowDocumentScrollViewer)
			MarkdownRenderer.CreateContent(
				"[first](https://a.example), [dead](javascript:alert(1)) and [second](https://b.example)",
				MarkdownRenderTheme.Default,
				options
			);

		using HostWindow window = ShowViewer(viewer);

		List<Hyperlink> links = [.. FindAll<Hyperlink>(viewer.Document)];

		Assert.HasCount(3, links);
		Assert.IsTrue(links[0].Focus(), "The first link must take the keyboard focus for this test.");

		// The link that the renderer cannot open is no keyboard stop, so the tab key passes it.
		Assert.IsTrue(links[0].MoveFocus(new TraversalRequest(FocusNavigationDirection.Next)));
		Assert.AreSame(links[2], Keyboard.FocusedElement);
	}

	private static HostWindow ShowViewer(FlowDocumentScrollViewer viewer)
	{
		HostWindow window = WpfTestHost.ShowInHostWindow(viewer);

		viewer.UpdateLayout();
		WpfTestHost.PumpDispatcher(viewer.Dispatcher, DispatcherPriority.Background);

		return window;
	}

	private static KeyEventArgs RaiseKeyDown(Hyperlink hyperlink, Key key, FrameworkElement shownElement)
	{
		var press = new KeyEventArgs(
			keyboard: Keyboard.PrimaryDevice,
			inputSource: PresentationSource.FromVisual(shownElement)!,
			timestamp: Environment.TickCount,
			key
		)
		{
			RoutedEvent = Keyboard.KeyDownEvent,
		};

		hyperlink.RaiseEvent(press);

		return press;
	}
}
