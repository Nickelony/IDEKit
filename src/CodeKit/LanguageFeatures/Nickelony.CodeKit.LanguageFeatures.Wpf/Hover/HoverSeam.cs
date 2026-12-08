using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

/// <summary>
/// Gives the hover presenter and its pointer source their WPF calls: the pointer subscriptions on a text area
/// and the quick-fix row.
/// </summary>
/// <remarks>
/// <para>
/// The pointer source is shared binding source, and the pointer events are the spot where the engines
/// disagree on names: WPF raises the previewed mouse move and the mouse leave.
/// </para>
/// <para>
/// The link of the quick-fix row is a hyperlink in a text block, which WPF announces as a hyperlink and invokes
/// without code of its own. The hyperlink takes no keyboard focus, so a press on it leaves the focus in the text area.
/// </para>
/// </remarks>
internal static class HoverSeam
{
	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='SubscribePointer']/*"/>
	internal static IDisposable SubscribePointer(TextArea textArea, Action<Point, bool> moved, Action left)
	{
		void MovedHandler(object sender, MouseEventArgs e) =>
			moved(
				e.GetPosition(textArea),
				e.LeftButton == MouseButtonState.Pressed
					|| e.RightButton == MouseButtonState.Pressed
					|| e.MiddleButton == MouseButtonState.Pressed
					|| e.XButton1 == MouseButtonState.Pressed
					|| e.XButton2 == MouseButtonState.Pressed
			);
		void LeftHandler(object sender, MouseEventArgs e) => left();

		var movedRoutedHandler = new MouseEventHandler(MovedHandler);

		textArea.AddHandler(UIElement.PreviewMouseMoveEvent, movedRoutedHandler, handledEventsToo: true);
		textArea.MouseLeave += LeftHandler;

		return new ActionSubscription(() =>
		{
			textArea.RemoveHandler(UIElement.PreviewMouseMoveEvent, movedRoutedHandler);
			textArea.MouseLeave -= LeftHandler;
		});
	}

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='SubscribePress']/*"/>
	internal static IDisposable SubscribePress(TextArea textArea, Action pressed, Action released)
	{
		void PressedHandler(object sender, MouseButtonEventArgs e) => pressed();
		void ReleasedHandler(object sender, MouseEventArgs e) => released();

		var pressedRoutedHandler = new MouseButtonEventHandler(PressedHandler);
		var releasedRoutedHandler = new MouseButtonEventHandler(ReleasedHandler);

		textArea.AddHandler(UIElement.PreviewMouseDownEvent, pressedRoutedHandler, handledEventsToo: true);
		textArea.AddHandler(UIElement.PreviewMouseUpEvent, releasedRoutedHandler, handledEventsToo: true);
		textArea.LostMouseCapture += ReleasedHandler;

		return new ActionSubscription(() =>
		{
			textArea.RemoveHandler(UIElement.PreviewMouseDownEvent, pressedRoutedHandler);
			textArea.RemoveHandler(UIElement.PreviewMouseUpEvent, releasedRoutedHandler);
			textArea.LostMouseCapture -= ReleasedHandler;
		});
	}

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='CreateQuickFixPanel']/*"/>
	internal static UIElement CreateQuickFixPanel(UIElement content) => new StackPanel { Children = { content } };

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='AddQuickFixLink']/*"/>
	internal static void AddQuickFixLink(UIElement panel, TextArea textArea, string label, Action invoked)
	{
		// A hyperlink takes the keyboard focus when it is pressed, and the popup closes when the text area loses the focus, so a focusable link would
		// close the popup before the button is released and the click would never arrive.
		var hyperlink = new Hyperlink(new Run(label)) { TextDecorations = TextDecorations.Underline, Focusable = false };

		// A hyperlink takes its color from the default style of the platform. A color that a host defines near the text area is not visible from the popup,
		// which is a window of its own, so it is read here; a host with no theme and no color leaves the key to the popup, which resolves it itself.
		if (textArea.TryFindResource(LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground) is Brush linkBrush)
			hyperlink.Foreground = linkBrush;
		else
			hyperlink.SetResourceReference(TextElement.ForegroundProperty, LanguageFeaturesResourceKeys.FeaturePopupChromeLinkForeground);

		hyperlink.Click += (_, _) => invoked();

		((StackPanel)panel).Children.Add(
			new TextBlock(hyperlink) { Margin = new Thickness(left: 0, top: 6, right: 0, bottom: 0), HorizontalAlignment = HorizontalAlignment.Left }
		);
	}
}
