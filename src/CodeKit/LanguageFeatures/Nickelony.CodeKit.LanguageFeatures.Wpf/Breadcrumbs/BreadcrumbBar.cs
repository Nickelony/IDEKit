using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;
using System.Windows.Shapes;
using ShapePath = System.Windows.Shapes.Path;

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

	// The chevron strokes the geometry of its key in the foreground of the bar, which a shape does not inherit, so it follows the bar by a binding.
	private void ApplySeparatorLook(ShapePath separator)
	{
		separator.Stretch = Stretch.None;
		separator.SnapsToDevicePixels = true;
		separator.StrokeStartLineCap = PenLineCap.Round;
		separator.StrokeEndLineCap = PenLineCap.Round;
		separator.StrokeLineJoin = PenLineJoin.Round;

		separator.SetResourceReference(ShapePath.DataProperty, LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorGeometry);
		separator.SetResourceReference(OpacityProperty, LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorOpacity);
		separator.SetBinding(Shape.StrokeProperty, new Binding(nameof(Foreground)) { Source = this });
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new BreadcrumbBarAutomationPeer(this);

	private sealed class BreadcrumbBarAutomationPeer(BreadcrumbBar owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(BreadcrumbBar);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
