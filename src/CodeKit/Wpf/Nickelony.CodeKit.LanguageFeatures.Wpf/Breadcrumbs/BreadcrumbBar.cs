using System.Windows;
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;

public sealed partial class BreadcrumbBar : Control
{
	static BreadcrumbBar()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(BreadcrumbBar), new FrameworkPropertyMetadata(typeof(BreadcrumbBar)));
		FocusableProperty.OverrideMetadata(typeof(BreadcrumbBar), new FrameworkPropertyMetadata(false));
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		CountTemplate();
		AttachParts(GetTemplateChild(SegmentsHostPartName) as ContentPresenter);
	}

	// A style of this assembly never reaches a platform type by itself, so a segment and the list of its siblings take their styles by key.
	private static void ApplySegmentStyle(Button button) =>
		button.SetResourceReference(StyleProperty, LanguageFeaturesResourceKeys.BreadcrumbBarSegmentStyle);

	private static void ApplyMenuStyle(ContextMenu menu) =>
		menu.SetResourceReference(StyleProperty, LanguageFeaturesResourceKeys.BreadcrumbBarMenuStyle);

	private static void ApplySeparatorLook(TextBlock separator) =>
		separator.SetResourceReference(OpacityProperty, LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorOpacity);
}
