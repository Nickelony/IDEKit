using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Media;
using Nickelony.Toolkit.Theming.Avalonia;
using ShapePath = Avalonia.Controls.Shapes.Path;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;

public sealed partial class BreadcrumbBar : TemplatedControl
{
	static BreadcrumbBar() => FocusableProperty.OverrideDefaultValue<BreadcrumbBar>(false);

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		CountTemplate();
		AttachParts(e.NameScope.Find<ContentPresenter>(SegmentsHostPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, LanguageFeaturesResourceKeys.ThemeUri);
	}

	// A style that selects the type would restyle every button and menu of the host, so the segments and the list of their siblings take a style
	// class that the theme selects. The theme of a button sets its foreground, so the segment follows the foreground of the bar by a binding.
	private void ApplySegmentStyle(Button button)
	{
		button.Classes.Add(LanguageFeaturesResourceKeys.BreadcrumbBarSegmentStyleClass);
		button.Bind(ForegroundProperty, this.GetObservable(ForegroundProperty));
	}

	private static void ApplyLabelLook(TextBlock label) =>
		label.Bind(TextBlock.PaddingProperty, label.GetResourceObservable(LanguageFeaturesResourceKeys.BreadcrumbBarSegmentPadding));

	// An invisible element of Avalonia is collapsed, so the gap is transparent instead, takes no pointer and is raw for assistive technology.
	private static void HideGap(TextBlock gap)
	{
		gap.Opacity = 0.0;
		gap.IsHitTestVisible = false;

		AutomationProperties.SetAccessibilityView(gap, AccessibilityView.Raw);
	}

	private static void ApplyMenuStyle(ContextMenu menu) => menu.Classes.Add(LanguageFeaturesResourceKeys.BreadcrumbBarMenuStyleClass);

	// The chevron strokes the geometry of its key in the foreground of the bar, which a shape does not inherit, so it follows the bar by a binding.
	private void ApplySeparatorLook(ShapePath separator)
	{
		separator.Stretch = Stretch.None;
		separator.StrokeLineCap = PenLineCap.Round;
		separator.StrokeJoin = PenLineJoin.Round;

		separator.Bind(ShapePath.DataProperty, separator.GetResourceObservable(LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorGeometry));
		separator.Bind(Visual.OpacityProperty, separator.GetResourceObservable(LanguageFeaturesResourceKeys.BreadcrumbBarSeparatorOpacity));
		separator.Bind(Shape.StrokeProperty, this.GetObservable(ForegroundProperty));
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new BreadcrumbBarAutomationPeer(this);

	private sealed class BreadcrumbBarAutomationPeer(BreadcrumbBar owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(BreadcrumbBar);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
