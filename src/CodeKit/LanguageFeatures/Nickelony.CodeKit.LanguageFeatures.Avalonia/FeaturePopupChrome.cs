using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

public sealed partial class FeaturePopupChrome : TemplatedControl
{
	/// <summary>
	/// Identifies the <see cref="Content"/> styled property, which is the one of <see cref="ContentControl"/>.
	/// </summary>
	public static readonly StyledProperty<object?> ContentProperty = ContentControl.ContentProperty.AddOwner<FeaturePopupChrome>();

	static FeaturePopupChrome() => FocusableProperty.OverrideDefaultValue<FeaturePopupChrome>(false);

	/// <summary>The content that the frame surrounds, which the presenters set when they show a popup.</summary>
	public object? Content
	{
		get => GetValue(ContentProperty);
		set => SetValue(ContentProperty, value);
	}

	/// <inheritdoc/>
	protected override void OnApplyTemplate(TemplateAppliedEventArgs e)
	{
		base.OnApplyTemplate(e);
		CountTemplate();
	}

	/// <inheritdoc/>
	protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
	{
		base.OnAttachedToVisualTree(e);
		MissingTemplateReporter.ReportIfMissing(this, LanguageFeaturesResourceKeys.ThemeUri);
	}

	/// <inheritdoc/>
	protected override AutomationPeer OnCreateAutomationPeer() => new FeaturePopupChromeAutomationPeer(this);

	// A popup is announced like a tooltip, whose name is the text it shows, unless the host names it.
	private sealed class FeaturePopupChromeAutomationPeer(FeaturePopupChrome owner) : ControlAutomationPeer(owner)
	{
		protected override AutomationControlType GetAutomationControlTypeCore() => AutomationControlType.ToolTip;

		protected override string GetClassNameCore() => nameof(FeaturePopupChrome);

		protected override string? GetNameCore() => base.GetNameCore() is { Length: > 0 } name ? name : AutomationText.Of(owner.Content);
	}
}
