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
/// when it turns unsaved or pinned. A tab with unsaved text shows the dot in the slot in every state, selected or
/// not and with the pointer anywhere on the tab, and the dot turns into the close button, or into the pin of a pinned
/// tab, only while the pointer is over the slot itself. A tab with no unsaved text shows the close button while the
/// pointer is over the tab or the tab is selected, and the pin of a pinned tab always. The pin unpins the tab when it is
/// clicked. Keyboard focus never changes the slot: the buttons take no focus. The part of the slot that does not show
/// stays in the tree, transparent and without a hit area, so that automation can still invoke the close button or the
/// pin of a tab that shows the dot. Every part of the slot reads the pointer and the selection of the one tab and the
/// pointer over the slot. The close button runs the close command of the library for the document, which the target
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

		pin.SetValue(FrameworkElement.StyleProperty, CreatePinStyle());
		pin.SetValue(ContentControl.ContentProperty, "\U0001F4CC");
		pin.SetValue(AutomationProperties.AutomationIdProperty, PinName);

		if (unpinLabel is not null)
		{
			pin.SetValue(FrameworkElement.ToolTipProperty, unpinLabel);
			pin.SetValue(AutomationProperties.NameProperty, unpinLabel);
		}

		pin.SetBinding(Control.ForegroundProperty, TabForeground());
		pin.AddHandler(ButtonBase.ClickEvent, new RoutedEventHandler((sender, _) => unpin((DependencyObject)sender)));

		// The close button runs the close command of the library for the document, which the closer of the presenter takes over.
		var close = new FrameworkElementFactory(typeof(Button), CloseName);

		close.SetValue(FrameworkElement.StyleProperty, CreateCloseStyle());
		close.SetValue(AutomationProperties.AutomationIdProperty, CloseName);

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
		dot.SetValue(FrameworkElement.StyleProperty, CreateDotStyle());

		// The slot has its size whichever of its parts shows, so no state of the tab changes the width of the header.
		var slot = new FrameworkElementFactory(typeof(Grid), SlotName);

		slot.SetValue(AutomationProperties.AutomationIdProperty, SlotName);
		slot.SetValue(FrameworkElement.WidthProperty, SlotSize);
		slot.SetValue(FrameworkElement.HeightProperty, SlotSize);
		slot.SetValue(FrameworkElement.MarginProperty, new Thickness(left: SlotGap, top: 0, right: 0, bottom: 0));
		slot.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		// The slot takes the pointer over its whole area, so the dot turns into the button while the pointer is over the slot and not over a part of it.
		slot.SetValue(Panel.BackgroundProperty, Brushes.Transparent);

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

		template.Triggers.Add(
			CreateTrigger(source: IsPreviewProperty, targetName: TitleName, target: TextBlock.FontStyleProperty, value: FontStyles.Italic)
		);

		template.Seal();

		return template;
	}

	// What the slot shows: the dot of a tab with unsaved text, until the pointer is over the slot, where the close button or the pin of a pinned tab takes its
	// place; with no unsaved text the close button while the pointer is over the tab or the tab is selected, and the pin of a pinned tab always. Keyboard focus
	// is no condition. The parts read the state in their own styles, because only a style can bind to the slot that holds them. A style holds the base values
	// and the triggers, so that the triggers win over them.
	private static Style CreateDotStyle()
	{
		var style = new Style(typeof(Ellipse));

		style.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));

		var trigger = new MultiDataTrigger();

		trigger.Conditions.Add(new Condition(Document(IsDirtyProperty), true));
		trigger.Conditions.Add(new Condition(SlotHover(), false));
		trigger.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Visible));
		style.Triggers.Add(trigger);

		return style;
	}

	// A button that does not show has no opacity and no hit area, but it keeps its visibility, so automation can still invoke it. The close button of a pinned
	// tab is collapsed, because it has no action to invoke.
	private static Style CreateCloseStyle()
	{
		Style style = CreateSlotButtonStyle(CreateCloseTemplate());

		style.Triggers.Add(CreateVisibilityTrigger(source: IsPinnedProperty, value: Visibility.Collapsed));
		style.Triggers.Add(CreateShowTrigger((Document(IsPinnedProperty), false), (SlotHover(), true)));

		foreach (DependencyProperty tabState in new[] { UIElement.IsMouseOverProperty, Selector.IsSelectedProperty })
			style.Triggers.Add(CreateShowTrigger((Document(IsPinnedProperty), false), (Document(IsDirtyProperty), false), (TabProperty(tabState), true)));

		return style;
	}

	// The pin of a tab that is not pinned is collapsed, because it has no action to invoke.
	private static Style CreatePinStyle()
	{
		Style style = CreateSlotButtonStyle(CreatePinTemplate());

		style.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed));
		style.Triggers.Add(CreateVisibilityTrigger(source: IsPinnedProperty, value: Visibility.Visible));
		style.Triggers.Add(CreateShowTrigger((Document(IsPinnedProperty), true), (Document(IsDirtyProperty), false)));
		style.Triggers.Add(CreateShowTrigger((Document(IsPinnedProperty), true), (SlotHover(), true)));

		return style;
	}

	// The button takes its opacity and its hit area while its conditions hold.
	private static MultiDataTrigger CreateShowTrigger(params (Binding Binding, bool Value)[] conditions)
	{
		var trigger = new MultiDataTrigger();

		foreach ((Binding binding, bool value) in conditions)
			trigger.Conditions.Add(new Condition(binding, value));

		trigger.Setters.Add(new Setter(UIElement.OpacityProperty, 1.0));
		trigger.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty, true));

		return trigger;
	}

	// A condition on a property of the document is a binding to the data of the header, one on the tab is a binding to the tab, and one on the slot reads the
	// slot, which is the nearest Grid above a part. The parts must stay direct children of the slot, and no Grid may come between them and it; a test holds
	// this.
	private static Binding Document(DependencyProperty property) => new() { Path = new PropertyPath(property) };

	private static Binding SlotHover()
	{
		return new Binding
		{
			RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Grid), ancestorLevel: 1),
			Path = new PropertyPath(UIElement.IsMouseOverProperty),
		};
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
		style.Setters.Add(new Setter(UIElement.OpacityProperty, 0.0));
		style.Setters.Add(new Setter(UIElement.IsHitTestVisibleProperty, false));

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

	// The visibility of a button of the slot while the document is pinned.
	private static DataTrigger CreateVisibilityTrigger(DependencyProperty source, Visibility value)
	{
		var trigger = new DataTrigger
		{
			Binding = new Binding { Path = new PropertyPath(source) },
			Value = true,
		};

		trigger.Setters.Add(new Setter(UIElement.VisibilityProperty, value));

		return trigger;
	}
}
