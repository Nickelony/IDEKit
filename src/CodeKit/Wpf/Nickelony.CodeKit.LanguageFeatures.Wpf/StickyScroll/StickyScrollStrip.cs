using System.Windows;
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
}
