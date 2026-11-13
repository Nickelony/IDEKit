#if AVALONIAEDIT
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using ResourceKey = string;
#else
using System.Windows;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;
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

	/// <summary>The background of the frame of the completion window.</summary>
	public static ResourceKey CompletionPresenterWindowBackground { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterWindowBackground));

	/// <summary>The color of the text in the completion window that an item does not color itself.</summary>
	public static ResourceKey CompletionPresenterWindowForeground { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterWindowForeground));

	/// <summary>The border brush of the frame of the completion window.</summary>
	public static ResourceKey CompletionPresenterWindowBorderBrush { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterWindowBorderBrush));

	/// <summary>The thickness of the border of the frame of the completion window.</summary>
	public static ResourceKey CompletionPresenterWindowBorderThickness { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterWindowBorderThickness));

	/// <summary>The background of the code-action menu.</summary>
	public static ResourceKey CodeActionPresenterMenuBackground { get; } = Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuBackground));

	/// <summary>The color of the text in the code-action menu that an item does not color itself.</summary>
	public static ResourceKey CodeActionPresenterMenuForeground { get; } = Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuForeground));

	/// <summary>The border brush of the code-action menu.</summary>
	public static ResourceKey CodeActionPresenterMenuBorderBrush { get; } = Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuBorderBrush));

	/// <summary>The background of the breadcrumb bar.</summary>
	public static ResourceKey BreadcrumbBarBackground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarBackground));

	/// <summary>The color of the segments and the separators of the breadcrumb bar.</summary>
	public static ResourceKey BreadcrumbBarForeground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarForeground));

	/// <summary>The background of a segment of the breadcrumb bar while the pointer is over it.</summary>
	public static ResourceKey BreadcrumbBarSegmentBackgroundHover { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentBackgroundHover));

	/// <summary>The background of a segment of the breadcrumb bar while it is pressed.</summary>
	public static ResourceKey BreadcrumbBarSegmentBackgroundPressed { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentBackgroundPressed));

	/// <summary>The background of the list of the sibling symbols of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuBackground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuBackground));

	/// <summary>The color of the text in the list of the sibling symbols of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuForeground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuForeground));

	/// <summary>The border brush of the list of the sibling symbols of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuBorderBrush { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuBorderBrush));

	/// <summary>The space between the edge of the breadcrumb bar and its segments.</summary>
	public static ResourceKey BreadcrumbBarPadding { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarPadding));

	/// <summary>The space between the edge of a segment of the breadcrumb bar and its text.</summary>
	public static ResourceKey BreadcrumbBarSegmentPadding { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentPadding));

	/// <summary>The opacity of the separator between two segments of the breadcrumb bar, between 0 and 1.</summary>
	public static ResourceKey BreadcrumbBarSeparatorOpacity { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSeparatorOpacity));

	/// <summary>The background behind the rows of the sticky-scroll strip, which is opaque so the text under it does not show through.</summary>
	public static ResourceKey StickyScrollStripBackground { get; } = Create(typeof(StickyScrollStrip), nameof(StickyScrollStripBackground));

	/// <summary>The color of the text of the rows of the sticky-scroll strip.</summary>
	public static ResourceKey StickyScrollStripForeground { get; } = Create(typeof(StickyScrollStrip), nameof(StickyScrollStripForeground));

#if AVALONIAEDIT
	/// <summary>
	/// The style class that the presenter adds to the completion list of a window, which the theme selects to give the list the keys of the window.
	/// </summary>
	public static string CompletionPresenterWindowStyleClass { get; } = "nickelony-completion-window";

	/// <summary>
	/// The style class that the presenter adds to a code-action menu, which the theme selects to give the menu the keys of the menu.
	/// </summary>
	public static string CodeActionPresenterMenuStyleClass { get; } = "nickelony-code-action-menu";

	/// <summary>The style class that the breadcrumb bar adds to each segment, which the theme selects to flatten the button.</summary>
	public static string BreadcrumbBarSegmentStyleClass { get; } = "nickelony-breadcrumb-segment";

	/// <summary>The style class that the breadcrumb bar adds to the list of the sibling symbols of a segment.</summary>
	public static string BreadcrumbBarMenuStyleClass { get; } = "nickelony-breadcrumb-menu";

	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.LanguageFeatures.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>The background of the tooltip that shows the documentation of the selected completion item.</summary>
	public static ResourceKey CompletionPresenterTooltipBackground { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipBackground));

	/// <summary>The color of the text in the completion tooltip that its content does not color itself.</summary>
	public static ResourceKey CompletionPresenterTooltipForeground { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipForeground));

	/// <summary>The border brush of the completion tooltip.</summary>
	public static ResourceKey CompletionPresenterTooltipBorderBrush { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipBorderBrush));

	/// <summary>The thickness of the border of the completion tooltip.</summary>
	public static ResourceKey CompletionPresenterTooltipBorderThickness { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipBorderThickness));

	/// <summary>The space between the border of the completion tooltip and its content.</summary>
	public static ResourceKey CompletionPresenterTooltipPadding { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipPadding));

	/// <summary>
	/// The style of the frame of the completion window, which the presenter applies to the frame with <c>SetResourceReference</c> because a style
	/// of this assembly never reaches an engine type.
	/// </summary>
	public static ResourceKey CompletionPresenterWindowStyle { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterWindowStyle));

	/// <summary>The style of the code-action menu, which the presenter applies to the menu with <c>SetResourceReference</c>.</summary>
	public static ResourceKey CodeActionPresenterMenuStyle { get; } = Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuStyle));

	/// <summary>The style of a segment of the breadcrumb bar, which the bar applies to the segment with <c>SetResourceReference</c>.</summary>
	public static ResourceKey BreadcrumbBarSegmentStyle { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentStyle));

	/// <summary>The style of the list of the sibling symbols of a segment, which the bar applies like the style of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuStyle { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuStyle));

	/// <summary>The style of the completion tooltip, which the presenter applies like the style of the window.</summary>
	public static ResourceKey CompletionPresenterTooltipStyle { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipStyle));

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
