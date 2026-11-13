using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Layout;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;

public sealed partial class StickyScrollStrip : TemplatedControl
{
	static StickyScrollStrip()
	{
		FocusableProperty.OverrideDefaultValue<StickyScrollStrip>(false);
		VerticalAlignmentProperty.OverrideDefaultValue<StickyScrollStrip>(VerticalAlignment.Top);
	}

	/// <summary>Creates a strip that shows nothing.</summary>
	public StickyScrollStrip()
	{
		// A text line is rarely a whole number of pixels high, and a layout pass that rounds each row up to the next pixel would make the strip cover
		// more than the lines its rows stand for, so the line below the last row, which a click on a header scrolls into place, would be cut.
		UseLayoutRounding = false;
		SetShown(false);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);

		CountTemplate();
		AttachParts(e.NameScope.Find<ContentPresenter>(RowsHostPartName));
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, LanguageFeaturesResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new StickyScrollStripAutomationPeer(this);

	private sealed class StickyScrollStripAutomationPeer(StickyScrollStrip owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.Group;

		protected override string GetClassNameCore() => nameof(StickyScrollStrip);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationName;
	}
}
