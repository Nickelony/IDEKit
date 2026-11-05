using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using ICSharpCode.AvalonEdit.CodeCompletion;
using ICSharpCode.AvalonEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;

/// <summary>
/// Gives the completion presenter its WPF calls: the text-input and completion-list subscriptions, the window activation policy,
/// and the width measurement.
/// </summary>
/// <remarks>
/// The completion presenter is shared binding source, and these are the spots where the engines disagree on names and shapes: WPF raises the preview
/// text-input stage and the previewed mouse-up, a completion window is a separate top-level window that a Win32 hook keeps from activating,
/// and an unshown window lays out its content, so a list box measures the items without a host. This type is the WPF half of that seam;
/// the bindings declare the same members, so the shared presenter reads one set of names.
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
	internal static void SetContentWidth(CompletionWindow window, double width) => window.Width = width;

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='CreateWindow']/*"/>
	/// <remarks>
	/// The window is a separate top-level window that draws its own frame, so the theme and the height cap go on the window.
	/// </remarks>
	internal static CompletionWindow CreateWindow(TextArea textArea, CompletionWindowTheme theme, double maxHeight)
	{
		return new(textArea)
		{
			ResizeMode = ResizeMode.NoResize,
			BorderThickness = new Thickness(theme.BorderThickness),
			Background = theme.Background,
			Foreground = theme.Foreground,
			BorderBrush = theme.BorderBrush,
			MaxHeight = maxHeight,
		};
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='EnsureNonActivatable']/*"/>
	/// <remarks>
	/// Installs the Win32 activation hook; see <see cref="CompletionWindowInterop"/>.
	/// </remarks>
	internal static void EnsureNonActivatable(CompletionWindow window) => CompletionWindowInterop.EnsureNonActivatable(window);

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='MeasureRequiredWidth']/*"/>
	/// <remarks>
	/// The probe is an unattached list box that takes the template, the item template, the item container style, the font,
	/// the flow direction, the padding, the border and the scroll bar rules of the window's list box, and it shows the items without virtualization.
	/// The window's own border thickness is added to the width of the probe.
	/// </remarks>
	internal static double MeasureRequiredWidth(CompletionWindow window, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight)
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

			return probe.DesiredSize.Width + window.BorderThickness.Left + window.BorderThickness.Right;
		}
		finally
		{
			// The items outlive the probe, so the probe lets go of them before it is dropped.
			probe.ItemsSource = null;
		}
	}
}
