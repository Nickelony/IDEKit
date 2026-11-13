using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;

public sealed partial class StickyScrollStrip : Control
{
	static StickyScrollStrip()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(StickyScrollStrip), new FrameworkPropertyMetadata(typeof(StickyScrollStrip)));
		FocusableProperty.OverrideMetadata(typeof(StickyScrollStrip), new FrameworkPropertyMetadata(false));
		VerticalAlignmentProperty.OverrideMetadata(typeof(StickyScrollStrip), new FrameworkPropertyMetadata(VerticalAlignment.Top));
	}

	/// <summary>Creates a strip that shows nothing.</summary>
	public StickyScrollStrip() => SetShown(false);

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();

		CountTemplate();
		AttachParts(GetTemplateChild(RowsHostPartName) as ContentPresenter);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new StickyScrollStripAutomationPeer(this);

	private sealed class StickyScrollStripAutomationPeer(StickyScrollStrip owner) : FrameworkElementAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(StickyScrollStrip);

		protected override string GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
