using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;

/// <summary>
/// Gives the hover presenter and its pointer source their WPF calls: the pointer subscriptions on a text area and the quick-fix row.
/// </summary>
/// <remarks>
/// <para>
/// The pointer source is shared binding source, and the pointer events are the spot where the engines disagree on names: WPF raises the previewed
/// mouse move and the mouse leave.
/// </para>
/// <para>
/// The link of the quick-fix row is a hyperlink in a text block, which WPF announces as a hyperlink and invokes without code of its own.
/// </para>
/// </remarks>
internal static class HoverSeam
{
	// The optional key of the color of a link row, which no theme file defines yet, so the row takes the text color of the frame unless a host defines it.
	private static readonly ComponentResourceKey s_linkForegroundKey = new(typeof(FeaturePopupChrome), "FeaturePopupChromeLinkForeground");

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='SubscribePointer']/*"/>
	internal static IDisposable SubscribePointer(TextArea textArea, Action<Point> moved, Action left)
	{
		void MovedHandler(object sender, MouseEventArgs e) => moved(e.GetPosition(textArea));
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

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='CreateQuickFixPanel']/*"/>
	internal static UIElement CreateQuickFixPanel(UIElement content) => new StackPanel { Children = { content } };

	/// <include file="../../../../../shared/docs/HoverSeam.xml" path="doc/members/member[@name='AddQuickFixLink']/*"/>
	internal static void AddQuickFixLink(UIElement panel, TextArea textArea, string label, Action invoked)
	{
		var hyperlink = new Hyperlink(new Run(label)) { TextDecorations = TextDecorations.Underline };

		// A hyperlink takes its color from the default style of the platform. A color the host defines near the text area is not visible from the popup,
		// which is a window of its own, so it is read here; otherwise the text color of the frame is set by key, which follows the theme variant.
		if (textArea.TryFindResource(s_linkForegroundKey) is Brush linkBrush)
			hyperlink.Foreground = linkBrush;
		else
			hyperlink.SetResourceReference(TextElement.ForegroundProperty, LanguageFeaturesResourceKeys.FeaturePopupChromeForeground);

		hyperlink.Click += (_, _) => invoked();

		((StackPanel)panel).Children.Add(new TextBlock(hyperlink) { Margin = new Thickness(left: 0, top: 6, right: 0, bottom: 0), HorizontalAlignment = HorizontalAlignment.Left });
	}
}
