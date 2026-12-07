using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using AvalonDock.Layout;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf;

/// <summary>
/// Carries what the header of a tab shows beyond its title, as attached properties of the document of AvalonDock,
/// and builds the header template that reads them.
/// </summary>
/// <remarks>
/// AvalonDock has no pinned, preview or unsaved state of a document. The target sets these properties from the tab
/// of the layout, and the header template shows the icon of the tab before the title, the title of a preview
/// tab in italics, a marker behind the title of a tab with unsaved text, and, behind both, the pin of a pinned tab,
/// which stands in place of the close button and unpins the tab when it is clicked. The target gives a pinned
/// document a <c>CanClose</c> of <see langword="false"/>, which hides the close button of the library and keeps
/// its middle click from closing the tab. The icon is the <c>IconSource</c> of the document, which the target sets
/// from the icon hook.
/// </remarks>
internal static class DocumentTabHeader
{
	internal const string PinName = "Pin";
	internal const string IconName = "Icon";

	private const double IconSize = 16;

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
	// The pin is a button without the chrome of one, so the click does not start the drag of the tab, and it takes no focus from the editor.
	internal static DataTemplate CreateHeaderTemplate(Action<DependencyObject> unpin)
	{
		var pin = new FrameworkElementFactory(typeof(Button), PinName);

		pin.SetValue(ContentControl.ContentProperty, "\U0001F4CC");
		pin.SetValue(Control.TemplateProperty, CreatePinTemplate());
		pin.SetValue(UIElement.FocusableProperty, false);
		pin.SetValue(FrameworkElement.CursorProperty, Cursors.Hand);
		pin.SetValue(FrameworkElement.MarginProperty, new Thickness(left: 4, top: 0, right: 0, bottom: 0));
		pin.SetValue(AutomationProperties.AutomationIdProperty, PinName);
		pin.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
		pin.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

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

		var title = new FrameworkElementFactory(typeof(TextBlock), "Title");

		title.SetBinding(TextBlock.TextProperty, new Binding(nameof(LayoutDocument.Title)));

		title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
		title.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		var marker = new FrameworkElementFactory(typeof(TextBlock), "Marker");

		marker.SetValue(TextBlock.TextProperty, " \u25CF");
		marker.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
		marker.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		var panel = new FrameworkElementFactory(typeof(StackPanel));

		panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

		// The title takes the color that the tab template gives its tab, whatever color the theme of the library gives the item of the header.
		panel.SetBinding(TextElement.ForegroundProperty, TabForeground());

		panel.AppendChild(icon);
		panel.AppendChild(title);
		panel.AppendChild(marker);
		panel.AppendChild(pin);

		var template = new DataTemplate { VisualTree = panel };

		// A tab with no icon gives up the room of the icon, so a host that answers none loses nothing.
		var noIcon = new DataTrigger { Binding = new Binding(nameof(LayoutDocument.IconSource)), Value = null };

		noIcon.Setters.Add(new Setter(UIElement.VisibilityProperty, Visibility.Collapsed, IconName));
		template.Triggers.Add(noIcon);

		template.Triggers.Add(
			CreateTrigger(source: IsPinnedProperty, targetName: PinName, target: UIElement.VisibilityProperty, value: Visibility.Visible)
		);

		template.Triggers.Add(
			CreateTrigger(source: IsDirtyProperty, targetName: "Marker", target: UIElement.VisibilityProperty, value: Visibility.Visible)
		);

		template.Triggers.Add(
			CreateTrigger(source: IsPreviewProperty, targetName: "Title", target: TextBlock.FontStyleProperty, value: FontStyles.Italic)
		);

		template.Seal();

		return template;
	}

	private static Binding TabForeground()
	{
		return new Binding
		{
			RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), ancestorLevel: 1),
			Path = new PropertyPath(Control.ForegroundProperty),
		};
	}

	// The template of the pin draws only its glyph, so a theme that styles buttons adds no frame or highlight around it.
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
