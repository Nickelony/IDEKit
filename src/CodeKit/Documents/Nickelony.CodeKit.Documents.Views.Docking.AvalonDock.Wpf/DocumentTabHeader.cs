using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Media;
using AvalonDock.Layout;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf;

/// <summary>
/// Carries what the header of a tab shows beyond its title, as attached properties of the document of AvalonDock,
/// and builds the header template that reads them.
/// </summary>
/// <remarks>
/// AvalonDock has no pinned, preview or unsaved state of a document, so the target sets these properties from the tab
/// of the layout and the header template shows a pin in front of the title of a pinned tab, the title of a preview
/// tab in italics, and a marker behind the title of a tab with unsaved text.
/// </remarks>
internal static class DocumentTabHeader
{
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

	internal static readonly DependencyProperty IsModifiedProperty = DependencyProperty.RegisterAttached(
		name: "IsModified",
		propertyType: typeof(bool),
		ownerType: typeof(DocumentTabHeader),
		defaultMetadata: new PropertyMetadata(false)
	);

	internal static void Set(LayoutDocument document, bool isPinned, bool isPreview, bool isModified)
	{
		document.SetValue(IsPinnedProperty, isPinned);
		document.SetValue(IsPreviewProperty, isPreview);
		document.SetValue(IsModifiedProperty, isModified);
	}

	// A template made in code, because the properties are internal and a binding in markup resolves an attached property through a public type.
	internal static DataTemplate CreateHeaderTemplate()
	{
		var pin = new FrameworkElementFactory(typeof(TextBlock), "Pin");

		pin.SetValue(TextBlock.TextProperty, "\U0001F4CC ");
		pin.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
		pin.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		var title = new FrameworkElementFactory(typeof(TextBlock), "Title");

		title.SetBinding(TextBlock.TextProperty, new Binding(nameof(LayoutDocument.Title)));

		title.SetValue(TextBlock.TextTrimmingProperty, TextTrimming.CharacterEllipsis);
		title.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		var marker = new FrameworkElementFactory(typeof(TextBlock), "Marker");

		marker.SetValue(TextBlock.TextProperty, " ●");
		marker.SetValue(UIElement.VisibilityProperty, Visibility.Collapsed);
		marker.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);

		var panel = new FrameworkElementFactory(typeof(StackPanel));

		panel.SetValue(StackPanel.OrientationProperty, Orientation.Horizontal);

		// The title takes the color that the tab template gives its tab, whatever color the theme of the library gives the item of the header.
		panel.SetBinding(
			TextElement.ForegroundProperty,

			new Binding
			{
				RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(TabItem), ancestorLevel: 1),
				Path = new PropertyPath(Control.ForegroundProperty),
			}
		);

		panel.AppendChild(pin);
		panel.AppendChild(title);
		panel.AppendChild(marker);

		var template = new DataTemplate { VisualTree = panel };

		template.Triggers.Add(
			CreateTrigger(source: IsPinnedProperty, targetName: "Pin", target: UIElement.VisibilityProperty, value: Visibility.Visible)
		);

		template.Triggers.Add(
			CreateTrigger(source: IsModifiedProperty, targetName: "Marker", target: UIElement.VisibilityProperty, value: Visibility.Visible)
		);

		template.Triggers.Add(
			CreateTrigger(source: IsPreviewProperty, targetName: "Title", target: TextBlock.FontStyleProperty, value: FontStyles.Italic)
		);

		template.Seal();

		return template;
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
