using System.Windows;
using System.Windows.Controls;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

public sealed partial class FeaturePopupChrome : ContentControl
{
	/// <summary>Identifies the <see cref="CornerRadius"/> dependency property, which is the one of <see cref="Border"/>.</summary>
	public static readonly DependencyProperty CornerRadiusProperty = Border.CornerRadiusProperty.AddOwner(typeof(FeaturePopupChrome));

	static FeaturePopupChrome()
	{
		DefaultStyleKeyProperty.OverrideMetadata(typeof(FeaturePopupChrome), new FrameworkPropertyMetadata(typeof(FeaturePopupChrome)));
		FocusableProperty.OverrideMetadata(typeof(FeaturePopupChrome), new FrameworkPropertyMetadata(false));
	}

	/// <summary>
	/// The corner radius of the frame, which the default theme reads from <see cref="LanguageFeaturesResourceKeys.FeaturePopupChromeCornerRadius"/>.
	/// </summary>
	public CornerRadius CornerRadius
	{
		get => (CornerRadius)GetValue(CornerRadiusProperty);
		set => SetValue(CornerRadiusProperty, value);
	}

	/// <inheritdoc/>
	public override void OnApplyTemplate()
	{
		base.OnApplyTemplate();
		CountTemplate();
	}
}
