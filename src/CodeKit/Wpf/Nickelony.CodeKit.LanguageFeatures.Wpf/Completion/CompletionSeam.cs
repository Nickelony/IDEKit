using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

/// <summary>
/// Gives the completion presenter its WPF calls: the text-input and completion-list subscriptions, the popup construction, and the width measurement.
/// </summary>
/// <remarks>
/// The completion presenter is shared binding source, and these are the spots where the engines disagree on names and shapes: WPF raises the preview
/// text-input stage and the previewed mouse-up, a completion popup draws its own frame, and an unshown popup lays out its content, so a list box
/// measures the items without a host. This type is the WPF half of that seam; the bindings declare the same members, so the shared presenter reads
/// one set of names.
/// </remarks>
internal static class CompletionSeam
{
	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SubscribeTunnelingTextInput']/*"/>
	internal static IDisposable SubscribeTunnelingTextInput(TextArea textArea, Action<TextCompositionEventArgs> handler)
	{
		void previewHandler(object _, TextCompositionEventArgs e) => handler(e);

		textArea.PreviewTextInput += previewHandler;

		return new ActionSubscription(() => textArea.PreviewTextInput -= previewHandler);
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SubscribeItemClick']/*"/>
	internal static IDisposable SubscribeItemClick(ListBox listBox, Action<ListBox, MouseButtonEventArgs> handler)
	{
		void clickHandler(object _, MouseButtonEventArgs e) => handler(listBox, e);

		listBox.PreviewMouseLeftButtonUp += clickHandler;

		return new ActionSubscription(() => listBox.PreviewMouseLeftButtonUp -= clickHandler);
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='FindClickedItem']/*"/>
	/// <remarks>
	/// <c>ItemsControl.ContainerFromElement</c> resolves the item container from any clicked element, including non-visual content
	/// such as a <c>Run</c> in an inline-based item template; walking the visual tree instead would fail because <c>VisualTreeHelper</c> rejects
	/// elements that are not visuals.
	/// </remarks>
	internal static object? FindClickedItem(ListBox listBox, MouseButtonEventArgs e)
	{
		if (e.Handled || e.OriginalSource is not DependencyObject source)
			return null;

		return (ItemsControl.ContainerFromElement(listBox, source) as ListBoxItem)?.DataContext;
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SetContentWidth']/*"/>
	/// <remarks>
	/// The width goes on the frame of the popup, which draws the border, so it includes the border.
	/// </remarks>
	internal static void SetContentWidth(CompletionPopup window, double width) => window.Frame.Width = width;

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='CreateWindow']/*"/>
	/// <remarks>
	/// The popup draws its own frame, so the theme and the height cap go on the frame, and the foreground goes there for the list to inherit.
	/// </remarks>
	internal static CompletionPopup CreateWindow(TextArea textArea, CompletionWindowTheme theme, double maxHeight)
	{
		var popup = new CompletionPopup(textArea);

		popup.Frame.BorderThickness = new Thickness(theme.BorderThickness);
		popup.Frame.Background = theme.Background;
		popup.Frame.BorderBrush = theme.BorderBrush;
		popup.Frame.MaxHeight = maxHeight;

		TextElement.SetForeground(popup.Frame, theme.Foreground);

		return popup;
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='MeasureRequiredWidth']/*"/>
	/// <remarks>
	/// The probe is an unattached list box that takes the template, the item template, the item container style, the font,
	/// the flow direction, the padding, the border and the scroll bar rules of the window's list box, and it shows the items without virtualization.
	/// The border thickness of the popup frame is added to the width of the probe.
	/// </remarks>
	internal static double MeasureRequiredWidth(CompletionPopup window, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight)
	{
		_ = textArea;

		ListBox listBox = window.CompletionList.ListBox;

		var probe = new ListBox
		{
			Template = listBox.Template,
			ItemTemplate = listBox.ItemTemplate,
			ItemTemplateSelector = listBox.ItemTemplateSelector,
			ItemContainerStyle = listBox.ItemContainerStyle,
			Padding = listBox.Padding,
			BorderThickness = listBox.BorderThickness,
			HorizontalContentAlignment = listBox.HorizontalContentAlignment,
			FontFamily = listBox.FontFamily,
			FontSize = listBox.FontSize,
			FontStyle = listBox.FontStyle,
			FontWeight = listBox.FontWeight,
			FontStretch = listBox.FontStretch,
			FlowDirection = listBox.FlowDirection,
		};

		ScrollViewer.SetVerticalScrollBarVisibility(probe, ScrollViewer.GetVerticalScrollBarVisibility(listBox));
		ScrollViewer.SetHorizontalScrollBarVisibility(probe, ScrollViewer.GetHorizontalScrollBarVisibility(listBox));
		ScrollViewer.SetCanContentScroll(probe, ScrollViewer.GetCanContentScroll(listBox));
		VirtualizingPanel.SetIsVirtualizing(probe, false);

		try
		{
			probe.ItemsSource = items;
			probe.Measure(new Size(double.PositiveInfinity, maxHeight));

			return probe.DesiredSize.Width + window.Frame.BorderThickness.Left + window.Frame.BorderThickness.Right;
		}
		finally
		{
			// The items outlive the probe, so the probe lets go of them before it is dropped.
			probe.ItemsSource = null;
		}
	}
}
