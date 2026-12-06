using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes.Tests;

/// <summary>
/// Pins what <see cref="ColorThemeReader"/> reads from the text of a theme file: the syntax, the colors,
/// the rules and the issues.
/// </summary>
[TestClass]
public sealed class ColorThemeReaderTests
{
	private const string DarkTheme = """
		{
			// A comment and a trailing comma are part of the format.
			"name": "Sample Dark",
			"type": "dark",
			/* A block comment. */
			"colors": {
				"editor.background": "#101820",
				"editor.foreground": "#E0E0E0",
				"editor.selectionBackground": "#264F7880",
				"editorLineNumber.foreground": "#FFFFFF80",
				"editorError.foreground": "#FF5555",
			},
			"tokenColors": [
				{ "settings": { "foreground": "#D0D0D0" } },
				{ "scope": ["comment", "punctuation.definition.comment"], "settings": { "foreground": "#6A9955", "fontStyle": "italic" } },
				{ "scope": "keyword.control, storage", "settings": { "foreground": "#C586C0" } },
			],
		}
		""";

	private static ColorTheme Read(string json)
	{
		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		return result.Theme;
	}

	[TestMethod]
	public void Read_CommentsAndTrailingCommas_ReadTheName()
	{
		ColorTheme theme = Read(DarkTheme);

		Assert.AreEqual("Sample Dark", theme.Name);
		Assert.AreEqual(ColorThemeKind.Dark, theme.Kind);
	}

	[TestMethod]
	public void Read_TokenColors_BecomeRulesInFileOrder()
	{
		ColorTheme theme = Read(DarkTheme);

		IReadOnlyList<TextMateTokenThemeRule> rules = theme.TokenTheme.Rules;

		Assert.HasCount(3, rules);
		Assert.AreEqual(string.Empty, rules[0].Scope);
		Assert.AreEqual("#D0D0D0", rules[0].Foreground);
		Assert.AreEqual("comment, punctuation.definition.comment", rules[1].Scope);
		Assert.AreEqual("italic", rules[1].FontStyle);
		Assert.AreEqual("keyword.control, storage", rules[2].Scope);
		Assert.IsNull(rules[2].FontStyle);
	}

	[TestMethod]
	public void Read_TokenColors_ResolveThroughTheScopeResolver()
	{
		ColorTheme theme = Read(DarkTheme);

		TokenStyle style = new TextMateScopeResolver(theme.TokenTheme).Resolve(["source.cs", "comment.line"]);

		Assert.AreEqual(new ArgbColor(A: 255, R: 0x6A, G: 0x99, B: 0x55), style.Foreground);
		Assert.IsTrue(style.IsItalic);
	}

	[TestMethod]
	public void Read_EditorColors_AreKeyedByTheNameOfTheResourceKey()
	{
		ColorTheme theme = Read(DarkTheme);

		Assert.AreEqual(ArgbColor.FromRgb(0x10, 0x18, 0x20), theme.EditorColors["EditorSurfaceBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xE0, 0xE0, 0xE0), theme.EditorColors["EditorSurfaceForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0x55, 0x55), theme.EditorColors["DiagnosticsRendererErrorBrush"]);
	}

	[TestMethod]
	public void Read_AColorWithAlphaOnAFillOverText_KeepsTheAlpha()
	{
		ColorTheme theme = Read(DarkTheme);

		// The hexadecimal color of a file writes its alpha last.
		Assert.AreEqual(new ArgbColor(A: 0x80, R: 0x26, G: 0x4F, B: 0x78), theme.EditorColors["EditorSurfaceSelectionBrush"]);
	}

	[TestMethod]
	public void Read_AColorWithAlphaOnText_ComposesOverTheEditorBackground()
	{
		ColorTheme theme = Read(DarkTheme);

		// 0x80 of white over #101820: 0.502 * 255 + 0.498 * 16, 0.502 * 255 + 0.498 * 24 and 0.502 * 255 + 0.498 * 32, rounded.
		Assert.AreEqual(ArgbColor.FromRgb(0x88, 0x8C, 0x90), theme.EditorColors["EditorSurfaceLineNumbersForeground"]);
	}

	[TestMethod]
	public void Read_ABackgroundWithAlpha_ComposesOverTheBackgroundOfTheKind()
	{
		ColorTheme theme = Read("""{ "type": "light", "colors": { "editor.background": "#00000080" } }""");

		// Half black over the Light background, which is white.
		Assert.AreEqual(ArgbColor.FromRgb(0x7F, 0x7F, 0x7F), theme.EditorColors["EditorSurfaceBackground"]);
	}

	[TestMethod]
	public void Read_AKeyWithTwoSources_TakesTheFirstThatTheFileSets()
	{
		ColorTheme theme = Read("""{ "colors": { "editorIndentGuide.background": "#112233", "editorIndentGuide.background1": "#445566" } }""");
		Assert.AreEqual(ArgbColor.FromRgb(0x44, 0x55, 0x66), theme.EditorColors["IndentationGuideRendererBrush"]);
	}

	[DataRow("dark", ColorThemeKind.Dark, "#1E1E1E", "#264F78", DisplayName = "Dark")]
	[DataRow("light", ColorThemeKind.Light, "#FFFFFF", "#ADD6FF", DisplayName = "Light")]
	[DataRow("hc", ColorThemeKind.HighContrast, "#1E1E1E", "#264F78", DisplayName = "HighContrastTakesDark")]
	[DataRow("hcLight", ColorThemeKind.HighContrastLight, "#FFFFFF", "#ADD6FF", DisplayName = "HighContrastLightTakesLight")]
	[TestMethod]
	public void Read_AKeyTheFileLeavesOut_TakesTheColorOfTheKind(string type, ColorThemeKind kind, string background, string selection)
	{
		ColorTheme theme = Read($$"""{ "type": "{{type}}" }""");

		Assert.AreEqual(kind, theme.Kind);
		Assert.IsTrue(ArgbColor.TryParse(background, out ArgbColor expectedBackground));
		Assert.IsTrue(ArgbColor.TryParse(selection, out ArgbColor expectedSelection));
		Assert.AreEqual(expectedBackground, theme.EditorColors["EditorSurfaceBackground"]);
		Assert.AreEqual(expectedSelection, theme.EditorColors["EditorSurfaceSelectionBrush"]);
	}

	[TestMethod]
	public void Read_NoTypeAndNoBackground_IsDark()
	{
		ColorTheme theme = Read("{}");

		Assert.AreEqual(ColorThemeKind.Dark, theme.Kind);
		Assert.AreEqual(string.Empty, theme.Name);
		Assert.IsEmpty(theme.TokenTheme.Rules);
	}

	// The light themes that Visual Studio Code ships (light_vs.json, light_plus.json, light_modern.json) have no type member.
	[TestMethod]
	public void Read_ALightBackgroundWithNoType_IsLightAndTakesTheLightColorsForTheKeysItLeavesOut()
	{
		ColorTheme theme = Read(
			"""{ "name": "Light (Visual Studio)", "colors": { "editor.background": "#FFFFFF", "editor.foreground": "#000000" } }"""
		);

		Assert.AreEqual(ColorThemeKind.Light, theme.Kind);
		Assert.IsTrue(ArgbColor.TryParse("#ADD6FF", out ArgbColor lightSelection));
		Assert.AreEqual(lightSelection, theme.EditorColors["EditorSurfaceSelectionBrush"]);
	}

	[TestMethod]
	public void Read_TheKeysOfTheBreadcrumbStickyScrollHoverSuggestLinkAndCodeBlock_ColorTheSurfacesBesideTheEditor()
	{
		ColorTheme theme = Read(
			"""
			{
				"type": "dark",
				"colors": {
					"breadcrumb.background": "#102030",
					"breadcrumb.foreground": "#A0B0C0",
					"editorStickyScroll.background": "#203040",
					"editorHoverWidget.background": "#304050",
					"editorHoverWidget.foreground": "#C0D0E0",
					"editorSuggestWidget.background": "#405060",
					"textLink.foreground": "#3FA9F5",
					"textCodeBlock.background": "#0A0B0C",
				},
			}
			"""
		);

		Assert.AreEqual(ArgbColor.FromRgb(0x10, 0x20, 0x30), theme.EditorColors["BreadcrumbBarBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xB0, 0xC0), theme.EditorColors["BreadcrumbBarForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x20, 0x30, 0x40), theme.EditorColors["StickyScrollStripBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x30, 0x40, 0x50), theme.EditorColors["FeaturePopupChromeBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xC0, 0xD0, 0xE0), theme.EditorColors["FeaturePopupChromeForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xC0, 0xD0, 0xE0), theme.EditorColors["MarkdownRendererForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x40, 0x50, 0x60), theme.EditorColors["CompletionPresenterPopupBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x3F, 0xA9, 0xF5), theme.EditorColors["FeaturePopupChromeLinkForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x3F, 0xA9, 0xF5), theme.EditorColors["MarkdownRendererLinkForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x3F, 0xA9, 0xF5), theme.EditorColors["DocumentLinkColorizerForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x0A, 0x0B, 0x0C), theme.EditorColors["MarkdownRendererCodeBackground"]);
	}

	[TestMethod]
	public void Read_ADescribedBreadcrumbBarWithoutABackground_FollowsTheEditorBackgroundOfTheFile()
	{
		ColorTheme theme = Read(
			"""{ "type": "dark", "colors": { "editor.background": "#112233", "breadcrumb.foreground": "#A0B0C0" } }"""
		);

		Assert.AreEqual(ArgbColor.FromRgb(0x11, 0x22, 0x33), theme.EditorColors["BreadcrumbBarBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xB0, 0xC0), theme.EditorColors["BreadcrumbBarForeground"]);
	}

	[TestMethod]
	public void Read_AFileThatNamesTheOverlaysOfTheBreadcrumbBarAndNotTheBar_LeavesTheOverlaysOut()
	{
		ColorTheme theme = Read(
			"""{ "type": "dark", "colors": { "toolbar.hoverBackground": "#FFFFFF20", "toolbar.activeBackground": "#FFFFFF40" } }"""
		);

		Assert.IsFalse(theme.EditorColors.ContainsKey("BreadcrumbBarSegmentBackgroundHover"));
		Assert.IsFalse(theme.EditorColors.ContainsKey("BreadcrumbBarSegmentBackgroundPressed"));
	}

	[TestMethod]
	public void Read_ADescribedBreadcrumbBar_WritesTheOverlaysFromTheFileAndFromTheKindOfTheTheme()
	{
		ColorTheme theme = Read(
			"""{ "type": "dark", "colors": { "breadcrumb.foreground": "#A0B0C0", "toolbar.hoverBackground": "#FFFFFF20" } }"""
		);

		Assert.AreEqual(new ArgbColor(A: 0x20, R: 0xFF, G: 0xFF, B: 0xFF), theme.EditorColors["BreadcrumbBarSegmentBackgroundHover"]);
		Assert.AreEqual(new ArgbColor(A: 0x40, R: 0x80, G: 0x80, B: 0x80), theme.EditorColors["BreadcrumbBarSegmentBackgroundPressed"]);
	}

	[TestMethod]
	public void Read_ADescribedSuggestWidget_WritesTheKeysOfTheMarkdownOfItsTooltipFromTheFileAndFromTheKindOfTheTheme()
	{
		ColorTheme theme = Read(
			"""{ "type": "light", "colors": { "editorSuggestWidget.background": "#EEEEEE", "textCodeBlock.background": "#E0E0E0" } }"""
		);

		Assert.AreEqual(ArgbColor.FromRgb(0xE0, 0xE0, 0xE0), theme.EditorColors["CompletionPresenterTooltipCodeBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x00, 0x66, 0xCC), theme.EditorColors["CompletionPresenterTooltipLinkForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xD9, 0xD9, 0xD9), theme.EditorColors["CompletionPresenterTooltipMarkdownBorderBrush"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x73, 0x73, 0x73), theme.EditorColors["CompletionPresenterTooltipMutedForeground"]);
	}

	[TestMethod]
	public void Read_ADescribedHover_LeavesTheKeysOfTheMarkdownOfTheCompletionTooltipOut()
	{
		ColorTheme theme = Read(
			"""{ "type": "dark", "colors": { "editorHoverWidget.foreground": "#DCDCDC", "textCodeBlock.background": "#0A0A0A" } }"""
		);

		Assert.IsFalse(theme.EditorColors.Keys.Any(key => key.StartsWith("CompletionPresenterTooltip", StringComparison.Ordinal)));
		Assert.AreEqual(ArgbColor.FromRgb(0x0A, 0x0A, 0x0A), theme.EditorColors["MarkdownRendererCodeBackground"]);
	}

	[TestMethod]
	public void Read_ADescribedStickyScrollStrip_TakesItsTextFromTheEditorForegroundOfTheFile()
	{
		ColorTheme theme = Read(
			"""{ "type": "light", "colors": { "editor.foreground": "#223344", "editorStickyScroll.background": "#EEEEEE" } }"""
		);

		Assert.AreEqual(ArgbColor.FromRgb(0xEE, 0xEE, 0xEE), theme.EditorColors["StickyScrollStripBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x22, 0x33, 0x44), theme.EditorColors["StickyScrollStripForeground"]);
	}

	[TestMethod]
	public void Read_ALightFileWithoutTheKeysOfThePopups_LeavesThemOutAndKeepsTheLightColorsOfTheEditor()
	{
		ColorTheme theme = Read("""{ "type": "light" }""");

		Assert.IsFalse(theme.EditorColors.ContainsKey("MarkdownRendererCodeBackground"));
		Assert.IsFalse(theme.EditorColors.ContainsKey("FeaturePopupChromeLinkForeground"));
		Assert.AreEqual(ArgbColor.FromRgb(0xFF, 0xFF, 0xFF), theme.EditorColors["EditorSurfaceBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xE2, 0xA5, 0x2C), theme.EditorColors["OverviewRulerWarningBrush"]);
	}

	[TestMethod]
	public void Read_AFileThatNamesNoKeyBesideTheEditor_LeavesEachOfTheirKeysOut()
	{
		string[] prefixes =
		[
			"BreadcrumbBar", "StickyScrollStrip", "FeaturePopupChrome", "CompletionPresenter", "CodeActionPresenter", "DocumentHighlightRenderer",
			"InlayHintGenerator", "InlineValueGenerator", "InlineCompletionGenerator", "CodeLensControllerFactory", "DocumentLinkColorizer",
			"MarkdownRenderer",
		];

		foreach (string json in new[] { """{ "type": "dark" }""", """{ "type": "light", "colors": { "editorError.foreground": "#FF0000" } }""" })
		{
			ColorTheme theme = Read(json);

			Assert.IsEmpty([.. theme.EditorColors.Keys.Where(key => prefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)))]);
			Assert.IsTrue(theme.EditorColors.ContainsKey("EditorSurfaceBackground"));
		}
	}

	[TestMethod]
	public void Read_AFileThatNamesOnlyKeysThatSeveralSurfacesShare_LeavesEverySurfaceBesideTheEditorOutButTheBarsOnTheEditor()
	{
		ColorTheme theme = Read(
			"""
			{
				"type": "light",
				"colors": {
					"editor.background": "#FAFAFA",
					"editor.foreground": "#202020",
					"editorWidget.background": "#EEEEEE",
					"editorWidget.foreground": "#303030",
					"editorWidget.border": "#CCCCCC",
					"textLink.foreground": "#0066CC",
					"descriptionForeground": "#606060",
				},
			}
			"""
		);

		// The breadcrumb bar and the sticky scroll strip sit on the editor surface, so the editor background of the file describes them.
		Assert.IsEmpty([.. theme.EditorColors.Keys.Where(key => !SurfaceKeys[EditorBackground].Contains(key) && SurfaceKeys.Any(surface => surface.Value.Contains(key)))]);
	}

	[TestMethod]
	public void Read_AnEditorBackgroundAndForeground_ColorTheBreadcrumbBarAndTheStickyScrollStripLikeTheEditor()
	{
		ColorTheme theme = Read(
			"""{ "type": "dark", "colors": { "editor.background": "#202020", "editor.foreground": "#DCDCDC" } }"""
		);

		Assert.AreEqual(ArgbColor.FromRgb(0x20, 0x20, 0x20), theme.EditorColors["BreadcrumbBarBackground"], "A bar of the editor surface has the background of the editor.");
		Assert.AreEqual(ArgbColor.FromRgb(0xDC, 0xDC, 0xDC), theme.EditorColors["BreadcrumbBarForeground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x20, 0x20, 0x20), theme.EditorColors["StickyScrollStripBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xDC, 0xDC, 0xDC), theme.EditorColors["StickyScrollStripForeground"]);
		Assert.IsTrue(theme.EditorColors.ContainsKey("BreadcrumbBarSegmentBackgroundHover"), "A described surface writes every key of its group.");
	}

	[TestMethod]
	public void Read_ABreadcrumbBarWithItsOwnColors_KeepsThemOverTheEditorColors()
	{
		ColorTheme theme = Read(
			"""{ "type": "dark", "colors": { "editor.background": "#202020", "editor.foreground": "#DCDCDC", "breadcrumb.background": "#102030", "breadcrumb.foreground": "#A0B0C0" } }"""
		);

		Assert.AreEqual(ArgbColor.FromRgb(0x10, 0x20, 0x30), theme.EditorColors["BreadcrumbBarBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0xA0, 0xB0, 0xC0), theme.EditorColors["BreadcrumbBarForeground"]);
	}

	private const string EditorBackground = "editor.background";

	// Each surface that draws its text over its own background, with a key of the file that describes that surface alone.
	private static readonly Dictionary<string, string[]> SurfaceKeys = new()
	{
		["breadcrumb.background"] = BreadcrumbKeys,
		["breadcrumb.foreground"] = BreadcrumbKeys,
		["breadcrumbPicker.background"] = ["BreadcrumbBarMenuBackground", "BreadcrumbBarMenuForeground", "BreadcrumbBarMenuBorderBrush"],
		["editorStickyScroll.background"] = ["StickyScrollStripBackground", "StickyScrollStripForeground"],
		[EditorBackground] = [.. BreadcrumbKeys, "StickyScrollStripBackground", "StickyScrollStripForeground"],
		["editorHoverWidget.background"] = HoverKeys,
		["editorHoverWidget.foreground"] = HoverKeys,
		["editorHoverWidget.border"] = HoverKeys,
		["textBlockQuote.border"] = HoverKeys,
		["textCodeBlock.background"] = HoverKeys,
		["editorSuggestWidget.background"] = CompletionKeys,
		["editorSuggestWidget.foreground"] = CompletionKeys,
		["editorSuggestWidget.border"] = CompletionKeys,
		["editorActionList.background"] = ["CodeActionPresenterMenuBackground", "CodeActionPresenterMenuForeground", "CodeActionPresenterMenuBorderBrush"],
		["editorActionList.foreground"] = ["CodeActionPresenterMenuBackground", "CodeActionPresenterMenuForeground", "CodeActionPresenterMenuBorderBrush"],
	};

	private static string[] BreadcrumbKeys =>
	[
		"BreadcrumbBarBackground",
		"BreadcrumbBarForeground",
		"BreadcrumbBarSegmentBackgroundHover",
		"BreadcrumbBarSegmentBackgroundPressed",
	];

	private static string[] HoverKeys =>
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
	];

	private static string[] CompletionKeys =>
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
	];

	[TestMethod]
	public void Read_AKeyThatOneSurfaceOwns_WritesEveryKeyOfThatSurfaceAndNoKeyOfAnother()
	{
		foreach (string type in new[] { "light", "dark" })
		{
			foreach ((string describingKey, string[] surface) in SurfaceKeys)
			{
				ColorTheme theme = Read($$"""{ "type": "{{type}}", "colors": { "{{describingKey}}": "#336699" } }""");

				string[] written = [.. theme.EditorColors.Keys.Where(key => SurfaceKeys.Values.Any(keys => keys.Contains(key)))];

				Assert.AreSequenceEqual(surface.Order(StringComparer.Ordinal), written.Order(StringComparer.Ordinal), $"{type} file with {describingKey}");
			}
		}
	}

	[DataRow("light", "#1E1E1E", DisplayName = "LightFile")]
	[DataRow("dark", "#D4D4D4", DisplayName = "DarkFile")]
	[TestMethod]
	public void Read_ADescribedSurfaceThatTheFileGivesNoText_TakesTheTextOfTheKindOfTheFileSoNoSourceIsMixed(string type, string defaultText)
	{
		ColorTheme theme = Read(
			$$"""{ "type": "{{type}}", "colors": { "editor.foreground": "#FF00FF", "editorHoverWidget.background": "#336699" } }"""
		);

		Assert.IsTrue(ArgbColor.TryParse(defaultText, out ArgbColor expectedText));
		Assert.AreEqual(ArgbColor.FromRgb(0x33, 0x66, 0x99), theme.EditorColors["FeaturePopupChromeBackground"]);
		Assert.AreEqual(expectedText, theme.EditorColors["FeaturePopupChromeForeground"]);
		Assert.AreEqual(expectedText, theme.EditorColors["MarkdownRendererForeground"]);
	}

	[DataRow("#1E1E1E", ColorThemeKind.Dark, DisplayName = "DarkGrey")]
	[DataRow("#000000", ColorThemeKind.Dark, DisplayName = "Black")]
	[DataRow("#7F7F7F", ColorThemeKind.Dark, DisplayName = "JustBelowTheMiddle")]
	[DataRow("#808080", ColorThemeKind.Light, DisplayName = "JustAboveTheMiddle")]
	[DataRow("#FBF8F1", ColorThemeKind.Light, DisplayName = "WarmWhite")]
	[DataRow("#FFFF00", ColorThemeKind.Light, DisplayName = "BrightYellow")]
	[DataRow("#0000FF", ColorThemeKind.Dark, DisplayName = "PureBlue")]
	[TestMethod]
	public void Read_ABackgroundWithNoType_TakesTheKindThatItsLuminanceShows(string background, ColorThemeKind kind)
	{
		ColorTheme theme = Read($$"""{ "colors": { "editor.background": "{{background}}" } }""");
		Assert.AreEqual(kind, theme.Kind);
	}

	[TestMethod]
	public void Read_ATypeAndABackgroundThatDisagree_TakesTheType()
	{
		ColorTheme theme = Read("""{ "type": "dark", "colors": { "editor.background": "#FFFFFF" } }""");
		Assert.AreEqual(ColorThemeKind.Dark, theme.Kind);
	}

	[DataRow(ColorThemeKind.HighContrast, "dark", "#FFFFFF")]
	[DataRow(ColorThemeKind.Light, "dark", "#000000")]
	[DataRow(ColorThemeKind.HighContrastLight, null, "#000000")]
	[TestMethod]
	public void Read_AKindFromTheHost_WinsOverTheTypeAndTheBackground(ColorThemeKind kind, string? type, string background)
	{
		string typeMember = type is null ? string.Empty : "\"type\": \"" + type + "\", ";

		ColorThemeReadResult result = new ColorThemeReader().Read(
			$$"""{ {{typeMember}} "colors": { "editor.background": "{{background}}" } }""",
			kind: kind
		);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);
		Assert.AreEqual(kind, result.Theme.Kind);
	}

	[TestMethod]
	public void ReadFile_AKindFromTheHost_WinsOverTheFile()
	{
		using var directory = new TemporaryFolder("themes-");

		string path = Path.Combine(directory.Path, "light.json");

		File.WriteAllText(path, """{ "colors": { "editor.background": "#FFFFFF" } }""");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(path, ColorThemeKind.HighContrastLight);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);
		Assert.AreEqual(ColorThemeKind.HighContrastLight, result.Theme.Kind);
		Assert.AreEqual(ColorThemeKind.Light, new ColorThemeReader().ReadFile(path).Theme!.Kind);
	}

	[TestMethod]
	public void Read_EveryTheme_HoldsTheSameKeys()
	{
		ColorTheme dark = Read(DarkTheme);
		ColorTheme light = Read(DarkTheme.Replace("\"type\": \"dark\"", "\"type\": \"light\"", StringComparison.Ordinal));

		Assert.AreSequenceEqual([.. dark.EditorColors.Keys], [.. light.EditorColors.Keys], Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder);
		Assert.IsGreaterThan(30, dark.EditorColors.Count);
	}

	[TestMethod]
	public void Read_UnmappedColors_AreIgnoredAndLoggedOnceForTheFile()
	{
		var logger = new RecordingLogger();

		const string json =
			"""{ "colors": { "list.activeSelectionBackground": "#112233", "tab.activeBackground": "#445566", "editor.background": "#000000" } }""";

		ColorThemeReadResult result = new ColorThemeReader(logger).Read(json);

		Assert.IsTrue(result.Succeeded);
		Assert.HasCount(1, logger.Entries);
		Assert.AreEqual(5000, logger.Entries[0].EventId.Id);
		Assert.AreEqual(LogLevel.Information, logger.Entries[0].Level);

		Assert.Contains("2 colors", logger.Entries[0].Message);
		Assert.Contains("list.activeSelectionBackground, tab.activeBackground", logger.Entries[0].Message);
	}

	[TestMethod]
	public void Read_AnInvalidColor_IsIgnoredAndLogged()
	{
		var logger = new RecordingLogger();

		ColorThemeReadResult result = new ColorThemeReader(logger).Read("""{ "colors": { "editor.background": "red" } }""");

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(ArgbColor.FromRgb(0x1E, 0x1E, 0x1E), result.Theme.EditorColors["EditorSurfaceBackground"]);
		Assert.HasCount(1, logger.Entries);
		Assert.AreEqual(5001, logger.Entries[0].EventId.Id);
		Assert.AreEqual(LogLevel.Warning, logger.Entries[0].Level);
	}

	[TestMethod]
	public void Read_AMalformedFile_ReportsTheLineAndTheColumnOfTheFault()
	{
		const string json = "{\n\t\"name\": \"Broken\",\n\t\"colors\": {\n\t\t\"editor.background\" \"#000000\"\n\t}\n}";

		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Theme);
		Assert.AreEqual(4, result.Issue.LineNumber);
		Assert.AreEqual(23, result.Issue.ColumnNumber);
		Assert.IsNull(result.Issue.FilePath);
	}

	[TestMethod]
	public void Read_AColumnAfterAWideCharacter_CountsCharactersNotBytes()
	{
		// The character before the fault takes three bytes in UTF-8 and one UTF-16 code unit.
		const string json = "{ \"name\": \"€\" \"type\": \"dark\" }";

		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(1, result.Issue.LineNumber);
		Assert.AreEqual(json.IndexOf("\"type\"", StringComparison.Ordinal) + 1, result.Issue.ColumnNumber);
	}

	[DataRow("", DisplayName = "Empty")]
	[DataRow("   // only a comment", DisplayName = "OnlyAComment")]
	[DataRow("{ \"name\": ", DisplayName = "Truncated")]
	[DataRow("{} {}", DisplayName = "TwoValues")]
	[TestMethod]
	public void Read_NoJsonObject_ReportsAnIssueInsteadOfThrowing(string json)
	{
		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsFalse(result.Succeeded);
		Assert.IsGreaterThanOrEqualTo(1, result.Issue.LineNumber);
		Assert.IsGreaterThanOrEqualTo(1, result.Issue.ColumnNumber);
	}

	[DataRow("[]", 1, 1, DisplayName = "TheRootIsAnArray")]
	[DataRow("{ \"type\": \"sepia\" }", 1, 11, DisplayName = "UnknownType")]
	[DataRow("{ \"type\": 3 }", 1, 11, DisplayName = "TypeIsNotAString")]
	[DataRow("{\n\t\"colors\": []\n}", 2, 12, DisplayName = "ColorsIsNotAnObject")]
	[DataRow("{\n\t\"tokenColors\": \"./legacy.tmTheme\"\n}", 2, 17, DisplayName = "TokenColorsNamesAFile")]
	[DataRow("{\n\t\"tokenColors\": {}\n}", 2, 17, DisplayName = "TokenColorsIsNotAList")]
	[TestMethod]
	public void Read_AMemberOfTheWrongShape_ReportsTheValueThatIsWrong(string json, int line, int column)
	{
		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(line, result.Issue.LineNumber);
		Assert.AreEqual(column, result.Issue.ColumnNumber);
	}

	[TestMethod]
	public void Read_AnIncludeWithoutAFolder_ReportsTheIssueAtTheInclude()
	{
		ColorThemeReadResult result = new ColorThemeReader().Read("{\n\t\"include\": \"./base.json\"\n}");

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(2, result.Issue.LineNumber);
		Assert.AreEqual(13, result.Issue.ColumnNumber);
	}

	[TestMethod]
	public void Read_AnIncludeWithANullCharacter_ReportsTheIssueAtTheIncludeInsteadOfThrowing()
	{
		using var directory = new TemporaryFolder("themes-");

		ColorThemeReadResult result = new ColorThemeReader().Read("""{ "include": "./base\u0000.json" }""", directory.Path);

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(1, result.Issue.LineNumber);
		Assert.AreEqual(14, result.Issue.ColumnNumber);
		Assert.IsInstanceOfType<ArgumentException>(result.Issue.Exception);
	}

	[TestMethod]
	public void Read_AnIncludeWithAFolderThatIsNotFullyQualified_Throws()
		=> Assert.ThrowsExactly<ArgumentException>(() => new ColorThemeReader().Read("""{ "include": "./base.json" }""", "themes"));

	[TestMethod]
	public void Read_ANullText_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new ColorThemeReader().Read(null!));

	[TestMethod]
	public void ReadFile_ANullPath_Throws() => Assert.ThrowsExactly<ArgumentNullException>(() => new ColorThemeReader().ReadFile(null!));

	[TestMethod]
	public void ReadFile_AnEmptyPath_Throws() => Assert.ThrowsExactly<ArgumentException>(() => new ColorThemeReader().ReadFile(string.Empty));

	[TestMethod]
	public void Read_AnIncludeWithAFolder_ResolvesTheFileInIt()
	{
		using var directory = new TemporaryFolder("themes-");
		File.WriteAllText(directory.GetFilePath("base.json"), """{ "colors": { "editor.foreground": "#ABCDEF" } }""");

		ColorThemeReadResult result = new ColorThemeReader().Read("""{ "include": "./base.json" }""", directory.Path);

		Assert.IsTrue(result.Succeeded);
		Assert.AreEqual(ArgbColor.FromRgb(0xAB, 0xCD, 0xEF), result.Theme.EditorColors["EditorSurfaceForeground"]);
	}

	[TestMethod]
	public void ReadFile_AnInclude_MergesTheColorsAndTheRulesWithTheIncludingFileLast()
	{
		using var directory = new TemporaryFolder("themes-");

		File.WriteAllText(
			directory.GetFilePath("base.json"),

			"""
			{
				"type": "light",
				"name": "Base",
				"colors": { "editor.background": "#FAFAFA", "editor.foreground": "#222222" },
				"tokenColors": [ { "scope": "comment", "settings": { "foreground": "#999999" } } ],
				"semanticTokenColors": { "function": "#111111" }
			}
			"""
		);

		File.WriteAllText(
			directory.GetFilePath("child.json"),

			"""
			{
				"include": "./base.json",
				"colors": { "editor.foreground": "#333333" },
				"tokenColors": [ { "scope": "comment", "settings": { "foreground": "#AAAAAA" } } ],
				"semanticTokenColors": { "function": "#222222" }
			}
			"""
		);

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("child.json"));

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		ColorTheme theme = result.Theme;

		Assert.AreEqual("Base", theme.Name, "The including file names no theme, so the name of the included file stays.");
		Assert.AreEqual(ColorThemeKind.Light, theme.Kind, "The including file names no type, so the included type stays.");
		Assert.AreEqual(ArgbColor.FromRgb(0xFA, 0xFA, 0xFA), theme.EditorColors["EditorSurfaceBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x33, 0x33, 0x33), theme.EditorColors["EditorSurfaceForeground"]);
		Assert.HasCount(2, theme.TokenTheme.Rules);
		Assert.AreEqual("#999999", theme.TokenTheme.Rules[0].Foreground);
		Assert.AreEqual("#AAAAAA", theme.TokenTheme.Rules[1].Foreground);

		Assert.AreEqual(ArgbColor.FromRgb(0x22, 0x22, 0x22), theme.SemanticTokenStyles.Resolve("function").Foreground);
	}

	[TestMethod]
	public async Task ReadFileAsync_AnInclude_ReadsTheSameThemeAsReadFile()
	{
		using var directory = new TemporaryFolder("themes-");

		File.WriteAllText(
			directory.GetFilePath("base.json"),
			"""{ "name": "Base", "type": "light", "colors": { "editor.background": "#FAFAFA", "editor.foreground": "#222222" } }"""
		);

		File.WriteAllText(directory.GetFilePath("child.json"), """{ "include": "./base.json", "colors": { "editor.foreground": "#333333" } }""");

		var reader = new ColorThemeReader();
		ColorThemeReadResult synchronous = reader.ReadFile(directory.GetFilePath("child.json"));
		ColorThemeReadResult asynchronous = await reader.ReadFileAsync(directory.GetFilePath("child.json"));

		Assert.IsTrue(synchronous.Succeeded, synchronous.Issue?.Message);
		Assert.IsTrue(asynchronous.Succeeded, asynchronous.Issue?.Message);
		Assert.AreEqual(synchronous.Theme.Name, asynchronous.Theme.Name);
		Assert.AreEqual(synchronous.Theme.Kind, asynchronous.Theme.Kind);
		Assert.AreEqual(ArgbColor.FromRgb(0x33, 0x33, 0x33), asynchronous.Theme.EditorColors["EditorSurfaceForeground"]);
		CollectionAssert.AreEquivalent(synchronous.Theme.EditorColors.ToList(), asynchronous.Theme.EditorColors.ToList());
	}

	[TestMethod]
	public async Task ReadFileAsync_AMissingFileAndAMissingInclude_ReportTheIssueWithTheException()
	{
		using var directory = new TemporaryFolder("themes-");
		string childPath = directory.GetFilePath("child.json");
		File.WriteAllText(childPath, "{\n\t\"include\": \"./gone.json\"\n}");

		ColorThemeReadResult missing = await new ColorThemeReader().ReadFileAsync(directory.GetFilePath("missing.json"));
		ColorThemeReadResult include = await new ColorThemeReader().ReadFileAsync(childPath);

		Assert.IsFalse(missing.Succeeded);
		Assert.AreEqual(1, missing.Issue.LineNumber);
		Assert.IsInstanceOfType<IOException>(missing.Issue.Exception);

		Assert.IsFalse(include.Succeeded);
		Assert.AreEqual(childPath, include.Issue.FilePath);
		Assert.AreEqual(2, include.Issue.LineNumber);
		Assert.IsInstanceOfType<IOException>(include.Issue.Exception);
	}

	[TestMethod]
	public async Task ReadFileAsync_ACanceledToken_ThrowsOperationCanceled()
	{
		using var directory = new TemporaryFolder("themes-");
		File.WriteAllText(directory.GetFilePath("theme.json"), "{}");

		using var source = new CancellationTokenSource();
		await source.CancelAsync();

		await Assert.ThrowsAsync<OperationCanceledException>(
			() => new ColorThemeReader().ReadFileAsync(directory.GetFilePath("theme.json"), cancellationToken: source.Token)
		);
	}

	[TestMethod]
	public async Task ReadFileAsync_ANullPath_Throws()
		=> await Assert.ThrowsExactlyAsync<ArgumentNullException>(() => new ColorThemeReader().ReadFileAsync(null!));

	[TestMethod]
	public void ReadFile_AnIncludeWhereBothFilesSetColors_KeepsTheIncludingFileInTheWorkbenchColors()
	{
		using var directory = new TemporaryFolder("themes-");

		File.WriteAllText(
			directory.GetFilePath("base.json"),
			"""{ "colors": { "list.hoverBackground": "#111111", "list.activeSelectionBackground": "#222222", "editor.foreground": "#222222" } }"""
		);

		File.WriteAllText(
			directory.GetFilePath("child.json"),
			"""{ "include": "./base.json", "colors": { "list.hoverBackground": "#333333", "editor.foreground": "#444444" } }"""
		);

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("child.json"));

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		IReadOnlyDictionary<string, ArgbColor> workbench = result.Theme.WorkbenchColors;

		Assert.AreEqual(ArgbColor.FromRgb(0x33, 0x33, 0x33), workbench["list.hoverBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x22, 0x22, 0x22), workbench["list.activeSelectionBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x44, 0x44, 0x44), workbench["editor.foreground"]);
		Assert.HasCount(3, workbench);
	}

	[TestMethod]
	public void Read_ATranslucentWorkbenchColor_KeepsItsAlphaAndIsNotComposed()
	{
		ColorTheme theme = Read("""{ "colors": { "editor.background": "#101820", "list.hoverBackground": "#FFFFFF1A" } }""");

		Assert.AreEqual(new ArgbColor(A: 0x1A, R: 0xFF, G: 0xFF, B: 0xFF), theme.WorkbenchColors["list.hoverBackground"]);
		Assert.AreEqual(ArgbColor.FromRgb(0x10, 0x18, 0x20), theme.WorkbenchColors["editor.background"]);
	}

	[TestMethod]
	public void Read_AKeyNoEditorSurfaceReads_IsInTheWorkbenchColorsAndNotInTheEditorColors()
	{
		ColorTheme theme = Read("""{ "colors": { "list.hoverBackground": "#112233", "editor.foreground": "#E0E0E0" } }""");

		Assert.AreEqual(ArgbColor.FromRgb(0x11, 0x22, 0x33), theme.WorkbenchColors["list.hoverBackground"]);
		Assert.IsFalse(theme.EditorColors.ContainsKey("list.hoverBackground"));
		Assert.IsTrue(theme.WorkbenchColors.ContainsKey("editor.foreground"));
	}

	[TestMethod]
	public void Read_AWorkbenchColorThatIsNoColor_IsLeftOut()
	{
		ColorTheme theme = Read("""{ "colors": { "list.hoverBackground": "red", "list.focusBackground": "#112233", "editor.foreground": "nonsense" } }""");

		Assert.HasCount(1, theme.WorkbenchColors);
		Assert.IsTrue(theme.WorkbenchColors.ContainsKey("list.focusBackground"));
	}

	[TestMethod]
	public void ColorTheme_ABuiltByHandTheme_HasNoWorkbenchColors()
	{
		var theme = new ColorTheme("Hand", ColorThemeKind.Dark, new TextMateTokenTheme(), SemanticTokenStyleSet.Empty, new Dictionary<string, ArgbColor>());

		Assert.IsNotNull(theme.WorkbenchColors);
		Assert.IsEmpty(theme.WorkbenchColors);
		Assert.AreSame(theme.WorkbenchColors, new ColorTheme("Other", ColorThemeKind.Light, theme.TokenTheme, theme.SemanticTokenStyles, theme.EditorColors).WorkbenchColors);
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = theme with { WorkbenchColors = null! });
	}

	[TestMethod]
	public void ReadFile_ATheme_TakesItsNameFromTheFileWhenItHasNone()
	{
		using var directory = new TemporaryFolder("themes-");
		File.WriteAllText(directory.GetFilePath("solarized-dusk.json"), "{}");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("solarized-dusk.json"));

		Assert.AreEqual("solarized-dusk", result.Theme?.Name);
	}

	[TestMethod]
	public void ReadFile_AFileWithAByteOrderMark_ReadsTheTheme()
	{
		using var directory = new TemporaryFolder("themes-");

		File.WriteAllText(
			directory.GetFilePath("bom.json"),
			"""{ "name": "Marked" }""",
			new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: true)
		);

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("bom.json"));

		Assert.AreEqual("Marked", result.Theme?.Name);
	}

	[TestMethod]
	public void ReadFile_AMissingFile_ReportsAnIssueAtTheStartOfTheFile()
	{
		using var directory = new TemporaryFolder("themes-");
		string path = directory.GetFilePath("missing.json");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(path);

		Assert.IsFalse(result.Succeeded);
		ColorThemeIssue issue = result.Issue;

		Assert.AreEqual(path, issue.FilePath);
		Assert.AreEqual(1, result.Issue.LineNumber);
		Assert.AreEqual(1, result.Issue.ColumnNumber);
		Assert.IsInstanceOfType<IOException>(issue.Exception);
		Assert.Contains(issue.Exception.Message, issue.Message);
	}

	[TestMethod]
	public void ReadFile_AMissingInclude_ReportsTheIssueAtTheInclude()
	{
		using var directory = new TemporaryFolder("themes-");
		string path = directory.GetFilePath("child.json");
		File.WriteAllText(path, "{\n\t\"include\": \"./gone.json\"\n}");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(path);

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(path, result.Issue.FilePath);
		Assert.AreEqual(2, result.Issue.LineNumber);
		Assert.AreEqual(13, result.Issue.ColumnNumber);

		Assert.Contains("gone.json", result.Issue.Message);
		Assert.IsInstanceOfType<IOException>(result.Issue.Exception);
	}

	[TestMethod]
	public void Read_AFaultOfTheText_CarriesNoException()
	{
		ColorThemeReadResult result = new ColorThemeReader().Read("{ \"colors\": ,, }");

		Assert.IsFalse(result.Succeeded);
		Assert.IsNull(result.Issue.Exception);
	}

	[TestMethod]
	public void ReadFile_AFaultInAnIncludedFile_ReportsThatFileAndPlace()
	{
		using var directory = new TemporaryFolder("themes-");

		string basePath = directory.GetFilePath("base.json");

		File.WriteAllText(basePath, "{\n\t\"colors\": {\n\t\t\"editor.background\": \"#000000\",,\n\t}\n}");
		File.WriteAllText(directory.GetFilePath("child.json"), """{ "include": "./base.json" }""");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("child.json"));

		Assert.IsFalse(result.Succeeded);
		Assert.AreEqual(basePath, result.Issue.FilePath);
		Assert.AreEqual(3, result.Issue.LineNumber);
	}

	[TestMethod]
	public void ReadFile_IncludesThatLeadBack_ReportAnIssueInsteadOfLooping()
	{
		using var directory = new TemporaryFolder("themes-");

		File.WriteAllText(directory.GetFilePath("a.json"), """{ "include": "./b.json" }""");
		File.WriteAllText(directory.GetFilePath("b.json"), """{ "include": "./a.json" }""");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("a.json"));

		Assert.IsFalse(result.Succeeded);
		Assert.Contains("leads back", result.Issue.Message);
		Assert.AreEqual(directory.GetFilePath("b.json"), result.Issue.FilePath);
	}

	[TestMethod]
	public void ReadFile_TheSameFileIncludedTwiceInAChain_IsNotACycle()
	{
		using var directory = new TemporaryFolder("themes-");

		File.WriteAllText(directory.GetFilePath("leaf.json"), """{ "colors": { "editor.foreground": "#010203" } }""");
		File.WriteAllText(directory.GetFilePath("middle.json"), """{ "include": "./leaf.json" }""");
		File.WriteAllText(directory.GetFilePath("top.json"), """{ "include": "./middle.json" }""");

		ColorThemeReadResult result = new ColorThemeReader().ReadFile(directory.GetFilePath("top.json"));

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);
		Assert.AreEqual(ArgbColor.FromRgb(1, 2, 3), result.Theme.EditorColors["EditorSurfaceForeground"]);
	}
}
