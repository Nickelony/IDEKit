using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The WPF and Avalonia editor bindings, the WPF and Avalonia key-binding adapters, and the WPF and Avalonia
/// quick-pick windows declare the same public type and member names, so a feature that exists in one exists in the other. The comparison reads
/// names from the public API baselines, not signatures, which differ by the toolkit types and, for a key-binding adapter, by an options parameter
/// that only one side takes.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class BindingParityGuardTests
{
	private const string Guard = nameof(BindingParityGuardTests);
	private const string WpfSide = "Wpf";
	private const string AvaloniaSide = "Avalonia";

	private static readonly string[] s_modifiers =
	[
		"static",
		"const",
		"abstract",
		"virtual",
		"override",
		"sealed",
		"readonly",
		"new",
		"extern",
		"unsafe",
	];

	// The twin packages: the label of the pair, the WPF package and the Avalonia package, whose names differ in the last segment only.
	private static readonly (string Label, string WpfPackage, string AvaloniaPackage)[] s_pairs =
	[
		("Editor", "Nickelony.CodeKit.Editor.Wpf", "Nickelony.CodeKit.Editor.Avalonia"),
		("LanguageFeatures", "Nickelony.CodeKit.LanguageFeatures.Wpf", "Nickelony.CodeKit.LanguageFeatures.Avalonia"),
		("Markdown", "Nickelony.CodeKit.Markdown.Wpf", "Nickelony.CodeKit.Markdown.Avalonia"),
		("TextMate", "Nickelony.CodeKit.TextMate.Wpf", "Nickelony.CodeKit.TextMate.Avalonia"),
		("KeyBindings", "Nickelony.Toolkit.KeyBindings.Wpf", "Nickelony.Toolkit.KeyBindings.Avalonia"),
		("QuickPick", "Nickelony.Toolkit.QuickPick.Wpf", "Nickelony.Toolkit.QuickPick.Avalonia"),
	];

	// A name only one binding declares, keyed "{package}: {binding} only: {name below the namespace of the WPF package}". An entry for a type or a namespace
	// covers every member below it.
	private static readonly AllowList s_differences = new(
		"parity differences",

		(
			"KeyBindings: Wpf only: KeyBindingDispatcherExtensions.HandleMouseDown",
			"WPF names the event MouseDown and Avalonia names it PointerPressed, so each adapter handles the press by its toolkit's name: HandlePointerPressed in the Avalonia package."
		),

		(
			"KeyBindings: Wpf only: MouseButtonEventArgsExtensions",
			"The event that carries a mouse press is MouseButtonEventArgs in WPF and PointerPressedEventArgs in Avalonia, so the two conversion holders carry the toolkit's name."
		),

		(
			"KeyBindings: Avalonia only: KeyBindingDispatcherExtensions.HandlePointerPressed",
			"Avalonia names the event PointerPressed and WPF names it MouseDown: HandleMouseDown in the WPF package."
		),

		(
			"KeyBindings: Avalonia only: PointerPressedEventArgsExtensions",
			"The event that carries a pointer press is PointerPressedEventArgs in Avalonia and MouseButtonEventArgs in WPF, so the two conversion holders carry the toolkit's name."
		),

		(
			"KeyBindings: Avalonia only: KeyRepeatGate",
			"Avalonia reports no auto-repeat flag, so the adapter tracks held keys; WPF reads KeyEventArgs.IsRepeat."
		),

		(
			"KeyBindings: Wpf only: KeyDownHandlingOptions.IgnoreAutoRepeat",
			"WPF reports an auto-repeat flag and ignores repeats through this option; the Avalonia adapter ignores repeats through KeyRepeatGate."
		),

		(
			"KeyBindings: Wpf only: KeyChordRecorderExtensions",
			"Feeds a WPF key-down event, whose auto-repeat flag and keyboard device it reads, to the recorder; the Avalonia adapter ships no capture helper."
		),

		(
			"KeyBindings: Wpf only: KeyGestureDisplayTextFormatter",
			"Renders through the WPF key-gesture converter; the Avalonia adapter ships no formatter."
		),

		(
			"KeyBindings: Wpf only: KeyCodeConversion.ToWpfKey",
			"Only the WPF gesture formatter converts a key code to the toolkit's key type; the Avalonia adapter ships no formatter."
		),

		(
			"KeyBindings: Wpf only: KeyCodeConversion.ToWpfModifierKeys",
			"Only the WPF gesture formatter converts modifiers to the toolkit's modifier type; the Avalonia adapter ships no formatter."
		),

		("QuickPick: Wpf only: QuickPickBox.CornerRadius.get", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("QuickPick: Wpf only: QuickPickBox.CornerRadius.set", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("QuickPick: Wpf only: QuickPickBox.CornerRadiusProperty", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("QuickPick: Wpf only: QuickPickBox.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("QuickPick: Wpf only: QuickPickResourceKeys.DarkThemeUri.get", "A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."),
		("QuickPick: Wpf only: QuickPickResourceKeys.LightThemeUri.get", "A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."),
		("QuickPick: Avalonia only: QuickPickResourceKeys.ThemeUri.get", "An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.Close", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.Closed", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.CompletionList.get", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.EndOffset.get", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.IsOpen.get", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.StartOffset.get", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.TextArea.get", "Avalonia shows the popup of AvaloniaEdit's own window."),
		("LanguageFeatures: Wpf only: Completion.CompletionPopup.Tooltip.get", "Avalonia shows the popup of AvaloniaEdit's own window."),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresenter.CancelTooltipUpdate",
			"The tooltip pipeline is WPF only; the Avalonia binding has no tooltip update to cancel."
		),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresenterHooks.BuildMarkdownContent",
			"The tooltip pipeline is WPF only; the Avalonia binding has no tooltip to fill with rendered Markdown."
		),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresenterHooks.ConfigureTooltip",
			"The tooltip pipeline is WPF only; the Avalonia binding has no tooltip to configure."
		),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresenterHooks.ResolveDescriptionAsync",
			"The tooltip pipeline is WPF only; the Avalonia binding shows no tooltip to fill."
		),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresentationOptions.TooltipResolveDelay",
			"The tooltip pipeline is WPF only; the Avalonia binding has no tooltip update to delay."
		),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresentationOptions.TooltipPlacement",
			"The tooltip pipeline is WPF only; the Avalonia binding has no tooltip to place."
		),

		(
			"LanguageFeatures: Wpf only: Completion.CompletionPresentationOptions.TooltipHorizontalOffset",
			"The tooltip pipeline is WPF only; the Avalonia binding has no tooltip to place."
		),

		("Editor: Wpf only: EditorResourceKeys.DarkThemeUri.get", "A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."),
		("Editor: Wpf only: EditorResourceKeys.LightThemeUri.get", "A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."),
		("Editor: Avalonia only: EditorResourceKeys.ThemeUri.get", "An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."),
		("Editor: Wpf only: EditorResourceKeys.EditorSurfaceStyle.get", "WPF applies a keyed style to the editor, and Avalonia selects the style class that EditorSurface.ApplyStyle adds."),
		("Editor: Wpf only: EditorResourceKeys.EditorSurfaceTextAreaStyle.get", "WPF applies a keyed style to the text area, and Avalonia selects the same style class."),
		("Editor: Wpf only: EditorResourceKeys.EditorSurfaceTextViewStyle.get", "WPF applies a keyed style to the text view, and Avalonia selects the same style class."),
		("Editor: Wpf only: EditorResourceKeys.EditorSurfaceSelectionForeground.get", "Only the WPF Classic dictionary recolors the selected text, and the Avalonia binding keeps the syntax colors in every variant."),
		("Editor: Avalonia only: EditorResourceKeys.EditorSurfaceStyleClass.get", "Avalonia selects a style class that the code creating the editor adds, and WPF applies keyed styles."),
		("Editor: Wpf only: FindReplace.FindBar.CornerRadius.get", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("Editor: Wpf only: FindReplace.FindBar.CornerRadius.set", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("Editor: Wpf only: FindReplace.FindBar.CornerRadiusProperty", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("Editor: Avalonia only: FindReplace.FindBar.OnAttachedToVisualTree", "Avalonia reports a missing template when the control is attached, and a WPF control finds its theme in the assembly."),
		("Editor: Wpf only: Diff.DiffPanel.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("Editor: Wpf only: Diff.MergePanel.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.DarkThemeUri.get", "A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.LightThemeUri.get", "A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."),
		("LanguageFeatures: Avalonia only: LanguageFeaturesResourceKeys.ThemeUri.get", "An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterTooltipBackground.get", "AvaloniaEdit builds no completion tooltip, so only the WPF theme has a key for it."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterTooltipBorderBrush.get", "AvaloniaEdit builds no completion tooltip, so only the WPF theme has a key for it."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterTooltipBorderThickness.get", "AvaloniaEdit builds no completion tooltip, so only the WPF theme has a key for it."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterTooltipForeground.get", "AvaloniaEdit builds no completion tooltip, so only the WPF theme has a key for it."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterTooltipPadding.get", "AvaloniaEdit builds no completion tooltip, so only the WPF theme has a key for it."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterTooltipStyle.get", "AvaloniaEdit builds no completion tooltip, so only the WPF theme has a key for it."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CompletionPresenterWindowStyle.get", "WPF applies a keyed style to the frame of the completion window, and Avalonia selects the style class that the presenter adds."),
		("LanguageFeatures: Avalonia only: LanguageFeaturesResourceKeys.CompletionPresenterWindowStyleClass.get", "Avalonia selects a style class that the presenter adds to the completion list, and WPF applies a keyed style."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.CodeActionPresenterMenuStyle.get", "WPF applies a keyed style to the code-action menu, and Avalonia selects the style class that the presenter adds."),
		("LanguageFeatures: Avalonia only: LanguageFeaturesResourceKeys.CodeActionPresenterMenuStyleClass.get", "Avalonia selects a style class that the presenter adds to the menu, and WPF applies a keyed style."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.BreadcrumbBarSegmentStyle.get", "WPF applies a keyed style to each segment, and Avalonia selects the style class that the bar adds."),
		("LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.BreadcrumbBarMenuStyle.get", "WPF applies a keyed style to the list of the siblings, and Avalonia selects the style class that the bar adds."),
		("LanguageFeatures: Avalonia only: LanguageFeaturesResourceKeys.BreadcrumbBarSegmentStyleClass.get", "Avalonia selects a style class that the bar adds to each segment, and WPF applies a keyed style."),
		("LanguageFeatures: Avalonia only: LanguageFeaturesResourceKeys.BreadcrumbBarMenuStyleClass.get", "Avalonia selects a style class that the bar adds to the list of the siblings, and WPF applies a keyed style."),
		("LanguageFeatures: Wpf only: Breadcrumbs.BreadcrumbBar.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("LanguageFeatures: Wpf only: StickyScroll.StickyScrollStrip.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("LanguageFeatures: Wpf only: FeaturePopupChrome.CornerRadius.get", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("LanguageFeatures: Wpf only: FeaturePopupChrome.CornerRadius.set", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("LanguageFeatures: Wpf only: FeaturePopupChrome.CornerRadiusProperty", "The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."),
		("LanguageFeatures: Wpf only: FeaturePopupChrome.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("LanguageFeatures: Avalonia only: FeaturePopupChrome.Content.get", "The WPF frame derives from ContentControl and inherits Content, and the Avalonia frame is a TemplatedControl that declares its own."),
		("LanguageFeatures: Avalonia only: FeaturePopupChrome.Content.set", "The WPF frame derives from ContentControl and inherits Content, and the Avalonia frame is a TemplatedControl that declares its own."),
		("LanguageFeatures: Avalonia only: FeaturePopupChrome.ContentProperty", "The WPF frame derives from ContentControl and inherits Content, and the Avalonia frame is a TemplatedControl that declares its own."),
		("Markdown: Wpf only: MarkdownResourceKeys.DarkThemeUri.get", "A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."),
		("Markdown: Wpf only: MarkdownResourceKeys.LightThemeUri.get", "A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."),
		("Markdown: Avalonia only: MarkdownResourceKeys.ThemeUri.get", "An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."),
		("Markdown: Wpf only: ChatTranscriptView.OnApplyTemplate", "WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.HitTestCore", "A WPF margin hit-tests through HitTestCore."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnMouseLeftButtonDown", "A WPF margin takes a click through OnMouseLeftButtonDown."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnMouseLeave", "A WPF margin follows the pointer through OnMouseLeave."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnMouseMove", "A WPF margin follows the pointer through OnMouseMove."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnRender", "A WPF margin draws through OnRender."),
		("Editor: Wpf only: LineStatus.LineStatusMarginBase.OnRender", "A WPF margin draws through OnRender."),
		("Editor: Wpf only: Overview.OverviewRuler.OnRender", "A WPF element draws through OnRender."),

		(
			"Editor: Avalonia only: LineStatus.LineStatusIconMarginBase.OnPointerExited",
			"An Avalonia margin follows the pointer through OnPointerExited."
		),

		(
			"Editor: Avalonia only: LineStatus.LineStatusIconMarginBase.OnPointerMoved",
			"An Avalonia margin follows the pointer through OnPointerMoved."
		),

		("Editor: Avalonia only: LineStatus.LineStatusIconMarginBase.OnPointerPressed", "An Avalonia margin takes a click through OnPointerPressed."),
		("Editor: Avalonia only: LineStatus.LineStatusIconMarginBase.Render", "An Avalonia margin draws through Render."),
		("Editor: Avalonia only: LineStatus.LineStatusMarginBase.Render", "An Avalonia margin draws through Render."),
		("Editor: Avalonia only: Overview.OverviewRuler.Render", "An Avalonia control draws through Render."),
		("Editor: Avalonia only: Folding.FoldingChevronMargin.Render", "An Avalonia margin draws through Render.")
	);

	[TestMethod]
	public void EachWpfPackageDeclaresTheApiNamesOfItsAvaloniaTwin()
	{
		List<string> violations = [];

		foreach ((string label, string wpfPackage, string avaloniaPackage) in s_pairs)
		{
			HashSet<string> wpf = ApiNames(wpfPackage, wpfPackage, avaloniaPackage);
			HashSet<string> avalonia = ApiNames(avaloniaPackage, wpfPackage, avaloniaPackage);

			foreach (string name in wpf.Except(avalonia, StringComparer.Ordinal).Order(StringComparer.Ordinal))
				Check(label, side: WpfSide, name, violations);

			foreach (string name in avalonia.Except(wpf, StringComparer.Ordinal).Order(StringComparer.Ordinal))
				Check(label, side: AvaloniaSide, name, violations);
		}

		violations.AddRange(s_differences.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "The bindings declare different API names:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	/// <summary>Accepts a name that the list holds, directly or through the type or namespace that contains it.</summary>
	private static void Check(string label, string side, string name, List<string> violations)
	{
		for (string path = name; path.Length > 0; path = path[..Math.Max(path.LastIndexOf('.'), 0)])
		{
			if (s_differences.Allows($"{label}: {side} only: {path}"))
				return;
		}

		violations.Add(s_differences.Rejection($"{label}: {side} only: {name}.", Guard));
	}

	/// <summary>
	/// Reads the declared API of a package and reduces each line to its member path below the package namespace, with the Avalonia package namespace
	/// mapped to the WPF one.
	/// </summary>
	private static HashSet<string> ApiNames(string package, string wpfPackage, string avaloniaPackage)
	{
		string folder = RepositoryModel.Project(package).RelativeDirectory;
		HashSet<string> names = new(StringComparer.Ordinal);

		foreach (string file in new[] { "PublicAPI.Shipped.txt", "PublicAPI.Unshipped.txt" })
		{
			string path = RepositoryPaths.Below(folder, file);

			Assert.IsTrue(File.Exists(path), $"{package} holds no {file} in '{folder}', so the guard cannot read its declared API.");

			foreach (string line in File.ReadAllLines(path))
			{
				string? name = ApiName(line);

				if (name is not null)
				{
					names.Add(
						name.Replace(avaloniaPackage, wpfPackage, StringComparison.Ordinal)
							.Replace(wpfPackage + ".", string.Empty, StringComparison.Ordinal)
					);
				}
			}
		}

		Assert.IsNotEmpty(names, $"{package} declares no API name in its baselines, so the guard compares nothing for it.");

		return names;
	}

	private static string? ApiName(string line)
	{
		string text = line.Trim();

		if (text.Length == 0 || text[0] == '#')
			return null;

		string[] words = text.Split(' ');
		int skip = 0;

		while (skip < words.Length - 1 && s_modifiers.Contains(words[skip], StringComparer.Ordinal))
			skip++;

		text = string.Join(' ', words[skip..]);

		int arrow = text.IndexOf(" -> ", StringComparison.Ordinal);

		if (arrow >= 0)
			text = text[..arrow];

		int equals = text.IndexOf(" = ", StringComparison.Ordinal);

		if (equals >= 0)
			text = text[..equals];

		int parenthesis = text.IndexOf('(', StringComparison.Ordinal);

		return parenthesis >= 0 ? text[..parenthesis] : text;
	}
}
