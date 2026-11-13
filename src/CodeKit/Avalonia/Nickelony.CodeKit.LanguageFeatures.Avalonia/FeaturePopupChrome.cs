using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Nickelony.Toolkit.Theming.Avalonia;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

public sealed partial class FeaturePopupChrome : TemplatedControl
{
	/// <summary>Identifies the <see cref="Content"/> styled property, which is the one of <see cref="ContentControl"/>.</summary>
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
}
