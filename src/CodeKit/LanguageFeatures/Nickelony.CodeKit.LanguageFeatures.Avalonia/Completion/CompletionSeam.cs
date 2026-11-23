using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

/// <summary>
/// Gives the completion presenter its Avalonia calls: the text-input and completion-list subscriptions,
/// the popup construction, and the width measurement.
/// </summary>
/// <remarks>
/// <para>
/// These are the spots where the engines disagree on names and shapes: Avalonia raises the routed text-input
/// and pointer-released events, and a list box lays out its items only while it is attached to a visual root.
/// </para>
/// <para>
/// The completion popup is a <c>Popup</c> that refuses the keyboard focus, so a click in the list leaves the focus
/// in the editor; the completion list installs its own pointer-accept handling.
/// </para>
/// </remarks>
internal static class CompletionSeam
{
	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SubscribeTunnelingTextInput']/*"/>
	internal static IDisposable SubscribeTunnelingTextInput(TextArea textArea, Action<TextInputEventArgs> handler)
	{
		void TunnelHandler(object? _, TextInputEventArgs e) => handler(e);

		// The text area handles the bubbling pass of the event itself and marks it handled, so an instance handler
		// on that pass never sees typed text; the tunnel pass runs before it and before TextEntering.
		textArea.AddHandler(InputElement.TextInputEvent, TunnelHandler, RoutingStrategies.Tunnel);

		return new ActionSubscription(() => textArea.RemoveHandler(InputElement.TextInputEvent, TunnelHandler));
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SubscribeItemClick']/*"/>
	internal static IDisposable SubscribeItemClick(ListBox listBox, Action<ListBox, PointerReleasedEventArgs> handler)
	{
		void ClickHandler(object? _, PointerReleasedEventArgs e) => handler(listBox, e);

		// Subscribe on the tunnel stage so a class handler that marks the bubbling release handled cannot skip
		// the explicit click-selection.
		listBox.AddHandler(InputElement.PointerReleasedEvent, ClickHandler, RoutingStrategies.Tunnel);

		return new ActionSubscription(() => listBox.RemoveHandler(InputElement.PointerReleasedEvent, ClickHandler));
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='FindClickedItem']/*"/>
	/// <remarks>
	/// The items control exposes no container-from-element helper, so the item container is resolved
	/// by walking the visual tree from the clicked element, which also covers non-visual content such as a <c>Run</c>
	/// in an inline-based item template. Only a left-button release counts.
	/// </remarks>
	internal static object? FindClickedItem(ListBox listBox, PointerReleasedEventArgs e)
	{
		if (e.Handled || e.InitialPressMouseButton != MouseButton.Left)
			return null;

		if (e.Source is not Visual source)
			return null;

		ListBoxItem? listBoxItem = source.GetSelfAndVisualAncestors().OfType<ListBoxItem>().FirstOrDefault();

		return listBoxItem is null ? null : listBox.ItemFromContainer(listBoxItem);
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='SetContentWidth']/*"/>
	/// <remarks>
	/// The completion popup is a popup that draws no chrome of its own, so the width is applied to its completion list.
	/// </remarks>
	internal static void SetContentWidth(CompletionPopup popup, double width) => popup.CompletionList.Width = width;

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='RefreshItems']/*"/>
	/// <remarks>
	/// The collection of the completion list is a plain list that reports no change, and the list
	/// box counts its items when it receives the collection, so it reads the new items only when it is given
	/// the collection again. Without it, the keys that move the selection work from a stale count.
	/// </remarks>
	internal static void RefreshItems(CompletionPopup popup)
	{
		CompletionListBox listBox = popup.CompletionList.ListBox;

		listBox.ItemsSource = null;
		listBox.ItemsSource = popup.CompletionList.CompletionData;
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='ApplyPendingSelection']/*"/>
	/// <remarks>
	/// A list that filters applies the index of its best match in a job that it posts at the loaded priority,
	/// and it has put the items that match into its list box already. So the first of them stands for the best match
	/// until that job runs. Running the queued jobs here would run other work inside a key handler, which can close
	/// or refresh the popup before the key reaches it.
	/// </remarks>
	internal static void ApplyPendingSelection(CompletionPopup popup)
	{
		CompletionListBox listBox = popup.CompletionList.ListBox;

		if (listBox.SelectedItem is not null || listBox.Items.Count == 0 || listBox.Items[0] is not ICompletionData first)
			return;

		listBox.SelectedItem = first;
		popup.CompletionList.ScrollIntoView(first);
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='CreatePopup']/*"/>
	/// <remarks>
	/// The popup draws its frame on its completion list, so the height cap goes there; the style class of the theme,
	/// the item template and the automation names are the popup's own.
	/// </remarks>
	internal static CompletionPopup CreatePopup(TextArea textArea, double maxHeight)
	{
		var popup = new CompletionPopup(textArea);

		popup.CompletionList.MaxHeight = maxHeight;

		return popup;
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='MeasureRequiredWidth']/*"/>
	/// <remarks>
	/// <para>
	/// The probe is a completion list box that takes the item template, the item container theme, the font,
	/// the flow direction, the padding and the border of the popup's list box and shows the items
	/// in a stack panel without virtualization. A list box realizes its item containers and applies their styles
	/// only while it is attached to a visual root, and the popup of an unshown popup is not attached, so the probe sits
	/// in the overlay layer of the text area's visual root for the duration of the measurement.
	/// </para>
	/// <para>
	/// A text area outside a visual tree has no overlay layer, and the measurement reports 0, so the caller's minimum
	/// width applies.
	/// </para>
	/// </remarks>
	internal static double MeasureRequiredWidth(CompletionPopup popup, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight)
	{
		var overlayLayer = OverlayLayer.GetOverlayLayer(textArea);

		if (overlayLayer is null)
			return 0.0;

		CompletionListBox listBox = popup.CompletionList.ListBox;

		var probe = new CompletionListBox
		{
			ItemsPanel = new FuncTemplate<Panel?>(static () => new StackPanel()),
			ItemTemplate = listBox.ItemTemplate,
			ItemContainerTheme = listBox.ItemContainerTheme,
			Padding = listBox.Padding,
			BorderThickness = listBox.BorderThickness,
			FontFamily = listBox.FontFamily,
			FontSize = listBox.FontSize,
			FontStyle = listBox.FontStyle,
			FontWeight = listBox.FontWeight,
			FontStretch = listBox.FontStretch,
			FlowDirection = listBox.FlowDirection,
		};

		overlayLayer.Children.Add(probe);

		try
		{
			probe.ItemsSource = items;
			probe.Measure(new Size(double.PositiveInfinity, maxHeight));

			return probe.DesiredSize.Width;
		}
		finally
		{
			// The items outlive the probe, so the probe lets go of them before it leaves the overlay layer.
			probe.ItemsSource = null;
			overlayLayer.Children.Remove(probe);
		}
	}
}
