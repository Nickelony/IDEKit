using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The WPF and Avalonia editor bindings, the WPF and Avalonia key-binding adapters,
/// and the WPF and Avalonia quick-pick popups declare the same public type and member names, so a feature
/// that exists in one exists in the other. The comparison reads names from the public API baselines, not signatures,
/// which differ by the toolkit types and, for a key-binding adapter, by an options parameter that only one side takes.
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
		("DocumentViews", "Nickelony.CodeKit.Documents.Views.Wpf", "Nickelony.CodeKit.Documents.Views.Avalonia"),
		("Markdown", "Nickelony.CodeKit.Markdown.Wpf", "Nickelony.CodeKit.Markdown.Avalonia"),
		("Chat", "Nickelony.CodeKit.Chat.Wpf", "Nickelony.CodeKit.Chat.Avalonia"),
		("TextMate", "Nickelony.CodeKit.TextMate.Wpf", "Nickelony.CodeKit.TextMate.Avalonia"),
		("KeyBindings", "Nickelony.Toolkit.KeyBindings.Wpf", "Nickelony.Toolkit.KeyBindings.Avalonia"),
		("QuickPick", "Nickelony.Toolkit.QuickPick.Wpf", "Nickelony.Toolkit.QuickPick.Avalonia"),
	];

	// A name only one binding declares, keyed "{package}: {binding} only: {name below the namespace of the WPF package}". An entry for a type or a namespace
	// covers every member below it.
	private static readonly AllowList s_differences = new(
		"parity differences",

		(
			"Editor: Wpf only: EditorResourceKeys.FindBarButtonStyle.get",
			"A WPF host maps the style of a primitive of the find bar to the style of its own through this key; an Avalonia theme styles the parts through the style classes of its theme file."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.FindBarToggleButtonStyle.get",
			"A WPF host maps the style of a primitive of the find bar to the style of its own through this key; an Avalonia theme styles the parts through the style classes of its theme file."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.FindBarInputStyle.get",
			"A WPF host maps the style of a primitive of the find bar to the style of its own through this key; an Avalonia theme styles the parts through the style classes of its theme file."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.FindBarComboBoxStyle.get",
			"A WPF host maps the style of a primitive of the find bar to the style of its own through this key; an Avalonia theme styles the parts through the style classes of its theme file."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.FindBarSplitButtonStyle.get",
			"A WPF host maps the style of a primitive of the find bar to the style of its own through this key; an Avalonia theme styles the parts through the style classes of its theme file."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.GetPlaceholder",
			"A WPF template binds the placeholder of a box through this attached property, and an Avalonia template binds the Watermark property of the box."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.PlaceholderProperty",
			"A WPF template binds the placeholder of a box through this attached property, and an Avalonia template binds the Watermark property of the box."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.SetPlaceholder",
			"A WPF template binds the placeholder of a box through this attached property, and an Avalonia template binds the Watermark property of the box."
		),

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
			"KeyBindings: Wpf only: KeyDownHandlingOptions.MatchDeadKeyByCharacter",
			"WPF reports a dead key as Key.DeadCharProcessed with no key of the model, and the option reads the key from DeadCharProcessedKey; Avalonia on Windows delivers the virtual key of a dead key as Key, so a dead key already matches a binding by character there, and the Windows and X11 backends of Avalonia raise no DeadCharProcessed to read."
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

		(
			"QuickPick: Wpf only: QuickPickBox.CornerRadius.get",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"QuickPick: Wpf only: QuickPickBox.CornerRadius.set",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"QuickPick: Wpf only: QuickPickBox.CornerRadiusProperty",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"QuickPick: Wpf only: QuickPickBox.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"QuickPick: Wpf only: QuickPickResourceKeys.DarkThemeUri.get",
			"A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."
		),

		(
			"QuickPick: Wpf only: QuickPickResourceKeys.LightThemeUri.get",
			"A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."
		),

		(
			"QuickPick: Avalonia only: QuickPickResourceKeys.ThemeUri.get",
			"An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."
		),

		(
			"DocumentViews: Wpf only: DocumentViewsResourceKeys.DarkThemeUri.get",
			"A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."
		),

		(
			"DocumentViews: Wpf only: DocumentViewsResourceKeys.LightThemeUri.get",
			"A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."
		),

		(
			"DocumentViews: Avalonia only: DocumentViewsResourceKeys.ThemeUri.get",
			"An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."
		),

		(
			"DocumentViews: Wpf only: ChangeReviewPanel.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"Editor: Wpf only: LineStatus.LineStatusMarginBase.OnCreateAutomationPeer",
			"A WPF margin is a plain framework element that has no automation peer unless it creates one, and an Avalonia margin is a control whose default peer reads its name."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.DarkThemeUri.get",
			"A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.LightThemeUri.get",
			"A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."
		),

		(
			"Editor: Avalonia only: EditorResourceKeys.ThemeUri.get",
			"An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.EditorSurfaceTextAreaStyle.get",
			"WPF applies a keyed style to the text area, and Avalonia selects the same style class."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.EditorSurfaceTextViewStyle.get",
			"WPF applies a keyed style to the text view, and Avalonia selects the same style class."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.EditorSurfaceScrollBarThumbCornerRadius.get",
			"The WPF binding draws the thumb of its own template and takes its radius from the key, and the Avalonia binding shows the thumb of its theme, which shapes itself and has no radius to follow."
		),

		(
			"Editor: Wpf only: EditorResourceKeys.EditorSurfaceSelectionForeground.get",
			"Only the WPF Classic dictionary recolors the selected text, and the Avalonia binding keeps the syntax colors in every variant."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.CornerRadius.get",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.CornerRadius.set",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.CornerRadiusProperty",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"Editor: Wpf only: FindReplace.FindBar.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"Editor: Wpf only: Diff.DiffPanel.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"Editor: Wpf only: Diff.MergePanel.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.DarkThemeUri.get",
			"A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."
		),

		(
			"LanguageFeatures: Wpf only: LanguageFeaturesResourceKeys.LightThemeUri.get",
			"A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."
		),

		(
			"LanguageFeatures: Avalonia only: LanguageFeaturesResourceKeys.ThemeUri.get",
			"An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."
		),

		(
			"LanguageFeatures: Wpf only: Breadcrumbs.BreadcrumbBar.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"LanguageFeatures: Wpf only: StickyScroll.StickyScrollStrip.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"LanguageFeatures: Wpf only: FeaturePopupChrome.CornerRadius.get",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"LanguageFeatures: Wpf only: FeaturePopupChrome.CornerRadius.set",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"LanguageFeatures: Wpf only: FeaturePopupChrome.CornerRadiusProperty",
			"The TemplatedControl of Avalonia declares CornerRadius, so only the WPF control adds it with Border.CornerRadiusProperty.AddOwner."
		),

		(
			"LanguageFeatures: Wpf only: FeaturePopupChrome.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		(
			"LanguageFeatures: Avalonia only: FeaturePopupChrome.Content.get",
			"The WPF frame derives from ContentControl and inherits Content, and the Avalonia frame is a TemplatedControl that declares its own."
		),

		(
			"LanguageFeatures: Avalonia only: FeaturePopupChrome.Content.set",
			"The WPF frame derives from ContentControl and inherits Content, and the Avalonia frame is a TemplatedControl that declares its own."
		),

		(
			"LanguageFeatures: Avalonia only: FeaturePopupChrome.ContentProperty",
			"The WPF frame derives from ContentControl and inherits Content, and the Avalonia frame is a TemplatedControl that declares its own."
		),

		(
			"Markdown: Wpf only: MarkdownResourceKeys.DarkThemeUri.get",
			"A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."
		),

		(
			"Markdown: Wpf only: MarkdownResourceKeys.LightThemeUri.get",
			"A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."
		),

		(
			"Chat: Wpf only: ChatResourceKeys.DarkThemeUri.get",
			"A WPF host merges the Dark dictionary into its resources, and an Avalonia host selects the variant."
		),

		(
			"Chat: Wpf only: ChatResourceKeys.LightThemeUri.get",
			"A WPF host merges the Light dictionary only to go back from Dark, and an Avalonia host selects the variant."
		),

		(
			"Chat: Avalonia only: ChatResourceKeys.ThemeUri.get",
			"An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."
		),

		(
			"Markdown: Avalonia only: MarkdownResourceKeys.ThemeUri.get",
			"An Avalonia host includes the one theme file of the package, and a WPF assembly gets its theme from ThemeInfo."
		),

		(
			"Chat: Wpf only: ChatTranscriptView.OnApplyTemplate",
			"WPF overrides a public OnApplyTemplate, and Avalonia overrides a protected one that takes the arguments of the applied template."
		),

		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.HitTestCore", "A WPF margin hit-tests through HitTestCore."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnMouseLeftButtonDown", "A WPF margin takes a click through OnMouseLeftButtonDown."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnMouseLeave", "A WPF margin follows the pointer through OnMouseLeave."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnMouseMove", "A WPF margin follows the pointer through OnMouseMove."),
		("Editor: Wpf only: LineStatus.LineStatusIconMarginBase.OnRender", "A WPF margin draws through OnRender."),
		("Editor: Wpf only: LineStatus.LineStatusMarginBase.OnRender", "A WPF margin draws through OnRender."),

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

			HashSet<string> wpfOnly = [.. wpf.Except(avalonia, StringComparer.Ordinal)];
			HashSet<string> avaloniaOnly = [.. avalonia.Except(wpf, StringComparer.Ordinal)];

			foreach (string name in wpfOnly.Order(StringComparer.Ordinal))
			{
				if (!IsKeyedStyle(name, avaloniaOnly))
					Check(label, side: WpfSide, name, violations);
			}

			foreach (string name in avaloniaOnly.Order(StringComparer.Ordinal))
			{
				if (!IsStyleClass(name, wpfOnly))
					Check(label, side: AvaloniaSide, name, violations);
			}
		}

		violations.AddRange(s_differences.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, "The bindings declare different API names:" + Environment.NewLine + string.Join(Environment.NewLine, violations));
	}

	// An engine control that a presenter or a host creates takes its look from a keyed style in WPF, `{Key}Style`, and from a style class in Avalonia,
	// `{Key}StyleClass`, so the two names pair and neither is a difference.
	private static bool IsKeyedStyle(string name, HashSet<string> avaloniaOnly) =>
		name.EndsWith("Style.get", StringComparison.Ordinal) && avaloniaOnly.Contains(name[..^"Style.get".Length] + "StyleClass.get");

	private static bool IsStyleClass(string name, HashSet<string> wpfOnly) =>
		name.EndsWith("StyleClass.get", StringComparison.Ordinal) && wpfOnly.Contains(name[..^"StyleClass.get".Length] + "Style.get");

	/// <summary>
	/// Accepts a name that the list holds, directly or through the type or namespace that contains it.
	/// </summary>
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
	/// Reads the declared API of a package and reduces each line to its member path below the package namespace,
	/// with the Avalonia package namespace mapped to the WPF one.
	/// </summary>
	private static HashSet<string> ApiNames(string package, string wpfPackage, string avaloniaPackage)
	{
		string folder = RepositoryModel.Project(package).RelativeFolder;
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
