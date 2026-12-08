using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using AvalonDock.Controls;
using AvalonDock.Layout;

using Condition = System.Windows.Condition;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Carries what the header of a tab shows beyond its title, as attached properties of the document of AvalonDock, and
/// builds the header template that reads them.
/// </summary>
/// <remarks>
/// AvalonDock has no pinned, preview or unsaved state of a document. The target sets these properties from the tab of
/// the layout, and the header template shows the icon of the tab before the title and the title of a preview tab in
/// italics. A slot of 16 by 16 device-independent pixels ends the header in every state, so the tab keeps its width
/// when it turns unsaved or pinned. The slot shows the close button of the library while the pointer is over the tab or
/// the tab is selected, and the pin of a pinned tab in its place, which unpins the tab when it is clicked. Otherwise it
/// shows the dot of a tab with unsaved text, and otherwise the pin of a pinned tab. The target gives a pinned document
/// a <c>CanClose</c> of <see langword="false"/>, which hides the close button of the library and keeps its middle click
/// from closing the tab. The icon is the <c>IconSource</c> of the document, which the target sets from the icon hook.
/// </remarks>
internal static class DocumentTabHeader
{
	internal const string PinName = "Pin";
	internal const string IconName = "Icon";
	internal const string SlotName = "Slot";
	internal const string DotName = "Dot";
	internal const string TitleName = "Title";

	// The name of the close button in the template of the tab item of the library, which every theme of the library keeps.
	internal const string CloseButtonName = "DocumentCloseButton";

	internal const double SlotSize = 16;

	private const double IconSize = 16;
	private const double DotSize = 8;
	private const double SlotGap = 6;

	internal static readonly DependencyProperty IsPinnedProperty = DependencyProperty.RegisterAttached(
		name: "IsPinned",
		propertyType: typeof(bool),
		ownerType: typeof(DocumentTabHeader),
		defaultMetadata: new PropertyMetadata(false)
	);

	internal static readonly DependencyProperty IsPreviewProperty = DependencyProperty.RegisterAttached(
		name: "IsPreview",
		propertyType: typeof(bool),
		ownerType: typeof(DocumentTabHeader),
		defaultMetadata: new PropertyMetadata(false)
	);

	internal static readonly DependencyProperty IsDirtyProperty = DependencyProperty.RegisterAttached(
		name: "IsDirty",
		propertyType: typeof(bool),
		ownerType: typeof(DocumentTabHeader),
		defaultMetadata: new PropertyMetadata(false)
	);

	internal static void SetPinned(LayoutDocument document, bool isPinned) => document.SetValue(IsPinnedProperty, isPinned);

	internal static void Set(LayoutDocument document, bool isPreview, bool isDirty)
	{
		document.SetValue(IsPreviewProperty, isPreview);
		document.SetValue(IsDirtyProperty, isDirty);
	}

	// A template made in code, because the properties are internal and a binding in markup resolves an attached property through a public type.
	// The pin is a button, so its press is handled there and never reaches the tab item, which would activate the tab and arm its drag. It takes no focus
	// from the editor. Its style is explicit, so the implicit button style of the host and of the theme never reaches it.
	internal static DataTemplate CreateHeaderTemplate(Action<DependencyObject> unpin, string? unpinLabel)
	{
		var pin = new FrameworkElementFactory(typeof(Button), PinName);

		pin.SetValue(FrameworkElement.StyleProperty, CreatePinStyle());
		pin.SetValue(ContentControl.ContentProperty, "\U0001F4CC");
		pin.SetValue(AutomationProperties.AutomationIdProperty, PinName);
		pin.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

		if (unpinLabel is not null)
		{
			pin.SetValue(FrameworkElement.ToolTipProperty, unpinLabel);
			pin.SetValue(AutomationProperties.NameProperty, unpinLabel);
		}

		pin.SetBinding(Control.ForegroundProperty, TabForeground());
		pin.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) => unpin((DependencyObject)sender)));

		var icon = new FrameworkElementFactory(typeof(Image), IconName);

		icon.SetBinding(Image.SourceProperty, new Binding(nameof(LayoutDocument.IconSource)));

		icon.SetValue(AutomationProperties.AutomationIdProperty, IconName);
		icon.SetValue(FrameworkElement.WidthProperty, IconSize);
		icon.SetValue(FrameworkElement.HeightProperty, IconSize);
		icon.SetValue(FrameworkElement.MarginProperty, new Thickness(left: 0, top: 0, right: 4, bottom: 0));
		icon.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		icon.SetValue(Image.StretchProperty, Stretch.Uniform);
		icon.SetValue(UIElement.SnapsToDevicePixelsProperty, true);
		icon.SetValue(FrameworkElement.UseLayoutRoundingProperty, true);
		icon.SetValue(RenderOptions.BitmapScalingModeProperty, BitmapScalingMode.HighQuality);

		var title = new FrameworkElementFactory(typeof(TextBlock), TitleName);

		title.SetBinding(TextBlock.TextProperty, new Binding(nameof(LayoutDocument.Title)));

		title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
		title.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		// The dot of a tab with unsaved text is drawn, so it has the same size and place in every font.
		var dot = new FrameworkElementFactory(typeof(Ellipse), DotName);

		dot.SetBinding(Shape.FillProperty, TabForeground());

		dot.SetValue(AutomationProperties.AutomationIdProperty, DotName);
		dot.SetValue(FrameworkElement.WidthProperty, DotSize);
		dot.SetValue(FrameworkElement.HeightProperty, DotSize);
		dot.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		dot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
		dot.SetValue(UIElement.IsHitTestVisibleProperty, false);
		dot.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

		// The slot has its size whichever of its parts shows, so no state of the tab changes the width of the header.
		var slot = new FrameworkElementFactory(typeof(Grid), SlotName);

		slot.SetValue(AutomationProperties.AutomationIdProperty, SlotName);
		slot.SetValue(FrameworkElement.WidthProperty, SlotSize);
		slot.SetValue(FrameworkElement.HeightProperty, SlotSize);
		slot.SetValue(FrameworkElement.MarginProperty, new Thickness(left: SlotGap, top: 0, right: 0, bottom: 0));
		slot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		slot.AppendChild(dot);
		slot.AppendChild(pin);

		var panel = new FrameworkElementFactory(typeof(StackPanel));

		panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

		// The title takes the color that the tab template gives its tab, whatever color the theme of the library gives the item of the header.
		panel.SetBinding(TextElement.ForegroundProperty, TabForeground());

		// The close button belongs to the template of the tab item of the library, so it moves onto the slot once the header stands in that template.
		panel.AddHandler(FrameworkElement.LoadedEvent, new RoutedEventHandler(HandleHeaderLoaded));

		panel.AppendChild(icon);
		panel.AppendChild(title);
		panel.AppendChild(slot);

		var template = new DataTemplate { VisualTree = panel };

		// A tab with no icon gives up the room of the icon, so a host that answers none loses nothing.
		var noIcon = new DataTrigger { Binding = new Binding(nameof(LayoutDocument.IconSource)), Value = null };

		noIcon.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, IconName));
		template.Triggers.Add(noIcon);

		AddSlotTriggers(template);

		template.Triggers.Add(
			CreateTrigger(source: IsPreviewProperty, targetName: TitleName, target: TextBlock.FontStyleProperty, value: FontStyles.Italic)
		);

		template.Seal();

		return template;
	}

	// What the slot shows, in this order: the close button of the library, or the pin of a pinned tab, while the pointer is over the tab or the tab is
	// selected; otherwise the dot of a tab with unsaved text; otherwise the pin of a pinned tab. The close button is the library's own and shows by the
	// triggers of its template under the same two conditions, so the dot never shows under it.
	private static void AddSlotTriggers(DataTemplate template)
	{
		template.Triggers.Add(
			CreateSlotTrigger(DotName, (IsDirtyProperty, true), (UIElement.IsMouseOverProperty, false), (Selector.IsSelectedProperty, false))
		);

		template.Triggers.Add(CreateSlotTrigger(PinName, (IsPinnedProperty, true), (IsDirtyProperty, false)));
		template.Triggers.Add(CreateSlotTrigger(PinName, (IsPinnedProperty, true), (UIElement.IsMouseOverProperty, true)));
		template.Triggers.Add(CreateSlotTrigger(PinName, (IsPinnedProperty, true), (Selector.IsSelectedProperty, true)));
	}

	// A condition on a property of the document is a binding to the data of the header, and a condition on IsMouseOver or IsSelected is a binding to the tab.
	private static MultiDataTrigger CreateSlotTrigger(string targetName, params (DependencyProperty Property, bool Value)[] conditions)
	{
		var trigger = new MultiDataTrigger();

		foreach ((DependencyProperty property, bool value) in conditions)
		{
			var binding = property == UIElement.IsMouseOverProperty || property == Selector.IsSelectedProperty
				? TabProperty(property)
				: new Binding { Path = new PropertyPath(property) };

			trigger.Conditions.Add(new Condition(binding, value));
		}

		trigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible, targetName));

		return trigger;
	}

	private static void HandleHeaderLoaded(object sender, RoutedEventArgs e)
	{
		var header = (FrameworkElement)sender;

		if (FindTabItem(header) is not { } item || item.Template?.FindName(CloseButtonName, item) is not Button button)
			return;

		// A theme that lays the button out in a container of another kind keeps the button where the theme puts it.
		if (VisualTreeHelper.GetParent(button) is not Grid grid)
			return;

		// The button takes the size of the slot and stands on it, at the right edge of the header, so it adds no width and no height of its own to
		// the tab, whether the theme shows it, hides it or collapses it. A theme that pads the header leaves a gap between the header and the edge
		// of the column, which the margin of the button keeps.
		button.SetValue(Grid.ColumnProperty, 0);
		button.SetValue(FrameworkElement.WidthProperty, SlotSize);
		button.SetValue(FrameworkElement.HeightProperty, SlotSize);
		button.SetValue(FrameworkElement.MarginProperty, new Thickness(left: 0, top: 0, right: RightGapOf(header, grid), bottom: 0));
		button.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Right);
		button.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
	}

	// The room between the right edge of the header and the right edge of the first column of the grid, which the other columns of the last layout do
	// not count: the button leaves them for the first column, so they are about to be empty.
	private static double RightGapOf(FrameworkElement header, Grid grid)
	{
		if (header.ActualWidth <= 0 || grid.ActualWidth <= 0)
			return 0;

		double firstColumnWidth = grid.ActualWidth - grid.ColumnDefinitions.Skip(1).Sum(static definition => definition.ActualWidth);

		return Math.Max(0, firstColumnWidth - header.TranslatePoint(new Point(header.ActualWidth, 0), grid).X);
	}

	private static LayoutDocumentTabItem? FindTabItem(DependencyObject start)
	{
		for (DependencyObject? current = start; current is not null; current = VisualTreeHelper.GetParent(current))
		{
			if (current is LayoutDocumentTabItem item)
				return item;
		}

		return null;
	}

	private static Binding TabForeground() => TabProperty(Control.ForegroundProperty);

	private static Binding TabProperty(DependencyProperty property)
	{
		return new Binding
		{
			RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), ancestorLevel: 1),
			Path = new PropertyPath(property),
		};
	}

	// The style of the pin is its own: it overrides the default style, so a style that a host or a theme gives every button adds no size, frame or highlight.
	private static Style CreatePinStyle()
	{
		var style = new Style(typeof(Button));

		style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
		style.Setters.Add(new Setter(Control.TemplateProperty, CreatePinTemplate()));
		style.Setters.Add(new Setter(UIElement.FocusableProperty, false));
		style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
		style.Setters.Add(new Setter(FrameworkElement.WidthProperty, SlotSize));
		style.Setters.Add(new Setter(FrameworkElement.HeightProperty, SlotSize));
		style.Setters.Add(new Setter(Control.FontSizeProperty, 11.0));

		return style;
	}

	// The template of the pin draws only its glyph.
	private static ControlTemplate CreatePinTemplate()
	{
		var presenter = new FrameworkElementFactory(typeof(ContentPresenter));

		presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		return new ControlTemplate(typeof(Button)) { VisualTree = presenter };
	}

	private static DataTrigger CreateTrigger(DependencyProperty source, string targetName, DependencyProperty target, object value)
	{
		var trigger = new DataTrigger
		{
			Binding = new Binding { Path = new PropertyPath(source) },
			Value = true,
		};

		trigger.Setters.Add(new Setter(target, value, targetName));

		return trigger;
	}
}
