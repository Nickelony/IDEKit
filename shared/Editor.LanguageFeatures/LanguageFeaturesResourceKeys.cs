#if AVALONIAEDIT
using ResourceKey = string;
#else
using System.Windows;
using ResourceKey = System.Windows.ComponentResourceKey;
#endif // AVALONIAEDIT

#if AVALONIAEDIT

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif // AVALONIAEDIT

/// <summary>The resource keys of the language-feature theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named exactly as its key string.
/// A theme file and the code both refer to a key through this class, so a host overrides one without spelling it.
/// </remarks>
public static class LanguageFeaturesResourceKeys
{
	/// <summary>The background of the frame around the content of a hover or signature-help popup.</summary>
	public static ResourceKey FeaturePopupChromeBackground { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeBackground));

	/// <summary>The color of the text in the frame of a hover or signature-help popup that the content does not color itself.</summary>
	public static ResourceKey FeaturePopupChromeForeground { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeForeground));

	/// <summary>The border brush of the frame of a hover or signature-help popup.</summary>
	public static ResourceKey FeaturePopupChromeBorderBrush { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeBorderBrush));

	/// <summary>The thickness of the border of the frame of a hover or signature-help popup.</summary>
	public static ResourceKey FeaturePopupChromeBorderThickness { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeBorderThickness));

	/// <summary>The corner radius of the frame of a hover or signature-help popup.</summary>
	public static ResourceKey FeaturePopupChromeCornerRadius { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeCornerRadius));

	/// <summary>The space between the border of the frame of a hover or signature-help popup and its content.</summary>
	public static ResourceKey FeaturePopupChromePadding { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromePadding));

	/// <summary>The widest the frame of a hover or signature-help popup grows before its content wraps, in device-independent pixels.</summary>
	public static ResourceKey FeaturePopupChromeMaxWidth { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeMaxWidth));

#if AVALONIAEDIT
	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.LanguageFeatures.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go back from Dark.</summary>
	public static Uri LightThemeUri { get; } = new("pack://application:,,,/Nickelony.CodeKit.LanguageFeatures.Wpf;component/Themes/Light.xaml");

	/// <summary>The address of the Dark theme dictionary, which a WPF host merges into its application resources for a dark look.</summary>
	public static Uri DarkThemeUri { get; } = new("pack://application:,,,/Nickelony.CodeKit.LanguageFeatures.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIAEDIT

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIAEDIT
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIAEDIT
	}
}
