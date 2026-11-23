using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

/// <summary>
/// Gives the completion presenter its WPF calls: the text-input and completion-list subscriptions,
/// the popup construction, and the width measurement.
/// </summary>
/// <remarks>
/// These are the spots where the engines disagree on names and shapes. WPF raises the preview text-input
/// stage and the previewed mouse-up, a completion popup draws its own frame, and an unshown popup lays out its content,
/// so a list box measures the items without a host.
/// </remarks>
internal static class CompletionSeam
{
	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SubscribeTunnelingTextInput']/*"/>
	internal static IDisposable SubscribeTunnelingTextInput(TextArea textArea, Action<TextCompositionEventArgs> handler)
	{
		void PreviewHandler(object _, TextCompositionEventArgs e) => handler(e);

		textArea.PreviewTextInput += PreviewHandler;

		return new ActionSubscription(() => textArea.PreviewTextInput -= PreviewHandler);
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SubscribeItemClick']/*"/>
	internal static IDisposable SubscribeItemClick(ListBox listBox, Action<ListBox, MouseButtonEventArgs> handler)
	{
		void ClickHandler(object _, MouseButtonEventArgs e) => handler(listBox, e);

		listBox.PreviewMouseLeftButtonUp += ClickHandler;

		return new ActionSubscription(() => listBox.PreviewMouseLeftButtonUp -= ClickHandler);
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='FindClickedItem']/*"/>
	/// <remarks>
	/// <c>ItemsControl.ContainerFromElement</c> resolves the item container from any clicked element,
	/// including non-visual content such as a <c>Run</c> in an inline-based item template; walking the visual tree
	/// instead would fail because <c>VisualTreeHelper</c> rejects elements that are not visuals.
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
	internal static void SetContentWidth(CompletionPopup popup, double width) => popup.Frame.Width = width;

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='RefreshItems']/*"/>
	/// <remarks>
	/// The collection of the completion list is observable, so the list box reads the new items
	/// by itself and there is nothing to do.
	/// </remarks>
	internal static void RefreshItems(CompletionPopup popup) => _ = popup;

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='ApplyPendingSelection']/*"/>
	/// <remarks>
	/// The list selects its best match at once, so there is nothing to do.
	/// </remarks>
	internal static void ApplyPendingSelection(CompletionPopup popup, string query) => _ = (popup, query);

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='CreatePopup']/*"/>
	/// <remarks>
	/// The popup draws its own frame and styles it by key when it is created, so the height cap is the one value
	/// that goes on the frame here.
	/// </remarks>
	internal static CompletionPopup CreatePopup(TextArea textArea, double maxHeight)
	{
		var popup = new CompletionPopup(textArea);

		popup.Frame.MaxHeight = maxHeight;

		return popup;
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='MeasureRequiredWidth']/*"/>
	/// <remarks>
	/// The probe is an unattached list box that takes the template, the item template,
	/// the item container style, the font, the flow direction, the padding, the border and the scroll bar rules
	/// of the popup's list box, and it shows the items without virtualization. The border thickness of the popup frame
	/// is added to the width of the probe.
	/// </remarks>
	internal static double MeasureRequiredWidth(CompletionPopup popup, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight)
	{
		_ = textArea;

		ListBox listBox = popup.CompletionList.ListBox;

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

			return probe.DesiredSize.Width + popup.Frame.BorderThickness.Left + popup.Frame.BorderThickness.Right;
		}
		finally
		{
			// The items outlive the probe, so the probe lets go of them before it is dropped.
			probe.ItemsSource = null;
		}
	}
}
