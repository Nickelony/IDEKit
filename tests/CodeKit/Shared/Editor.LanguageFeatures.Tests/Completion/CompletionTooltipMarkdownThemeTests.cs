using Nickelony.CodeKit.LanguageFeatures.Completion;
using Nickelony.CodeKit.LanguageFeatures.Controllers.Completion;
using Nickelony.CodeKit.LanguageFeatures.Hover;
using Nickelony.CodeKit.LanguageFeatures.Markup;
using Nickelony.CodeKit.Text;
using Nickelony.CodeKit.ColorThemes;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.LogicalTree;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using AvaloniaEdit.CodeCompletion;
using Nickelony.CodeKit.Editor.Avalonia.Themes;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Completion;
using Nickelony.CodeKit.LanguageFeatures.Avalonia.Hover;
using Nickelony.CodeKit.Markdown.Avalonia;
using static Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests.CompletionTestHelpers;
using UIElement = Avalonia.Controls.Control;

namespace Nickelony.CodeKit.LanguageFeatures.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit.CodeCompletion;
using Nickelony.CodeKit.Editor.Wpf.Themes;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Completion;
using Nickelony.CodeKit.LanguageFeatures.Wpf.Hover;
using Nickelony.CodeKit.Markdown.Wpf;
using static Nickelony.CodeKit.LanguageFeatures.Wpf.Tests.CompletionTestHelpers;
using FlowDocument = System.Windows.Documents.FlowDocument;
using Hyperlink = System.Windows.Documents.Hyperlink;
using InlineUIContainer = System.Windows.Documents.InlineUIContainer;
using Run = System.Windows.Documents.Run;

namespace Nickelony.CodeKit.LanguageFeatures.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the pairing of the Markdown text with the background of the popup that shows it: the hover and the completion tooltip each draw the
/// rendered documentation, and a theme file that describes one of the two surfaces must leave the other readable, on a Light and on a Dark host.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class CompletionTooltipMarkdownThemeTests
{
	// The ratio that the Web Content Accessibility Guidelines ask of body text.
	private const double MinimumContrast = 4.5;

	// The ratio that the guidelines ask of the text of a link and of secondary text, which the theme blends toward its surface.
	private const double MinimumAccentContrast = 3.0;

	private const string Documentation = "**Formats** its arguments, as `string.format` does, see [the manual](https://example.com) ![diagram](diagram.png).";

	// Each file has the shape of a theme that ships with a host: which of the two surfaces it names, and the colors it pairs.
	private static readonly (string Name, string Json)[] s_themes =
	[
		(
			"hover foreground and background only, light text (dark theme)",
			"""
			{ "type": "dark", "colors": { "editor.background": "#1E1E1E", "editorHoverWidget.background": "#252526", "editorHoverWidget.foreground": "#DCDCDC" } }
			"""
		),
		(
			"hover foreground and background only, dark text (light theme)",
			"""
			{ "type": "light", "colors": { "editor.background": "#FFFFFF", "editorHoverWidget.background": "#F3F3F3", "editorHoverWidget.foreground": "#1E1E1E" } }
			"""
		),
		(
			"hover foreground only",
			"""
			{ "type": "dark", "colors": { "editor.background": "#272822", "editorHoverWidget.foreground": "#F8F8F2" } }
			"""
		),
		(
			"hover and suggest widget of a dark theme",
			"""
			{
				"type": "dark",
				"colors": {
					"editor.background": "#272822",
					"editorHoverWidget.background": "#3E3D32",
					"editorHoverWidget.foreground": "#F8F8F2",
					"editorSuggestWidget.background": "#1B1C18",
					"editorSuggestWidget.foreground": "#F8F8F2",
					"editorSuggestWidget.border": "#75715E",
				},
			}
			"""
		),
		(
			"hover and suggest widget of a light theme",
			"""
			{
				"type": "light",
				"colors": {
					"editor.background": "#FFFFFF",
					"editorHoverWidget.background": "#FFFFE1",
					"editorHoverWidget.foreground": "#000000",
					"editorSuggestWidget.background": "#F5F5F5",
					"editorSuggestWidget.foreground": "#000000",
				},
			}
			"""
		),
		(
			"suggest widget only",
			"""
			{ "type": "light", "colors": { "editor.background": "#FFFFFF", "editorSuggestWidget.background": "#EEEEEE", "editorSuggestWidget.foreground": "#202020" } }
			"""
		),
		(
			"code block background only (describes the hover)",
			"""
			{ "type": "dark", "colors": { "editor.background": "#1F1F1F", "textCodeBlock.background": "#0A0A0A" } }
			"""
		),
		(
			"no popup key",
			"""
			{ "type": "dark", "colors": { "editor.background": "#1F1F1F", "editor.foreground": "#CCCCCC" } }
			"""
		),
	];

	private static double LuminanceOf(object? brush)
	{
#if AVALONIA
		Color color = ((ISolidColorBrush)brush!).Color;
#else
		Color color = ((SolidColorBrush)brush!).Color;
#endif

		static double Linear(byte channel)
		{
			double value = channel / 255.0;

			return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
		}

		return (0.2126 * Linear(color.R)) + (0.7152 * Linear(color.G)) + (0.0722 * Linear(color.B));
	}

	// The contrast ratio of two opaque colors, from their relative luminance.
	private static double ContrastRatio(object? text, object? background)
	{
		double first = LuminanceOf(text);
		double second = LuminanceOf(background);

		return (Math.Max(first, second) + 0.05) / (Math.Min(first, second) + 0.05);
	}

	// The colors that the rendered Markdown gives the kinds of text of the documentation.
	private sealed record MarkdownColors(object? Text, object? Link, object? CodeText, object? CodeBackground, object? Muted);

	private static MarkdownColors ColorsOf(UIElement content)
	{
#if AVALONIA
		List<ILogical> descendants = [.. content.GetLogicalDescendants()];

		TextBlock body = descendants.OfType<TextBlock>().First();
		TextBlock link = descendants.OfType<TextBlock>().First(text => TextOf(text) == "the manual");
		TextBlock code = descendants.OfType<TextBlock>().First(text => TextOf(text) == "string.format");
		Border chip = descendants.OfType<Border>().First(border => ReferenceEquals(border.Child, code));
		Run muted = descendants.OfType<Run>().First(run => run.Text is { } text && text.Contains("diagram", StringComparison.OrdinalIgnoreCase));

		return new MarkdownColors(body.Foreground, link.Foreground, code.Foreground, chip.Background, muted.Foreground);
#else
		FlowDocument document = ((FlowDocumentScrollViewer)content).Document;
		List<object> descendants = [.. Descendants(document)];

		Hyperlink link = descendants.OfType<Hyperlink>().First();
		TextBlock code = descendants.OfType<TextBlock>().First(text => text.Text == "string.format");
		Border chip = descendants.OfType<Border>().First(border => ReferenceEquals(border.Child, code));
		Run muted = descendants.OfType<Run>().First(run => run.Text.Contains("diagram", StringComparison.OrdinalIgnoreCase));

		return new MarkdownColors(document.Foreground, link.Foreground, code.Foreground, chip.Background, muted.Foreground);
#endif
	}

#if AVALONIA
	private static string TextOf(TextBlock text) => text.Text ?? string.Concat(text.Inlines?.OfType<Run>().Select(run => run.Text) ?? []);
#else
	private static IEnumerable<object> Descendants(object parent)
	{
		if (parent is not DependencyObject element)
			yield break;

		foreach (object child in LogicalTreeHelper.GetChildren(element))
		{
			yield return child;

			foreach (object descendant in Descendants(child))
				yield return descendant;
		}

		// The chip of an inline code span is a container that holds a visual child, which no logical walk of the document reaches.
		if (element is InlineUIContainer { Child: { } chip })
		{
			yield return chip;

			foreach (object descendant in Descendants(chip))
				yield return descendant;
		}
	}
#endif

	// Names each pairing of the rendered Markdown that falls below the contrast it needs, so one failure lists every unreadable pair.
	private static IEnumerable<string> Unreadable(MarkdownColors colors, object? background)
	{
		if (ContrastRatio(colors.Text, background) < MinimumContrast)
			yield return $"body text {ContrastRatio(colors.Text, background):0.0}:1";

		if (ContrastRatio(colors.Link, background) < MinimumAccentContrast)
			yield return $"link {ContrastRatio(colors.Link, background):0.0}:1";

		if (ContrastRatio(colors.Muted, background) < MinimumAccentContrast)
			yield return $"muted text {ContrastRatio(colors.Muted, background):0.0}:1";

		if (ContrastRatio(colors.CodeText, colors.CodeBackground) < MinimumContrast)
			yield return $"inline code over its chip {ContrastRatio(colors.CodeText, colors.CodeBackground):0.0}:1";
	}

	private static void UseVariant(HostWindow window, bool isDark)
	{
		if (!isDark)
			return;

#if AVALONIA
		window.RequestedThemeVariant = ThemeVariant.Dark;
		TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = LanguageFeaturesResourceKeys.DarkThemeUri });
		window.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = MarkdownResourceKeys.DarkThemeUri });
		TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif
	}

	private static IDisposable ApplyTheme(HostWindow window, string json)
	{
		ColorThemeReadResult result = new ColorThemeReader().Read(json);

		Assert.IsTrue(result.Succeeded, result.Issue?.Message);

		return EditorThemeColorApplier.Apply(window.Resources, result.Theme!.Colors);
	}

	// The colors of the rendered hover and the background of the frame that holds it.
	private static (MarkdownColors Colors, object? Background) MeasureHover(string themeJson, bool isDark)
	{
		using var host = new PopupTestHost("first line");

		UseVariant(host.Window, isDark);

		using IDisposable theme = ApplyTheme(host.Window, themeJson);
		UIElement? content = null;

		using var presenter = new HoverPresenter(
			host.Editor.TextArea,
			(_, _) => content = MarkdownRenderer.CreateContent(Documentation)
		);

		presenter.Show(new HoverInformation("hover"), null, 0);

		return (ColorsOf(content!), presenter.Popup.Chrome.Background);
	}

	// The colors of the rendered documentation in the completion tooltip and the background of the tooltip.
	private static (MarkdownColors Colors, object? Background) MeasureCompletion(string themeJson, bool isDark)
	{
		var hooks = new CompletionPresenterHooks { BuildMarkdownContent = markdown => MarkdownRenderer.CreateContent(markdown) };

		(CompletionController Controller, CompletionPopupPresenter Presenter, HostWindow HostWindow, CompletionPresenter Completion) hosted =
			CreateHostedController(hooks: hooks);

		using (hosted.HostWindow)
		{
			using (hosted.Completion)
			{
				using (hosted.Controller)
				{
					UseVariant(hosted.HostWindow, isDark);

					using IDisposable theme = ApplyTheme(hosted.HostWindow, themeJson);

					var item = new CompletionItemAdapter(new CompletionItem("format") { Documentation = new MarkupContent(Documentation, MarkupKind.Markdown) });

					Assert.IsTrue(hosted.Completion.OpenOrRefresh([item], TextRange.FromBounds(0, 0)));

					CompletionPopup popup = hosted.Presenter.ActivePopup ?? throw new InvalidOperationException("The completion popup was not tracked.");

					CompletionPresenterTestHelpers.SelectItem(popup, "format");
					PumpPastTooltipDebounce(hosted.Completion);

					ToolTip tooltip = GetCompletionTooltip(popup);

					Assert.IsInstanceOfType<UIElement>(tooltip.Content, "The tooltip shows the rendered Markdown.");

					return (ColorsOf((UIElement)tooltip.Content!), tooltip.Background);
				}
			}
		}
	}

	[TestMethod]
	public void CompletionTooltip_RenderedMarkdown_TextLinkCodeAndMutedTextContrastWithTheirBackgroundsForEveryThemeOnALightAndADarkHost()
	{
		List<string> failures = [];

		foreach ((string name, string json) in s_themes)
		{
			foreach (bool isDark in new[] { false, true })
			{
				(MarkdownColors colors, object? background) = MeasureCompletion(json, isDark);

				foreach (string reading in Unreadable(colors, background))
					failures.Add($"{name} on a {(isDark ? "Dark" : "Light")} host: {reading}");
			}
		}

		Assert.IsEmpty(failures, "The Markdown of the completion tooltip must pair with its background: " + string.Join("; ", failures));
	}

	[TestMethod]
	public void Hover_RenderedMarkdown_TextLinkCodeAndMutedTextContrastWithTheirBackgroundsForEveryThemeOnALightAndADarkHost()
	{
		List<string> failures = [];

		foreach ((string name, string json) in s_themes)
		{
			foreach (bool isDark in new[] { false, true })
			{
				(MarkdownColors colors, object? background) = MeasureHover(json, isDark);

				foreach (string reading in Unreadable(colors, background))
					failures.Add($"{name} on a {(isDark ? "Dark" : "Light")} host: {reading}");
			}
		}

		Assert.IsEmpty(failures, "The Markdown of the hover must pair with its background: " + string.Join("; ", failures));
	}
}
