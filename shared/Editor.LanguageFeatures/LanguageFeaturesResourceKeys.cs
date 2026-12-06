#if AVALONIA
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.StickyScroll;
using ResourceKey = string;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia;

#else
using System.Windows;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Breadcrumbs;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeActions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.CodeLenses;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentColors;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentHighlights;
using Nickelony.CodeKit.LanguageFeatures.Wpf.DocumentLinks;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlayHints;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineCompletions;
using Nickelony.CodeKit.LanguageFeatures.Wpf.InlineValues;
using Nickelony.CodeKit.LanguageFeatures.Wpf.StickyScroll;
using ResourceKey = System.Windows.ComponentResourceKey;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf;

#endif // AVALONIA

/// <summary>The resource keys of the language-feature theme, and the addresses of the theme files.</summary>
/// <remarks>
/// A key is typed <c>ComponentResourceKey</c> in WPF and <see cref="string"/> in Avalonia, and each property is named
/// exactly as its key string. A theme file and the code both refer to a key through this class, so a host overrides
/// one without spelling it.
/// </remarks>
public static class LanguageFeaturesResourceKeys
{
	/// <summary>The background of the frame around the content of a hover or signature-help popup.</summary>
	public static ResourceKey FeaturePopupChromeBackground { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeBackground));

	/// <summary>
	/// The color of the text in the frame of a hover or signature-help popup that the content does not color itself.
	/// </summary>
	public static ResourceKey FeaturePopupChromeForeground { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeForeground));

	/// <summary>
	/// The color of a link row in the frame of a hover or signature-help popup, such as the row that opens
	/// the quick fixes.
	/// </summary>
	public static ResourceKey FeaturePopupChromeLinkForeground { get; } =
		Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeLinkForeground));

	/// <summary>The border brush of the frame of a hover or signature-help popup.</summary>
	public static ResourceKey FeaturePopupChromeBorderBrush { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeBorderBrush));

	/// <summary>
	/// The thickness of the border of the frame of a hover or signature-help popup, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey FeaturePopupChromeBorderThickness { get; } =
		Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeBorderThickness));

	/// <summary>The corner radius of the frame of a hover or signature-help popup, as a <c>CornerRadius</c>.</summary>
	public static ResourceKey FeaturePopupChromeCornerRadius { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeCornerRadius));

	/// <summary>
	/// The space between the border of the frame of a hover or signature-help popup and its content,
	/// as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey FeaturePopupChromePadding { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromePadding));

	/// <summary>
	/// The widest the frame of a hover or signature-help popup grows before its content wraps, as a <c>double</c>
	/// in device-independent pixels.
	/// </summary>
	public static ResourceKey FeaturePopupChromeMaxWidth { get; } = Create(typeof(FeaturePopupChrome), nameof(FeaturePopupChromeMaxWidth));

	/// <summary>The background of the frame of the completion popup.</summary>
	public static ResourceKey CompletionPresenterPopupBackground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterPopupBackground));

	/// <summary>The color of the text in the completion popup that an item does not color itself.</summary>
	public static ResourceKey CompletionPresenterPopupForeground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterPopupForeground));

	/// <summary>The border brush of the frame of the completion popup.</summary>
	public static ResourceKey CompletionPresenterPopupBorderBrush { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterPopupBorderBrush));

	/// <summary>The thickness of the border of the frame of the completion popup, as a <c>Thickness</c>.</summary>
	public static ResourceKey CompletionPresenterPopupBorderThickness { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterPopupBorderThickness));

	/// <summary>
	/// The background of the row of the completion list under the pointer, which a selected row does not take. In WPF it
	/// is transparent by default, so a row shows the hover of the platform theme alone. In Avalonia the theme gives it no
	/// value, so the hover of the platform theme shows until a host defines the key, which the popup reads when it opens,
	/// when its theme variant changes and when its resources change; the key then wins over that hover.
	/// </summary>
	public static ResourceKey CompletionPresenterRowBackgroundHover { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterRowBackgroundHover));

	/// <summary>The background of the tooltip that shows the documentation of the selected completion item.</summary>
	public static ResourceKey CompletionPresenterTooltipBackground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipBackground));

	/// <summary>The color of the text in the completion tooltip that its content does not color itself.</summary>
	public static ResourceKey CompletionPresenterTooltipForeground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipForeground));

	/// <summary>The brush that paints the border of the completion tooltip.</summary>
	public static ResourceKey CompletionPresenterTooltipBorderBrush { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipBorderBrush));

	/// <summary>The color of the text of a link in the rendered Markdown documentation of the completion tooltip.</summary>
	public static ResourceKey CompletionPresenterTooltipLinkForeground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipLinkForeground));

	/// <summary>
	/// The brush that paints the lines of the rendered Markdown documentation of the completion tooltip: the bar of
	/// a quote, the border of a table and of code, and a thematic break.
	/// </summary>
	public static ResourceKey CompletionPresenterTooltipMarkdownBorderBrush { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipMarkdownBorderBrush));

	/// <summary>The background of the code in the rendered Markdown documentation of the completion tooltip.</summary>
	public static ResourceKey CompletionPresenterTooltipCodeBackground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipCodeBackground));

	/// <summary>The color of the secondary text in the rendered Markdown documentation of the completion tooltip.</summary>
	public static ResourceKey CompletionPresenterTooltipMutedForeground { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipMutedForeground));

	/// <summary>The thickness of the border of the completion tooltip, as a <c>Thickness</c>.</summary>
	public static ResourceKey CompletionPresenterTooltipBorderThickness { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipBorderThickness));

	/// <summary>
	/// The space between the border of the completion tooltip and its content, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey CompletionPresenterTooltipPadding { get; } =
		Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipPadding));

	/// <summary>The brush that paints the background of the code-action menu.</summary>
	public static ResourceKey CodeActionPresenterMenuBackground { get; } =
		Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuBackground));

	/// <summary>The color of the text in the code-action menu that an item does not color itself.</summary>
	public static ResourceKey CodeActionPresenterMenuForeground { get; } =
		Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuForeground));

	/// <summary>The brush that paints the border of the code-action menu.</summary>
	public static ResourceKey CodeActionPresenterMenuBorderBrush { get; } =
		Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuBorderBrush));

	/// <summary>The brush that paints the background of the breadcrumb bar.</summary>
	public static ResourceKey BreadcrumbBarBackground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarBackground));

	/// <summary>The color of the segments and the separators of the breadcrumb bar.</summary>
	public static ResourceKey BreadcrumbBarForeground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarForeground));

	/// <summary>The background of a segment of the breadcrumb bar while the pointer is over it.</summary>
	public static ResourceKey BreadcrumbBarSegmentBackgroundHover { get; } =
		Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentBackgroundHover));

	/// <summary>The background of a segment of the breadcrumb bar while it is pressed.</summary>
	public static ResourceKey BreadcrumbBarSegmentBackgroundPressed { get; } =
		Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentBackgroundPressed));

	/// <summary>The background of the list of the sibling symbols of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuBackground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuBackground));

	/// <summary>The color of the text in the list of the sibling symbols of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuForeground { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuForeground));

	/// <summary>The border brush of the list of the sibling symbols of a segment.</summary>
	public static ResourceKey BreadcrumbBarMenuBorderBrush { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuBorderBrush));

	/// <summary>The space between the edge of the breadcrumb bar and its segments, as a <c>Thickness</c>.</summary>
	public static ResourceKey BreadcrumbBarPadding { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarPadding));

	/// <summary>
	/// The space between the edge of a segment of the breadcrumb bar and its text, as a <c>Thickness</c>.
	/// </summary>
	public static ResourceKey BreadcrumbBarSegmentPadding { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentPadding));

	/// <summary>
	/// The opacity of the separator between two segments of the breadcrumb bar, as a <c>double</c> between 0 and 1.
	/// </summary>
	public static ResourceKey BreadcrumbBarSeparatorOpacity { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSeparatorOpacity));

	/// <summary>
	/// The chevron between two segments of the breadcrumb bar, as a <c>Geometry</c> in a box of 8 by 16 that the bar strokes in its foreground.
	/// </summary>
	public static ResourceKey BreadcrumbBarSeparatorGeometry { get; } =
		Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSeparatorGeometry));

	/// <summary>
	/// The height of the breadcrumb bar, as a <c>double</c>, which the bar keeps whatever its font, its icons and its path are.
	/// </summary>
	public static ResourceKey BreadcrumbBarHeight { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarHeight));

	/// <summary>
	/// The background behind the rows of the sticky-scroll strip, which is opaque so the text
	/// under it does not show through.
	/// </summary>
	public static ResourceKey StickyScrollStripBackground { get; } = Create(typeof(StickyScrollStrip), nameof(StickyScrollStripBackground));

	/// <summary>The color of the text of the rows of the sticky-scroll strip.</summary>
	public static ResourceKey StickyScrollStripForeground { get; } = Create(typeof(StickyScrollStrip), nameof(StickyScrollStripForeground));

	/// <summary>
	/// The fill of an occurrence of the symbol at the caret that is plain text, or whose use is not known.
	/// </summary>
	public static ResourceKey DocumentHighlightRendererTextBrush { get; } =
		Create(typeof(DocumentHighlightRenderer), nameof(DocumentHighlightRendererTextBrush));

	/// <summary>The fill of an occurrence of the symbol at the caret that reads it.</summary>
	public static ResourceKey DocumentHighlightRendererReadBrush { get; } =
		Create(typeof(DocumentHighlightRenderer), nameof(DocumentHighlightRendererReadBrush));

	/// <summary>The fill of an occurrence of the symbol at the caret that writes it.</summary>
	public static ResourceKey DocumentHighlightRendererWriteBrush { get; } =
		Create(typeof(DocumentHighlightRenderer), nameof(DocumentHighlightRendererWriteBrush));

	/// <summary>The fill of the code-action light bulb in the gutter.</summary>
	public static ResourceKey CodeActionMarginIconBrush { get; } = Create(typeof(CodeActionMargin), nameof(CodeActionMarginIconBrush));

	/// <summary>The color of the text of an inlay hint.</summary>
	public static ResourceKey InlayHintGeneratorForeground { get; } = Create(typeof(InlayHintGenerator), nameof(InlayHintGeneratorForeground));

	/// <summary>The color of the text of an inline value.</summary>
	public static ResourceKey InlineValueGeneratorForeground { get; } = Create(typeof(InlineValueGenerator), nameof(InlineValueGeneratorForeground));

	/// <summary>The color of the faded text of an inline completion.</summary>
	public static ResourceKey InlineCompletionGeneratorForeground { get; } =
		Create(typeof(InlineCompletionGenerator), nameof(InlineCompletionGeneratorForeground));

	/// <summary>
	/// The color of the text of a code lens, which the factory that creates the lens row owns because the row is built
	/// by an internal generator.
	/// </summary>
	public static ResourceKey CodeLensControllerFactoryLensForeground { get; } =
		Create(typeof(CodeLensControllerFactory), nameof(CodeLensControllerFactoryLensForeground));

	/// <summary>The border brush of the swatch that stands in front of a piece of text that names a color.</summary>
	public static ResourceKey DocumentColorGeneratorSwatchBorderBrush { get; } =
		Create(typeof(DocumentColorGenerator), nameof(DocumentColorGeneratorSwatchBorderBrush));

	/// <summary>The color of the text and of the underline of a document link.</summary>
	public static ResourceKey DocumentLinkColorizerForeground { get; } =
		Create(typeof(DocumentLinkColorizer), nameof(DocumentLinkColorizerForeground));

#if AVALONIA
	/// <summary>
	/// The style class that the presenter adds to the completion list of a popup, which the theme selects to give
	/// the list the keys of the popup.
	/// </summary>
	public static string CompletionPresenterPopupStyleClass { get; } = "nickelony-completion-popup";

	/// <summary>
	/// The style class that the presenter adds to the completion tooltip, which the theme selects to give the tooltip
	/// its keys.
	/// </summary>
	public static string CompletionPresenterTooltipStyleClass { get; } = "nickelony-completion-tooltip";

	/// <summary>
	/// The style class that the presenter adds to a code-action menu, which the theme selects to give the menu the keys
	/// of the menu.
	/// </summary>
	public static string CodeActionPresenterMenuStyleClass { get; } = "nickelony-code-action-menu";

	/// <summary>
	/// The style class that the breadcrumb bar adds to each segment, which the theme selects to flatten the button.
	/// </summary>
	public static string BreadcrumbBarSegmentStyleClass { get; } = "nickelony-breadcrumb-segment";

	/// <summary>The style class that the breadcrumb bar adds to the list of the sibling symbols of a segment.</summary>
	public static string BreadcrumbBarMenuStyleClass { get; } = "nickelony-breadcrumb-menu";

	/// <summary>The address of the theme file that an Avalonia host adds to the styles of its application.</summary>
	public static Uri ThemeUri { get; } = new("avares://Nickelony.CodeKit.LanguageFeatures.Avalonia/Themes/Generic.axaml");
#else
	/// <summary>
	/// The style of the frame of the completion popup, which the presenter applies to the frame
	/// with <c>SetResourceReference</c> because a style of this assembly never reaches an engine type.
	/// </summary>
	public static ResourceKey CompletionPresenterPopupStyle { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterPopupStyle));

	/// <summary>
	/// The style of the code-action menu, which the presenter applies to the menu with <c>SetResourceReference</c>.
	/// </summary>
	public static ResourceKey CodeActionPresenterMenuStyle { get; } = Create(typeof(CodeActionPresenter), nameof(CodeActionPresenterMenuStyle));

	/// <summary>
	/// The style of a segment of the breadcrumb bar, which the bar applies to the segment
	/// with <c>SetResourceReference</c>.
	/// </summary>
	public static ResourceKey BreadcrumbBarSegmentStyle { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarSegmentStyle));

	/// <summary>
	/// The style of the list of the sibling symbols of a segment, which the bar applies like the style of a segment.
	/// </summary>
	public static ResourceKey BreadcrumbBarMenuStyle { get; } = Create(typeof(BreadcrumbBar), nameof(BreadcrumbBarMenuStyle));

	/// <summary>The style of the completion tooltip, which the presenter applies like the style of the popup.</summary>
	public static ResourceKey CompletionPresenterTooltipStyle { get; } = Create(typeof(CompletionPresenter), nameof(CompletionPresenterTooltipStyle));

	/// <summary>
	/// The address of the Light theme dictionary, which <c>Generic.xaml</c> merges, so a host merges it only to go
	/// back from Dark.
	/// </summary>
	public static Uri LightThemeUri => new("pack://application:,,,/Nickelony.CodeKit.LanguageFeatures.Wpf;component/Themes/Light.xaml");

	/// <summary>
	/// The address of the Dark theme dictionary, which a WPF host merges into its application resources
	/// for a dark look.
	/// </summary>
	public static Uri DarkThemeUri => new("pack://application:,,,/Nickelony.CodeKit.LanguageFeatures.Wpf;component/Themes/Dark.xaml");
#endif // AVALONIA

	// A key starts with the name of its owner, so the owner of a key can be read from the key itself.
	private static ResourceKey Create(Type owner, string id)
	{
		if (!id.StartsWith(owner.Name, StringComparison.Ordinal))
			throw new ArgumentException($"The key '{id}' does not start with the name of its owner '{owner.Name}'.", nameof(id));

#if AVALONIA
		return id;
#else
		return new ComponentResourceKey(owner, id);
#endif // AVALONIA
	}
}
