using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Templates;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using AvaloniaEdit.CodeCompletion;
using AvaloniaEdit.Editing;
using Nickelony.Toolkit.AsyncCoordination.Callbacks;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;

/// <summary>
/// Gives the completion presenter its Avalonia calls: the text-input and completion-list subscriptions, the window construction,
/// and the width measurement.
/// </summary>
/// <remarks>
/// <para>
/// These are the spots where the engines disagree on names and shapes: Avalonia raises the routed text-input and pointer-released events, and a list
/// box lays out its items only while it is attached to a visual root.
/// </para>
/// <para>
/// A completion window is a <c>Popup</c> hosted inside the editor's window, so a click in the list cannot activate a separate top-level window
/// and take focus from the editor; the completion list installs its own pointer-accept handling.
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
	/// The items control exposes no container-from-element helper, so the item container is resolved by walking the visual
	/// tree from the clicked element, which also covers non-visual content such as a <c>Run</c> in an inline-based item template. Only a left-button
	/// release counts.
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
	/// The completion window is a popup that draws no chrome of its own, so the width is applied to its completion list.
	/// </remarks>
	internal static void SetContentWidth(CompletionWindow window, double width) => window.CompletionList.Width = width;

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='CreateWindow']/*"/>
	/// <remarks>
	/// The window is a popup that draws no chrome of its own; the visible frame and the height cap belong to its completion list, so the style class
	/// of the theme and the cap go there. The list also takes an item template that spans the row across the list, so the content of an item can sit
	/// at the right edge.
	/// </remarks>
	internal static CompletionWindow CreateWindow(TextArea textArea, double maxHeight)
	{
		var window = new CompletionWindow(textArea);

		CompletionList completionList = window.CompletionList;

		completionList.Classes.Add(LanguageFeaturesResourceKeys.CompletionPresenterWindowStyleClass);
		completionList.MaxHeight = maxHeight;

		// An item is announced by its label, which is the text of the data of the item, not by the type of the data.
		AutomationProperties.SetName(completionList.ListBox, CompletionWindowPresenter.ListAutomationName);

		completionList.ListBox.ContainerPrepared += static (sender, e) =>
		{
			if (sender is ListBox listBox && e.Index >= 0 && e.Index < listBox.ItemCount && listBox.Items[e.Index] is ICompletionData item)
				AutomationProperties.SetName(e.Container, item.Text);
		};

		// The template of the list lays an item out in a horizontal stack, which gives the content its natural width. The row spans the list
		// instead, so the description of an item sits at the right edge.
		completionList.ListBox.ItemTemplate = new FuncDataTemplate<ICompletionData>(build: static (_, _) => CreateRow());

		return window;
	}

	// The image column keeps its width whether or not an item has an image, so the labels of a list line up.
	private static Grid CreateRow()
	{
		var image = new Image { Width = 16, Height = 16, Margin = new Thickness(left: 0, top: 0, right: 2, bottom: 0) };
		var content = new ContentControl { HorizontalContentAlignment = HorizontalAlignment.Stretch };

		image.Bind(Image.SourceProperty, new Binding(nameof(ICompletionData.Image)));
		content.Bind(ContentControl.ContentProperty, new Binding(nameof(ICompletionData.Content)));

		var row = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };

		Grid.SetColumn(content, 1);

		row.Children.Add(image);
		row.Children.Add(content);

		return row;
	}

	/// <include file="../../../../../shared/docs/CompletionSeam.xml" path="doc/members/member[@name='MeasureRequiredWidth']/*"/>
	/// <remarks>
	/// <para>
	/// The probe is a completion list box that takes the item template, the item container theme, the font, the flow direction,
	/// the padding and the border of the window's list box and shows the items in a stack panel without virtualization. A list box realizes
	/// its item containers and applies their styles only while it is attached to a visual root, and the popup of an unshown window is not attached,
	/// so the probe sits in the overlay layer of the text area's visual root for the duration of the measurement.
	/// </para>
	/// <para>
	/// A text area outside a visual tree has no overlay layer, and the measurement reports 0, so the caller's minimum width applies.
	/// </para>
	/// </remarks>
	internal static double MeasureRequiredWidth(CompletionWindow window, TextArea textArea, IReadOnlyList<ICompletionData> items, double maxHeight)
	{
		var overlayLayer = OverlayLayer.GetOverlayLayer(textArea);

		if (overlayLayer is null)
			return 0.0;

		CompletionListBox listBox = window.CompletionList.ListBox;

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
