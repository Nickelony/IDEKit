using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;

/// <summary>
/// Gives the hover presenter and its pointer source their Avalonia calls: the pointer subscriptions on a text area and the quick-fix row.
/// </summary>
/// <remarks>
/// <para>
/// The pointer events are the spot where the engines disagree on names: Avalonia raises the routed pointer-moved event, which the source listens
/// to on both routing stages, and the pointer-exited event.
/// </para>
/// <para>
/// The toolkit has no inline hyperlink, so the link of the quick-fix row is a text block that acts on a pointer release and reports
/// itself to assistive technology as a hyperlink that a client invokes.
/// </para>
/// </remarks>
internal static class HoverSeam
{
	// The optional key of the color of a link row, which no theme file defines yet, so the row takes the text color of the frame unless a host defines it.
	private const string LinkForegroundKey = "FeaturePopupChromeLinkForeground";

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='SubscribePointer']/*"/>
	internal static IDisposable SubscribePointer(TextArea textArea, Action<Point> moved, Action left)
	{
		void MovedHandler(object? sender, PointerEventArgs e) => moved(e.GetPosition(textArea));
		void LeftHandler(object? sender, PointerEventArgs e) => left();

		textArea.AddHandler(
			routedEvent: InputElement.PointerMovedEvent,
			handler: MovedHandler,
			routes: RoutingStrategies.Tunnel | RoutingStrategies.Bubble,
			handledEventsToo: true
		);

		textArea.PointerExited += LeftHandler;

		return new ActionSubscription(() =>
		{
			textArea.RemoveHandler(InputElement.PointerMovedEvent, MovedHandler);
			textArea.PointerExited -= LeftHandler;
		});
	}

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='CreateQuickFixPanel']/*"/>
	internal static Control CreateQuickFixPanel(Control content) => new StackPanel { Children = { content } };

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='AddQuickFixLink']/*"/>
	internal static void AddQuickFixLink(Control panel, TextArea textArea, string label, Action invoked)
	{
		// A text block takes pointer input only where its text is, and a link is as wide as its text, so a press beside it reaches the popup.
		var link = new QuickFixLink(invoked)
		{
			Text = label,
			TextDecorations = TextDecorations.Underline,
			Cursor = new Cursor(StandardCursorType.Hand),
			Margin = new Thickness(left: 0, top: 6, right: 0, bottom: 0),
			HorizontalAlignment = HorizontalAlignment.Left,
		};

		// The link inherits the text color of the frame unless a theme or a host defines the key of the link color.
		if (textArea.TryFindResource(LinkForegroundKey, textArea.ActualThemeVariant, out _))
			link.Bind(TextBlock.ForegroundProperty, link.GetResourceObservable(LinkForegroundKey));

		((StackPanel)panel).Children.Add(link);
	}

	private sealed class QuickFixLink(Action invoked) : TextBlock
	{
		private bool _isPressed;

		internal void Invoke() => invoked();

		protected override void OnPointerPressed(PointerPressedEventArgs e)
		{
			base.OnPointerPressed(e);

			if (e.Handled || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
				return;

			_isPressed = true;
			e.Pointer.Capture(this);
			e.Handled = true;
		}

		// The link acts on the release, so the menu it opens does not receive the release of the press that opened it.
		protected override void OnPointerReleased(PointerReleasedEventArgs e)
		{
			base.OnPointerReleased(e);

			if (!_isPressed || e.InitialPressMouseButton != MouseButton.Left)
				return;

			_isPressed = false;
			e.Pointer.Capture(null);
			e.Handled = true;

			if (new Rect(Bounds.Size).Contains(e.GetPosition(this)))
				invoked();
		}

		protected override AutomationPeer OnCreateAutomationPeer() => new QuickFixLinkAutomationPeer(this);
	}

	private sealed class QuickFixLinkAutomationPeer(QuickFixLink owner) : TextBlockAutomationPeer(owner), IInvokeProvider
	{
		void IInvokeProvider.Invoke() => owner.Invoke();
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Hyperlink;
	}
}
