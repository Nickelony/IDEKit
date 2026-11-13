using System.Windows;
using System.Windows.Automation.Peers;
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

	private static void ApplyLabelLook(TextBlock label) =>
		label.SetResourceReference(TextBlock.PaddingProperty, LanguageFeaturesResourceKeys.BreadcrumbBarSegmentPadding);

	// A hidden element keeps its place in the layout, and it reports itself offscreen to assistive technology.
	private static void HideGap(TextBlock gap) => gap.Visibility = Visibility.Hidden;

	private static void ApplyMenuStyle(ContextMenu menu) =>
		menu.SetResourceReference(StyleProperty, LanguageFeaturesResourceKeys.BreadcrumbBarMenuStyle);

	private static void ApplySeparatorLook(TextBlock separator) =>
		separator.SetResourceReference(OpacityProperty, LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorOpacity);

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new BreadcrumbBarAutomationPeer(this);

	private sealed class BreadcrumbBarAutomationPeer(BreadcrumbBar owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(BreadcrumbBar);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
