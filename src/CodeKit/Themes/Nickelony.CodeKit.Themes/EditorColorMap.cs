using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// The colors of a theme file that the editor surfaces read: which key of the file colors which theme resource key,
/// and the colors a file leaves out.
/// </summary>
/// <remarks>
/// <para>
/// A mapping names the theme resource key by the name of its property in the key holder of the package
/// that owns it (<c>EditorResourceKeys</c>, <c>LanguageFeaturesResourceKeys</c> or <c>MarkdownResourceKeys</c>),
/// which is also the key string, so the neutral map holds no engine type. A mapping lists the keys of the file
/// in order of preference. A key that the file leaves out takes its Dark and Light values from the theme files
/// of the package that owns the key, except for a key beside the editor.
/// </para>
/// <para>
/// A key beside the editor (of the breadcrumb bar, the sticky scroll strip, the popups, the inline decorations
/// and the Markdown renderer) is part of the result only when the file describes it. A host maps those surfaces
/// to its own palette, so a theme that does not describe them must not replace that mapping with the defaults
/// of the package. Their Dark and Light values only state the theme files, which a guard compares.
/// </para>
/// <para>
/// The colors of a popup,
/// a menu or a bar are drawn over each other, so they come from one theme or none. Such a surface is described
/// when the file sets one of the keys that belong to that surface alone (the breadcrumb colors for the breadcrumb bar,
/// the hover widget colors for the hover and the Markdown in it), and a key that several surfaces share,
/// such as <c>editorWidget.border</c>, does not describe any of them. The one exception is <c>editor.background</c>:
/// the breadcrumb bar and the sticky scroll strip sit on the editor surface, and in the editors that read these files
/// they take its background unless the file gives them one, so a file with an editor background describes both. A described surface
/// writes every key of its group: the color of the file, or else the color that the Dark or the Light
/// theme of the package holds for the kind of the theme. An undescribed surface writes none. A key that stands alone,
/// such as an inlay hint foreground, is part of the result when the file sets one of its sources.
/// </para>
/// <para>
/// A <see cref="Composed"/> mapping composes a color with an alpha over the editor background, because the surface
/// it colors is a text or a stroke that must not show the layer under it. An <see cref="Overlay"/> mapping
/// keeps the alpha, because the surface is a fill that the editor draws over text or other fills.
/// </para>
/// </remarks>
internal static class EditorColorMap
{
	private static readonly ColorMapEntry[] s_editorEntries =
	[
		Composed(key: "EditorSurfaceBackground", sources: "editor.background", dark: "#1E1E1E", light: "#FFFFFF"),
		Composed(key: "EditorSurfaceForeground", sources: "editor.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "EditorSurfaceLineNumbersForeground", sources: "editorLineNumber.foreground", dark: "#858585", light: "#6E7681"),
		Composed(key: "EditorSurfaceLineNumbersForegroundActive", sources: "editorLineNumber.activeForeground", dark: "#CCCCCC", light: "#171184"),
		Overlay(key: "EditorSurfaceScrollBarThumbBackground", sources: "scrollbarSlider.background", dark: "#66797979", light: "#66646464"),
		Overlay(key: "EditorSurfaceScrollBarThumbBackgroundHover", sources: "scrollbarSlider.hoverBackground", dark: "#B3646464", light: "#B3646464"),

		Overlay(
			key: "EditorSurfaceScrollBarThumbBackgroundPressed",
			sources: "scrollbarSlider.activeBackground",
			dark: "#66BFBFBF",
			light: "#99000000"
		),

		Overlay(key: "EditorSurfaceSelectionBrush", sources: "editor.selectionBackground", dark: "#264F78", light: "#ADD6FF"),
		Overlay(key: "EditorSurfaceCurrentLineBackground", sources: "editor.lineHighlightBackground", dark: "#2A2D2E", light: "#F2F2F2"),
		Composed(key: "EditorSurfaceCurrentLineOutlineBrush", sources: "editor.lineHighlightBorder", dark: "#282828", light: "#EEEEEE"),
		Composed(key: "EditorSurfaceLinkForeground", sources: "editorLink.activeForeground|textLink.foreground", dark: "#4DA3FF", light: "#0066CC"),
		Composed(key: "EditorSurfaceFoldingPlaceholderForeground", sources: "editor.foldPlaceholderForeground", dark: "#A0A0A0", light: "#808080"),
		Overlay(key: "FindMatchRendererMatchBrush", sources: "editor.findMatchHighlightBackground", dark: "#66EA5C00", light: "#60E2A52C"),
		Overlay(key: "FindMatchRendererMatchBrushCurrent", sources: "editor.findMatchBackground", dark: "#B3EA5C00", light: "#B0F58220"),
		Overlay(key: "OverviewRulerBackground", sources: "editorOverviewRuler.background", dark: "#20808080", light: "#20808080"),
		Overlay(key: "OverviewRulerViewportBrush", sources: "minimapSlider.background", dark: "#40A0A0A0", light: "#38808080"),
		Composed(key: "OverviewRulerErrorBrush", sources: "editorOverviewRuler.errorForeground", dark: "#F14C4C", light: "#DC4C3C"),
		Composed(key: "OverviewRulerWarningBrush", sources: "editorOverviewRuler.warningForeground", dark: "#CCA700", light: "#E2A52C"),
		Composed(key: "OverviewRulerInformationBrush", sources: "editorOverviewRuler.infoForeground", dark: "#3794FF", light: "#58AAFF"),
		Composed(key: "OverviewRulerFindMatchBrush", sources: "editorOverviewRuler.findMatchForeground", dark: "#EA5C00", light: "#F58220"),
		Composed(key: "DiagnosticsRendererErrorBrush", sources: "editorError.foreground", dark: "#E0F14C4C", light: "#E0DC4C3C"),
		Composed(key: "DiagnosticsRendererWarningBrush", sources: "editorWarning.foreground", dark: "#E0CCA700", light: "#E0E2A52C"),
		Composed(key: "DiagnosticsRendererInformationBrush", sources: "editorInfo.foreground", dark: "#E03794FF", light: "#E058AAFF"),
		Composed(key: "DiagnosticsRendererHintBrush", sources: "editorHint.foreground", dark: "#C0A6A6A6", light: "#C0808080"),

		Overlay(
			key: "IndentationGuideRendererBrush",
			sources: "editorIndentGuide.background1|editorIndentGuide.background",
			dark: "#28FFFFFF",
			light: "#70808080"
		),

		Overlay(
			key: "IndentationGuideRendererBrushActive",
			sources: "editorIndentGuide.activeBackground1|editorIndentGuide.activeBackground",
			dark: "#5CFFFFFF",
			light: "#C0808080"
		),

		Composed(key: "BracketPairColorizerDepth1Brush", sources: "editorBracketHighlight.foreground1", dark: "#FFD700", light: "#0431FA"),
		Composed(key: "BracketPairColorizerDepth2Brush", sources: "editorBracketHighlight.foreground2", dark: "#DA70D6", light: "#319331"),
		Composed(key: "BracketPairColorizerDepth3Brush", sources: "editorBracketHighlight.foreground3", dark: "#179FFF", light: "#7B3814"),

		Composed(
			key: "BracketPairColorizerUnmatchedBrush",
			sources: "editorBracketHighlight.unexpectedBracket.foreground",
			dark: "#FF6464",
			light: "#E54B4B"
		),

		Overlay(key: "BracketPairColorizerMatchBrush", sources: "editorBracketMatch.background", dark: "#40FFFFFF", light: "#60808080"),
		Composed(key: "ChangeMarkerMarginMarkerBrush", sources: "editorGutter.modifiedBackground", dark: "#3794FF", light: "#1E90FF"),
		Composed(key: "FoldingChevronMarginBrush", sources: "editorGutter.foldingControlForeground", dark: "#B4A0A0A0", light: "#B4808080"),
		Overlay(key: "DiffPanelAddedLineBrush", sources: "diffEditor.insertedLineBackground", dark: "#402EA043", light: "#302EA043"),
		Overlay(key: "DiffPanelAddedInlineBrush", sources: "diffEditor.insertedTextBackground", dark: "#802EA043", light: "#702EA043"),
		Overlay(key: "DiffPanelRemovedLineBrush", sources: "diffEditor.removedLineBackground", dark: "#40F85149", light: "#30F85149"),
		Overlay(key: "DiffPanelRemovedInlineBrush", sources: "diffEditor.removedTextBackground", dark: "#80F85149", light: "#70F85149"),
	];

	private static readonly ColorMapEntry[] s_entriesBesideTheEditor =
	[
		Composed(key: "BreadcrumbBarBackground", sources: "breadcrumb.background|editor.background", dark: "#1E1E1E", light: "#FFFFFF"),
		Composed(key: "BreadcrumbBarForeground", sources: "breadcrumb.foreground|editor.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Overlay(key: "BreadcrumbBarSegmentBackgroundHover", sources: "toolbar.hoverBackground", dark: "#28808080", light: "#28808080"),
		Overlay(key: "BreadcrumbBarSegmentBackgroundPressed", sources: "toolbar.activeBackground", dark: "#40808080", light: "#40808080"),
		Composed(key: "BreadcrumbBarMenuBackground", sources: "breadcrumbPicker.background|editorWidget.background", dark: "#252526", light: "#FFFFFF"),
		Composed(key: "BreadcrumbBarMenuForeground", sources: "editorWidget.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "BreadcrumbBarMenuBorderBrush", sources: "editorWidget.border", dark: "#555555", light: "#A0A0A0"),
		Composed(key: "StickyScrollStripBackground", sources: "editorStickyScroll.background|editor.background", dark: "#1E1E1E", light: "#FFFFFF"),
		Composed(key: "StickyScrollStripForeground", sources: "editor.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "FeaturePopupChromeBackground", sources: "editorHoverWidget.background", dark: "#252526", light: "#FFFFFF"),
		Composed(key: "FeaturePopupChromeForeground", sources: "editorHoverWidget.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "FeaturePopupChromeLinkForeground", sources: "textLink.foreground", dark: "#4DA3FF", light: "#0066CC"),
		Composed(key: "FeaturePopupChromeBorderBrush", sources: "editorHoverWidget.border", dark: "#555555", light: "#A0A0A0"),
		Composed(key: "CompletionPresenterPopupBackground", sources: "editorSuggestWidget.background", dark: "#252526", light: "#FFFFFF"),
		Composed(key: "CompletionPresenterPopupForeground", sources: "editorSuggestWidget.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "CompletionPresenterPopupBorderBrush", sources: "editorSuggestWidget.border", dark: "#555555", light: "#A0A0A0"),
		Composed(key: "CompletionPresenterTooltipBackground", sources: "editorSuggestWidget.background", dark: "#252526", light: "#FFFFFF"),
		Composed(key: "CompletionPresenterTooltipForeground", sources: "editorSuggestWidget.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "CompletionPresenterTooltipBorderBrush", sources: "editorSuggestWidget.border", dark: "#555555", light: "#A0A0A0"),
		Composed(key: "CompletionPresenterTooltipLinkForeground", sources: "textLink.foreground", dark: "#4DA3FF", light: "#0066CC"),
		Composed(key: "CompletionPresenterTooltipMarkdownBorderBrush", sources: "textBlockQuote.border", dark: "#454545", light: "#D9D9D9"),
		Composed(key: "CompletionPresenterTooltipCodeBackground", sources: "textCodeBlock.background", dark: "#2D2D30", light: "#F0F0F0"),
		Composed(key: "CompletionPresenterTooltipMutedForeground", sources: "descriptionForeground", dark: "#9D9D9D", light: "#737373"),

		Composed(
			key: "CodeActionPresenterMenuBackground",
			sources: "editorActionList.background|editorWidget.background",
			dark: "#252526",
			light: "#FFFFFF"
		),

		Composed(
			key: "CodeActionPresenterMenuForeground",
			sources: "editorActionList.foreground|editorWidget.foreground",
			dark: "#D4D4D4",
			light: "#1E1E1E"
		),

		Composed(key: "CodeActionPresenterMenuBorderBrush", sources: "editorWidget.border", dark: "#555555", light: "#A0A0A0"),
		Overlay(key: "DocumentHighlightRendererTextBrush", sources: "editor.wordHighlightTextBackground", dark: "#40A0A0A0", light: "#38808080"),
		Overlay(key: "DocumentHighlightRendererReadBrush", sources: "editor.wordHighlightBackground", dark: "#583794FF", light: "#4858AAFF"),
		Overlay(key: "DocumentHighlightRendererWriteBrush", sources: "editor.wordHighlightStrongBackground", dark: "#70CCA700", light: "#58E2A52C"),
		Composed(key: "InlayHintGeneratorForeground", sources: "editorInlayHint.foreground", dark: "#969696", light: "#808080"),
		Composed(key: "InlineValueGeneratorForeground", sources: "editor.inlineValuesForeground", dark: "#969696", light: "#808080"),
		Composed(key: "InlineCompletionGeneratorForeground", sources: "editorGhostText.foreground", dark: "#8C8C8C", light: "#808080"),
		Composed(key: "CodeLensControllerFactoryLensForeground", sources: "editorCodeLens.foreground", dark: "#919191", light: "#808080"),
		Composed(key: "DocumentLinkColorizerForeground", sources: "editorLink.activeForeground|textLink.foreground", dark: "#4DA3FF", light: "#0066CC"),
		Composed(key: "MarkdownRendererForeground", sources: "editorHoverWidget.foreground", dark: "#D4D4D4", light: "#1E1E1E"),
		Composed(key: "MarkdownRendererLinkForeground", sources: "textLink.foreground", dark: "#4DA3FF", light: "#0066CC"),
		Composed(key: "MarkdownRendererBorderBrush", sources: "textBlockQuote.border", dark: "#454545", light: "#D9D9D9"),
		Composed(key: "MarkdownRendererCodeBackground", sources: "textCodeBlock.background", dark: "#2D2D30", light: "#F0F0F0"),
		Composed(key: "MarkdownRendererMutedForeground", sources: "descriptionForeground", dark: "#9D9D9D", light: "#737373"),
	];

	// The keys that are drawn over each other on one background, with the file keys that describe that surface and no other.
	private static readonly Surface[] s_surfaces =
	[
		new(
			Keys:
			[
				"BreadcrumbBarBackground",
				"BreadcrumbBarForeground",
				"BreadcrumbBarSegmentBackgroundHover",
				"BreadcrumbBarSegmentBackgroundPressed",
			],

			DescribedBy: ["breadcrumb.background", "breadcrumb.foreground", "editor.background"]
		),

		new(
			Keys: ["BreadcrumbBarMenuBackground", "BreadcrumbBarMenuForeground", "BreadcrumbBarMenuBorderBrush"],
			DescribedBy: ["breadcrumbPicker.background"]
		),

		new(Keys: ["StickyScrollStripBackground", "StickyScrollStripForeground"], DescribedBy: ["editorStickyScroll.background", "editor.background"]),

		new(
			Keys:
			[
				"FeaturePopupChromeBackground",
				"FeaturePopupChromeForeground",
				"FeaturePopupChromeLinkForeground",
				"FeaturePopupChromeBorderBrush",
				"MarkdownRendererForeground",
				"MarkdownRendererLinkForeground",
				"MarkdownRendererBorderBrush",
				"MarkdownRendererCodeBackground",
				"MarkdownRendererMutedForeground",
			],

			DescribedBy:
			[
				"editorHoverWidget.background",
				"editorHoverWidget.foreground",
				"editorHoverWidget.border",
				"textBlockQuote.border",
				"textCodeBlock.background",
			]
		),

		new(
			Keys:
			[
				"CompletionPresenterPopupBackground",
				"CompletionPresenterPopupForeground",
				"CompletionPresenterPopupBorderBrush",
				"CompletionPresenterTooltipBackground",
				"CompletionPresenterTooltipForeground",
				"CompletionPresenterTooltipBorderBrush",
				"CompletionPresenterTooltipLinkForeground",
				"CompletionPresenterTooltipMarkdownBorderBrush",
				"CompletionPresenterTooltipCodeBackground",
				"CompletionPresenterTooltipMutedForeground",
			],

			DescribedBy: ["editorSuggestWidget.background", "editorSuggestWidget.foreground", "editorSuggestWidget.border"]
		),

		new(
			Keys: ["CodeActionPresenterMenuBackground", "CodeActionPresenterMenuForeground", "CodeActionPresenterMenuBorderBrush"],
			DescribedBy: ["editorActionList.background", "editorActionList.foreground"]
		),
	];

	internal static IReadOnlyList<ColorMapEntry> Entries { get; } =
	[
		.. s_editorEntries,
		.. s_entriesBesideTheEditor.Select(mapping => mapping with { OnlyWhenNamed = true }),
	];

	// The editor background is the backdrop of every other composed color, so it settles first.
	private static readonly ColorMapEntry s_background = Entries.Single(mapping => mapping.Key == "EditorSurfaceBackground");

	private static readonly HashSet<string> s_surfaceKeys = new(s_surfaces.SelectMany(surface => surface.Keys), StringComparer.Ordinal);
	private static readonly HashSet<string> s_sources = new(Entries.SelectMany(mapping => mapping.Sources), StringComparer.Ordinal);

	/// <summary>Tells whether a key of a theme file colors any theme resource key.</summary>
	internal static bool IsMapped(string fileKey) => s_sources.Contains(fileKey);

	/// <summary>
	/// Returns the color of every mapped theme resource key: the color that the file writes, or the color
	/// of the kind's theme. A key beside the editor is left out unless the file describes it, or describes the surface
	/// that it belongs to, as the remarks say.
	/// </summary>
	/// <param name="fileColors">The colors of the file keyed by the names that the file uses.</param>
	/// <param name="kind">The kind of the theme, which chooses the colors of the keys that the file leaves out.</param>
	internal static Dictionary<string, ArgbColor> Resolve(IReadOnlyDictionary<string, ArgbColor> fileColors, ColorThemeKind kind)
	{
		bool isDark = kind is ColorThemeKind.Dark or ColorThemeKind.HighContrast;

		ColorMapEntry background = s_background;
		ArgbColor defaultBackground = isDark ? background.Dark : background.Light;

		// A background with an alpha composes over the background of the kind, and every other color with an alpha composes over this result.
		ArgbColor editorBackground = TryFind(background, fileColors, out ArgbColor written)
			? ComposeOver(written, defaultBackground)
			: defaultBackground;

		HashSet<string> describedKeys = [.. s_surfaces.Where(surface => surface.DescribedBy.Any(fileColors.ContainsKey)).SelectMany(surface => surface.Keys)];
		Dictionary<string, ArgbColor> colors = new(Entries.Count, StringComparer.Ordinal);

		foreach (ColorMapEntry mapping in Entries)
		{
			bool isSurfaceKey = s_surfaceKeys.Contains(mapping.Key);

			if (mapping == background)
				colors[mapping.Key] = editorBackground;
			else if (isSurfaceKey && !describedKeys.Contains(mapping.Key))
				continue;
			else if (TryFind(mapping, fileColors, out written))
				colors[mapping.Key] = mapping.KeepAlpha ? written : ComposeOver(written, editorBackground);
			else if (!mapping.OnlyWhenNamed || isSurfaceKey)
				colors[mapping.Key] = isDark ? mapping.Dark : mapping.Light;
		}

		return colors;
	}

	/// <summary>
	/// Returns the kind that the editor background of the file shows, which is Dark when the file writes none.
	/// </summary>
	/// <param name="fileColors">The colors of the file keyed by the names that the file uses.</param>
	internal static ColorThemeKind InferKind(IReadOnlyDictionary<string, ArgbColor> fileColors)
	{
		if (!TryFind(s_background, fileColors, out ArgbColor background))
			return ColorThemeKind.Dark;

		// The weights are the Rec. 601 luma of the channels, and the middle of the range splits the two kinds.
		double luma = (0.299 * background.R) + (0.587 * background.G) + (0.114 * background.B);

		return luma >= 127.5 ? ColorThemeKind.Light : ColorThemeKind.Dark;
	}

	/// <summary>Draws a color over an opaque backdrop and returns the opaque result.</summary>
	internal static ArgbColor ComposeOver(ArgbColor color, ArgbColor backdrop)
	{
		if (color.A == 255)
			return color;

		double opacity = color.A / 255.0;

		return ArgbColor.FromRgb(Mix(color.R, backdrop.R, opacity), Mix(color.G, backdrop.G, opacity), Mix(color.B, backdrop.B, opacity));
	}

	private static byte Mix(byte top, byte bottom, double opacity) => (byte)Math.Round((top * opacity) + (bottom * (1.0 - opacity)));

	private static bool TryFind(ColorMapEntry mapping, IReadOnlyDictionary<string, ArgbColor> fileColors, out ArgbColor color)
	{
		foreach (string source in mapping.Sources)
		{
			if (fileColors.TryGetValue(source, out color))
				return true;
		}

		color = default;
		return false;
	}

	private sealed record Surface(string[] Keys, string[] DescribedBy);

	private static ColorMapEntry Composed(string key, string sources, string dark, string light) =>
		Create(key, sources, dark, light, keepsAlpha: false);

	private static ColorMapEntry Overlay(string key, string sources, string dark, string light) =>
		Create(key, sources, dark, light, keepsAlpha: true);

	private static ColorMapEntry Create(string key, string sources, string dark, string light, bool keepsAlpha) =>
		new(key, Sources: sources.Split('|'), Dark: Parse(dark), Light: Parse(light), keepsAlpha);

	private static ArgbColor Parse(string text) => ArgbColor.TryParse(text, out ArgbColor color) ? color : ArgbColor.Black;
}
