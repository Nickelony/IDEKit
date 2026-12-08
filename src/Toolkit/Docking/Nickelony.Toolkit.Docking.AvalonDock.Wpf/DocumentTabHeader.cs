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
/// when it turns unsaved or pinned. While the pointer is over the tab or the tab is selected, the slot shows the close
/// button, or the pin of a pinned tab in its place, which unpins the tab when it is clicked. Otherwise it shows the dot
/// of a tab with unsaved text, and otherwise the pin of a pinned tab. Every part of the slot reads the pointer and the
/// selection of the one tab. The close button runs the close command of the library for the document, which the target
/// disables for a pinned document by giving it a <c>CanClose</c> of <see langword="false"/>, and which keeps the middle
/// click from closing the tab. The icon is the <c>IconSource</c> of the document, which the target sets from the icon
/// hook.
/// </remarks>
internal static class DocumentTabHeader
{
	internal const string PinName = "Pin";
	internal const string CloseName = "Close";
	internal const string IconName = "Icon";
	internal const string SlotName = "Slot";
	internal const string DotName = "Dot";
	internal const string TitleName = "Title";

	internal const double SlotSize = 16;

	private const double IconSize = 16;
	private const double DotSize = 8;
	private const double SlotGap = 6;
	private const double ChromeCornerRadius = 3;

	private const string ChromeName = "Chrome";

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
	internal static DataTemplate CreateHeaderTemplate(Action<DependencyObject> unpin, string? unpinLabel, string? closeLabel)
	{
		var pin = new FrameworkElementFactory(typeof(Button), PinName);

		pin.SetValue(FrameworkElement.StyleProperty, CreateSlotButtonStyle(CreatePinTemplate()));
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

		// The close button runs the close command of the library for the document, which the closer of the presenter takes over.
		var close = new FrameworkElementFactory(typeof(Button), CloseName);

		close.SetValue(FrameworkElement.StyleProperty, CreateSlotButtonStyle(CreateCloseTemplate()));
		close.SetValue(AutomationProperties.AutomationIdProperty, CloseName);
		close.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);

		if (closeLabel is not null)
		{
			close.SetValue(FrameworkElement.ToolTipProperty, closeLabel);
			close.SetValue(AutomationProperties.NameProperty, closeLabel);
		}

		close.SetBinding(Control.ForegroundProperty, TabForeground());

		close.SetBinding(
			ButtonBase.CommandProperty,

			new Binding
			{
				RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(LayoutDocumentTabItem), ancestorLevel: 1),
				Path = new PropertyPath("LayoutItem.CloseCommand"),
			}
		);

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
		slot.AppendChild(close);
		slot.AppendChild(pin);

		var panel = new FrameworkElementFactory(typeof(StackPanel));

		panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

		// The title takes the color that the tab template gives its tab, whatever color the theme of the library gives the item of the header.
		panel.SetBinding(TextElement.ForegroundProperty, TabForeground());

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

	// What the slot shows, in this order: the close button, or the pin of a pinned tab, while the pointer is over the tab or the tab is selected;
	// otherwise the dot of a tab with unsaved text; otherwise the pin of a pinned tab. Every condition reads the one tab, so the slot is never empty.
	private static void AddSlotTriggers(DataTemplate template)
	{
		template.Triggers.Add(
			CreateSlotTrigger(DotName, (IsDirtyProperty, true), (UIElement.IsMouseOverProperty, false), (Selector.IsSelectedProperty, false))
		);

		template.Triggers.Add(CreateSlotTrigger(CloseName, (IsPinnedProperty, false), (UIElement.IsMouseOverProperty, true)));
		template.Triggers.Add(CreateSlotTrigger(CloseName, (IsPinnedProperty, false), (Selector.IsSelectedProperty, true)));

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

	private static Binding TabForeground() => TabProperty(Control.ForegroundProperty);

	private static Binding TabProperty(DependencyProperty property)
	{
		return new Binding
		{
			RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), ancestorLevel: 1),
			Path = new PropertyPath(property),
		};
	}

	// The style of a button of the slot is its own: it overrides the default style, so a style that a host or a theme gives every button adds no size, frame or
	// highlight.
	private static Style CreateSlotButtonStyle(ControlTemplate template)
	{
		var style = new Style(typeof(Button));

		style.Setters.Add(new Setter(FrameworkElement.OverridesDefaultStyleProperty, true));
		style.Setters.Add(new Setter(Control.TemplateProperty, template));
		style.Setters.Add(new Setter(UIElement.FocusableProperty, false));
		style.Setters.Add(new Setter(FrameworkElement.CursorProperty, Cursors.Hand));
		style.Setters.Add(new Setter(FrameworkElement.WidthProperty, SlotSize));
		style.Setters.Add(new Setter(FrameworkElement.HeightProperty, SlotSize));
		style.Setters.Add(new Setter(Control.FontSizeProperty, 11.0));

		return style;
	}

	// The template of the pin draws its glyph over the rounded area that a button of the slot takes its hover and pressed backgrounds from.
	private static ControlTemplate CreatePinTemplate()
	{
		var presenter = new FrameworkElementFactory(typeof(ContentPresenter));

		presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
		presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		return CreateSlotButtonTemplate(presenter);
	}

	// The template of the close button draws the geometry of the key, stroked in the color of the title, over the same rounded area.
	private static ControlTemplate CreateCloseTemplate()
	{
		var glyph = new FrameworkElementFactory(typeof(Path));

		glyph.SetResourceReference(Path.DataProperty, EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabCloseGeometry);

		glyph.SetValue(Shape.StrokeProperty, new TemplateBindingExtension(Control.ForegroundProperty));
		glyph.SetValue(Shape.StrokeThicknessProperty, 1.0);
		glyph.SetValue(Shape.StretchProperty, Stretch.None);
		glyph.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Left);
		glyph.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Top);

		return CreateSlotButtonTemplate(glyph);
	}

	// The area is transparent, so it takes the click, and takes the hover and the pressed background of the keys, which a host maps.
	private static ControlTemplate CreateSlotButtonTemplate(FrameworkElementFactory glyph)
	{
		var chrome = new FrameworkElementFactory(typeof(Border), ChromeName);

		chrome.SetValue(Border.CornerRadiusProperty, new CornerRadius(ChromeCornerRadius));
		chrome.SetValue(Border.BackgroundProperty, Brushes.Transparent);

		chrome.AppendChild(glyph);

		var template = new ControlTemplate(typeof(Button)) { VisualTree = chrome };

		template.Triggers.Add(CreateChromeTrigger(UIElement.IsMouseOverProperty, EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabCloseBackgroundHover));
		template.Triggers.Add(CreateChromeTrigger(ButtonBase.IsPressedProperty, EditorAvalonDockResourceKeys.EditorAvalonDockPresenterTabCloseBackgroundPressed));

		return template;
	}

	private static Trigger CreateChromeTrigger(DependencyProperty property, ComponentResourceKey background)
	{
		var trigger = new Trigger { Property = property, Value = true };

		trigger.Setters.Add(new Setter(Border.BackgroundProperty, new DynamicResourceExtension(background), ChromeName));

		return trigger;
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
