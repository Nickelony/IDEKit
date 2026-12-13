using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The WPF and the Avalonia half of a package that holds a lookless control stay one design: the key holder
/// is the one declaration of the keys, and each engine's theme files define them in every variant; each part constant
/// of a control is named by the template of each engine; a state that WPF triggers on is a pseudo-class of Avalonia
/// that the control sets; and the WPF package ships the Classic and the empty Aero files that select high contrast.
/// </summary>
/// <remarks>
/// A WPF package is found by its <c>Themes/Light.xaml</c>,
/// its Avalonia twin by the name with <c>.Avalonia</c> for <c>.Wpf</c>, and its key holder by the <c>shared</c> home
/// that the WPF project compiles. A key that every variant of an engine defines is a variant key. A key whose value
/// is the same in every variant (a geometry) is defined once, in the file of the control, and is an invariant key.
/// </remarks>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed partial class LooklessParityGuardTests
{
	private const string Guard = nameof(LooklessParityGuardTests);

	private static readonly XNamespace s_xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

	private static readonly string[] s_wpfVariants = ["Light", "Dark", "Classic"];

	private static readonly string[] s_avaloniaVariants = ["Light", "Dark", "HighContrast"];

	// A state that WPF triggers on and that Avalonia sets on every control itself, keyed by the kebab-case name of the WPF property, with the pseudo-class.
	private static readonly Dictionary<string, string> s_frameworkStates = new(StringComparer.Ordinal) { ["mouse-over"] = "pointerover" };

	// A trigger of a WPF template that reads the state of a named part, not of the themed control, keyed "{control}: {SourceName} {Property}". The row names the
	// selector of the Avalonia theme that colors the same element on the same occasion, and the pseudo-class that the control sets for it when no selector of the
	// framework can say it. A trigger that no row names fails the guard, and so does a row whose selector the theme does not hold.
	private static readonly PartTrigger[] s_partTriggerRows =
	[
		new(
			"FindBar: PART_Next local:FindBar.ShowsFocusBorder",
			"^:split-focus-visible /template/ Border#SplitFrame",
			":split-focus-visible",
			"The keyboard focus of the split button colors the whole frame around both halves, which Avalonia reaches through the pseudo-class that the bar sets while a half has :focus-visible, because a selector cannot reach a parent from a focused child."
		),

		new(
			"FindBar: PART_ClearFind IsEnabled",
			"^ /template/ Button#PART_ClearFind:disabled",
			null,
			"The clear button is hidden while it is disabled, and Avalonia hides it with the :disabled state of the button itself."
		),
	];

	private static readonly AllowList s_partTriggers = new("part triggers", [.. s_partTriggerRows.Select(row => (row.Entry, row.Reason))]);

	// The names of the control types that a default template gives a part; a role never ends in one, because a host may swap the type.
	private static readonly string[] s_typeWords =
	[
		"TextBox",
		"ToggleButton",
		"CheckBox",
		"Button",
		"Box",
		"Panel",
		"Border",
		"Presenter",
		"TextBlock",
		"ScrollBar",
		"Icon",
	];

	// A part that the template of a framework control needs under the name of the framework, which the guard leaves to that control, keyed by the name.
	private static readonly AllowList s_frameworkParts = new(
		"framework parts",

		(
			"PART_Popup",
			"The combo box of each engine finds its drop-down under this name, and the flat list of scopes of the find bar replaces the template of the combo box."
		),

		(
			"PART_ItemsPresenter",
			"The Avalonia combo box finds its items presenter under this name, and the flat list of scopes of the find bar replaces the template of the combo box."
		),

		(
			"PART_ContentHost",
			"The WPF text box finds its text under this name, and the flat box of the find bar replaces the template of the text box, so the name stays the framework's."
		),

		(
			"PART_ScrollViewer",
			"The Avalonia text box lays its text presenter out in a scroll viewer of this name, and the flat box of the find bar replaces the template of the text box."
		),

		(
			"PART_TextPresenter",
			"The Avalonia text box finds its text presenter under this name, and the flat box of the find bar replaces the template of the text box."
		)
	);

	// A key the holder declares that the theme files of neither engine define, keyed "{package}: {key}": a host defines it for each engine it uses.
	// A key that one engine defines is no row of this list, and a row that an engine starts to define is reported as unused.
	private static readonly AllowList s_undefinedKeys = new(
		"undefined keys",

		(
			"Nickelony.Toolkit.Modal: ModalWindowStyle",
			"The WPF style of the modal window, which a host defines to restyle the window because an implicit style for Window never reaches a derived type; the theme defines none. Avalonia styles the class that the window carries."
		),

		(
			"Nickelony.Toolkit.MessageBox: MessageBoxContentInputStyle",
			"The WPF style of the text field of a prompt, which a host defines to restyle the field without walking the visual tree; the theme leaves the field to the style of the text box type. Avalonia styles the class that the box adds to the field."
		),

		(
			"Nickelony.Toolkit.MessageBox: MessageBoxContentButtonStyle",
			"The WPF style of the message box buttons, which a host defines to style them apart from its other buttons; the theme leaves the buttons to the style of the button type. Avalonia styles the class that the box adds to each button."
		),

		(
			"Nickelony.CodeKit.Editor: DiagnosticTagColorizerDeprecatedStrikeBrush",
			"The brush of the line through deprecated text, which a host defines to color the line apart from the text; without it the line takes the color of the text it crosses."
		),

		(
			"Nickelony.CodeKit.Editor: DiagnosticTagColorizerUnnecessaryOpacity",
			"The opacity of unnecessary text, which a host defines to fade it more or less; the colorizer fades by the default its key documents in every variant."
		),

		(
			"Nickelony.Toolkit.QuickPick: QuickPickBoxInputBackground",
			"The background of the input, which a host defines to color the input apart from the box; without it the input takes the background of the box, so a host that maps the keys of the box needs no key of the input."
		),

		(
			"Nickelony.Toolkit.QuickPick: QuickPickBoxInputBorderBrush",
			"The border brush of the input, which a host defines to color the input apart from the box; without it the input takes the border brush of the box."
		),

		(
			"Nickelony.Toolkit.QuickPick: QuickPickBoxInputForeground",
			"The text color of the input, its caret and the placeholder, which a host defines to color them apart from the box; without it they take the foreground of the box."
		),

		(
			"Nickelony.CodeKit.Documents.Views: ChangeReviewPanelButtonBackgroundPressed",
			"The background of a pressed toolbar button, which a host defines to tell a pressed button from a hovered one; without it a pressed button shows the hover background, so a host that remaps only the hover pair restyles the pressed button too. A reference to a key without a value would set a null brush over the look of Avalonia, so its panel turns the style of the key on only while a host defined it."
		),

		(
			"Nickelony.CodeKit.Documents.Views: ChangeReviewPanelButtonForegroundPressed",
			"The text color of a pressed toolbar button, which a host defines to tell a pressed button from a hovered one; without it a pressed button shows the hover color, so a host that remaps only the hover pair restyles the pressed button too. A reference to a key without a value would set a null brush over the look of Avalonia, so its panel turns the style of the key on only while a host defined it."
		),

		(
			"Nickelony.Toolkit.TreeList: TreeListRowElementExpanderFontSize",
			"The size of the place of the chevron that expands a row, which a host defines to size it apart from the font of the row; without it the place follows the font size of the row, as it did before the key existed."
		),

		(
			"Nickelony.Toolkit.TreeList: TreeListViewEditSelectionForeground",
			"The color of the selected text of the rename box and the filter box, which an Avalonia host defines when it maps an opaque selection color that the text would vanish into (WPF honors it only when the application turns the adorner selection off, and fixes the opaque case through the opacity key); without it the selected text keeps the color of the box, as it did before the key existed."
		)
	);

	// A key the holder declares that one engine defines and the other leaves to a host, keyed "{engine that leaves it}: {package}: {key}". The row
	// names the engine, so a key that the other engine starts to define, or that the engines define the other way round, is reported.
	private static readonly AllowList s_hostDefinedKeys = new(
		"host-defined keys",

		(
			"Avalonia: Nickelony.CodeKit.LanguageFeatures: CompletionPresenterRowBackgroundHover",
			"The background of the completion row under the pointer. WPF defines it as transparent, because its item template draws no hover. Avalonia leaves it to a host, because a reference to a key without a value sets a null brush over the hover that Fluent and Simple draw on the item presenter; the popup turns the style of the key on only while a host defined it."
		),

		(
			"Avalonia: Nickelony.CodeKit.Documents.Views: ChangeReviewPanelListRowBackgroundHover",
			"The background of a document row under the pointer. WPF defines it as transparent, because its row template draws no hover. Avalonia leaves it to a host, because a reference to a key without a value sets a null brush over the hover that Fluent and Simple draw on the item presenter; the panel turns the style of the key on only while a host defined it."
		)
	);

	// A package with theme files that has no Avalonia twin, keyed by its name, with the reason.
	private static readonly AllowList s_wpfOnlyPackages = new(
		"WPF-only packages",

		(
			"Nickelony.Toolkit.Docking.AvalonDock",
			"AvalonDock is a WPF library, and the Avalonia dock adapter takes its theme from Dock.Avalonia, so the package has no Avalonia half; its key holder stands in the project and every key is a WPF key."
		),

		(
			"Nickelony.Toolkit.NumericUpDown",
			"Avalonia ships a numeric up-down of its own with a theme in Fluent, so the package has no Avalonia half; its key holder stands in the project and every key is a WPF key."
		)
	);

	[TestMethod]
	public void EveryLooklessPackageHasAnAvaloniaTwinAndAKeyHolder()
	{
		List<string> violations = [];

		foreach (LooklessPackage package in Packages())
		{
			if (!package.WpfOnly && !Directory.Exists(package.AvaloniaThemes))
				violations.Add($"{package.Name}: the WPF package has theme files and the Avalonia package has no Themes folder.");

			if (package.Holder is null)
				violations.Add($"{package.Name}: the shared home '{package.Home}' holds no '*ResourceKeys.cs' key holder.");
		}

		violations.AddRange(s_wpfOnlyPackages.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, Report("Lookless packages", violations));
	}

	[TestMethod]
	public void TheKeyHolderIsTheOneDeclarationOfTheKeysAndEachEngineDefinesThemInEveryVariant()
	{
		List<string> violations = [];

		foreach (LooklessPackage package in Packages().Where(package => package.Holder is not null))
		{
			Dictionary<string, string> declared = KeysOf(package.Holder!);
			HashSet<string> wpfOnly = package.WpfOnly ? [.. declared.Keys] : WpfOnlyKeysOf(package.Holder!);

			Dictionary<string, KeyDefinitions> wpf = WpfDefinitions(package);
			Dictionary<string, KeyDefinitions> avalonia = package.WpfOnly ? [] : AvaloniaDefinitions(package);

			foreach (string key in declared.Keys.Order(StringComparer.Ordinal))
			{
				string entry = $"{package.Name}: {key}";

				bool definedByWpf = wpf.ContainsKey(key);
				bool definedByAvalonia = avalonia.ContainsKey(key);

				if (!definedByWpf && !definedByAvalonia)
				{
					if (!s_undefinedKeys.Allows(entry))
						violations.Add($"{entry}: the holder declares the key and no theme file of either engine defines it.");

					continue;
				}

				// A key that one engine defines and the other leaves to a host needs no value there, when a row of the host-defined list names the
				// engine that leaves it; a key without such a row falls to the checks of each engine below and fails for the engine that lacks it.
				string engineThatLeavesIt = definedByWpf ? "Avalonia" : "WPF";

				if (definedByWpf != definedByAvalonia && !wpfOnly.Contains(key) && s_hostDefinedKeys.Allows($"{engineThatLeavesIt}: {entry}"))
				{
					CheckEngine(
						package,
						engine: definedByWpf ? "WPF" : "Avalonia",
						key,
						definitions: definedByWpf ? wpf : avalonia,
						variants: definedByWpf ? s_wpfVariants : s_avaloniaVariants,
						violations
					);

					continue;
				}

				if (wpfOnly.Contains(key))
				{
					CheckEngine(package, engine: "WPF", key, definitions: wpf, variants: s_wpfVariants, violations);

					if (avalonia.ContainsKey(key))
						violations.Add($"{entry}: the holder declares the key for WPF only and the Avalonia theme files define it.");

					continue;
				}

				CheckEngine(package, engine: "WPF", key, definitions: wpf, variants: s_wpfVariants, violations);
				CheckEngine(package, engine: "Avalonia", key, definitions: avalonia, variants: s_avaloniaVariants, violations);

				bool wpfVariant = wpf.TryGetValue(key, out KeyDefinitions? w) && w.Variants.Count > 0;
				bool avaloniaVariant = avalonia.TryGetValue(key, out KeyDefinitions? a) && a.Variants.Count > 0;

				if (wpfVariant != avaloniaVariant)
					violations.Add($"{entry}: one engine defines the key per variant and the other once; both use one form for a key.");
			}

			foreach (
				string key in wpf
					.Keys.Concat(avalonia.Keys)
					.Distinct(StringComparer.Ordinal)
					.Where(key => !declared.ContainsKey(key))
					.Order(StringComparer.Ordinal)
			)
			{
				violations.Add($"{package.Name}: {key} is defined in a theme file and the holder does not declare it.");
			}

			string ownerPrefixViolation = string.Join(
				", ",
				declared.Where(pair => !pair.Key.StartsWith(OwnerPrefix(pair.Value), StringComparison.Ordinal)).Select(pair => pair.Key)
			);

			if (ownerPrefixViolation.Length > 0)
				violations.Add($"{package.Name}: the keys {ownerPrefixViolation} do not start with the name of their owner type.");
		}

		violations.AddRange(s_undefinedKeys.UnmatchedMessages(Guard));
		violations.AddRange(s_hostDefinedKeys.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, Report("Keys", violations));
	}

	[TestMethod]
	public void EveryPartConstantIsNamedByTheTemplateOfEachEngine_AndEveryPartOfATemplateHasAConstant()
	{
		List<string> violations = [];
		int controls = 0;

		foreach (LooklessPackage package in Packages().Where(package => !package.WpfOnly))
		{
			foreach (string file in Directory.EnumerateFiles(package.SharedHome, "*.Common.cs", SearchOption.AllDirectories))
			{
				string type = Path.GetFileName(file)[..^".Common.cs".Length];
				Dictionary<string, string> constants = PartConstantsOf(file);

				foreach ((string role, string value) in constants)
				{
					if (value != $"PART_{role}")
						violations.Add($"{package.Name}: {type}.{role}PartName is '{value}', and a part is named 'PART_' and its role.");

					if (
						s_typeWords.FirstOrDefault(word => role.EndsWith(word, StringComparison.Ordinal) && role.Length > word.Length) is { } typeWord
					)
					{
						violations.Add(
							$"{package.Name}: {type}.{role}PartName ends in the type word '{typeWord}', and a part is named for its role and never for the type that the template gives it."
						);
					}
				}

				HashSet<string> wpfNames = [.. PartNames(Path.Combine(package.WpfThemes, type + ".xaml"), "Name").Where(name => !s_frameworkParts.Allows(name))];
				HashSet<string> avaloniaNames =
				[
					.. PartNames(Path.Combine(package.AvaloniaThemes, type + ".axaml"), "Name").Where(name => !s_frameworkParts.Allows(name)),
				];

				if (constants.Count == 0 && wpfNames.Count == 0 && avaloniaNames.Count == 0)
					continue;

				controls++;

				HashSet<string> declared = [.. constants.Values];

				foreach (string missing in declared.Except(wpfNames).Order(StringComparer.Ordinal))
					violations.Add($"{package.Name}: the WPF template of {type} does not name the part {missing}.");

				foreach (string missing in declared.Except(avaloniaNames).Order(StringComparer.Ordinal))
					violations.Add($"{package.Name}: the Avalonia template of {type} does not name the part {missing}.");

				foreach (string extra in wpfNames.Except(declared).Order(StringComparer.Ordinal))
					violations.Add($"{package.Name}: the WPF template of {type} names the part {extra} and no constant declares it.");

				foreach (string extra in avaloniaNames.Except(declared).Order(StringComparer.Ordinal))
					violations.Add($"{package.Name}: the Avalonia template of {type} names the part {extra} and no constant declares it.");
			}
		}

		violations.AddRange(s_frameworkParts.UnmatchedMessages(Guard));

		Assert.IsGreaterThan(0, controls, "No lookless control with a part was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Template parts", violations));
	}

	[TestMethod]
	public void AStateThatWpfTriggersOnIsAPseudoClassThatAvaloniaSelectsAndTheControlSets()
	{
		List<string> violations = [];
		int states = 0;

		foreach (LooklessPackage package in Packages().Where(package => !package.WpfOnly))
		{
			foreach (
				string wpfFile in Directory
					.EnumerateFiles(package.WpfThemes, "*.xaml")
					.Where(file => File.ReadAllText(file).Contains("ControlTemplate.Triggers", StringComparison.Ordinal))
			)
			{
				string type = Path.GetFileNameWithoutExtension(wpfFile);
				string avaloniaFile = Path.Combine(package.AvaloniaThemes, type + ".axaml");

				HashSet<string> triggers = [.. StateTriggers(wpfFile, type)];

				// A theme file whose templates belong to another control, such as the scroll bar styles inside the editor theme, has no control of its own to check.
				if (triggers.Count == 0)
					continue;

				string avaloniaText = File.Exists(avaloniaFile) ? File.ReadAllText(avaloniaFile) : string.Empty;
				string code = File.ReadAllText(AvaloniaCodeFile(package, type));

				foreach (string state in triggers)
				{
					states++;

					// A state that Avalonia sets itself is selected under its own name, and the control sets no pseudo-class for it.
					bool isFrameworkState = s_frameworkStates.TryGetValue(state, out string? pseudoClass);

					pseudoClass ??= state;

					if (!SelectsState(avaloniaText, pseudoClass))
					{
						violations.Add(
							$"{package.Name}: WPF triggers on the state '{state}' of {type}, and the Avalonia theme selects no '^:{pseudoClass}'."
						);
					}

					if (!isFrameworkState && !code.Contains($"\":{state}\"", StringComparison.Ordinal))
						violations.Add($"{package.Name}: the Avalonia {type} never sets the pseudo-class ':{state}'.");
				}
			}
		}

		Assert.IsGreaterThan(0, states, "No state trigger was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("States", violations));
	}

	[TestMethod]
	public void ATriggerOnAPartOfTheTemplateIsListedWithTheSelectorThatAvaloniaHasForIt()
	{
		List<string> violations = [];
		int triggers = 0;

		foreach (LooklessPackage package in Packages().Where(package => !package.WpfOnly))
		{
			foreach (
				string wpfFile in Directory
					.EnumerateFiles(package.WpfThemes, "*.xaml")
					.Where(file => File.ReadAllText(file).Contains("ControlTemplate.Triggers", StringComparison.Ordinal))
			)
			{
				string type = Path.GetFileNameWithoutExtension(wpfFile);
				string avaloniaFile = Path.Combine(package.AvaloniaThemes, type + ".axaml");
				string avaloniaText = File.Exists(avaloniaFile) ? File.ReadAllText(avaloniaFile) : string.Empty;

				foreach (XElement trigger in PartTriggers(wpfFile, type))
				{
					triggers++;

					string entry = $"{type}: {(string?)trigger.Attribute("SourceName")} {(string?)trigger.Attribute("Property")}";

					if (!s_partTriggers.Allows(entry))
					{
						violations.Add(
							s_partTriggers.Rejection($"{package.Name}: the WPF template of {type} triggers on the state of a part ({entry}), and nothing says which Avalonia selector does the same.", Guard)
						);

						continue;
					}

					PartTrigger row = s_partTriggerRows.Single(candidate => candidate.Entry == entry);

					if (!avaloniaText.Contains($"Selector=\"{row.Selector}\"", StringComparison.Ordinal))
						violations.Add($"{package.Name}: the list names the selector '{row.Selector}' for '{entry}', and the Avalonia theme of {type} holds no such selector.");

					if (row.PseudoClass is not null && !File.ReadAllText(AvaloniaCodeFile(package, type)).Contains($"\"{row.PseudoClass}\"", StringComparison.Ordinal))
						violations.Add($"{package.Name}: the Avalonia {type} never sets the pseudo-class '{row.PseudoClass}' that the selector for '{entry}' needs.");
				}
			}
		}

		violations.AddRange(s_partTriggers.UnmatchedMessages(Guard));

		Assert.IsGreaterThan(0, triggers, "No trigger on a part was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Part triggers", violations));
	}

	[TestMethod]
	public void AKeyNamedForAStructHoldsThatStruct_AndAKeyNamedForAPenSizeHoldsADouble()
	{
		List<string> violations = [];
		int checkedKeys = 0;

		foreach (LooklessPackage package in Packages())
		{
			foreach ((string file, string key, string type) in TypedDefinitions(package))
			{
				string? expected = StructTypeOfName(key);

				if (expected is null)
					continue;

				checkedKeys++;

				if (type != expected)
					violations.Add($"{package.Name}: {key} is a {type} in {Path.GetFileName(file)}, and its name says {expected}.");
			}
		}

		Assert.IsGreaterThan(0, checkedKeys, "No size key was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Key types", violations));
	}

	[TestMethod]
	public void AWpfPackageSelectsHighContrastByTheme()
	{
		List<string> violations = [];

		foreach (LooklessPackage package in Packages())
		{
			string assemblyInfo = Path.Combine(package.WpfProject, "AssemblyInfo.cs");

			if (!File.Exists(assemblyInfo) || !ThemeInfoOfSourceAssembly().IsMatch(File.ReadAllText(assemblyInfo)))
			{
				violations.Add(
					$"{package.Name}: the assembly lacks ThemeInfo(SourceAssembly, SourceAssembly), so WPF reads neither Generic.xaml nor Classic.xaml from it."
				);
			}

			foreach (string aero in new[] { "Aero2.NormalColor.xaml", "Aero.NormalColor.xaml", "AeroLite.NormalColor.xaml" })
			{
				string path = Path.Combine(package.WpfThemes, aero);

				if (!File.Exists(path))
					violations.Add($"{package.Name}: {aero} is missing, and WPF then falls back to Classic.xaml on a normal desktop.");
				else if (XDocument.Load(path).Root!.HasElements)
					violations.Add($"{package.Name}: {aero} is not empty.");
			}

			string classic = Path.Combine(package.WpfThemes, "Classic.xaml");

			foreach (XElement brush in XDocument.Load(classic).Descendants().Where(element => element.Attribute("Color") is not null))
			{
				string color = (string)brush.Attribute("Color")!;

				if (!color.StartsWith("{x:Static SystemColors.", StringComparison.Ordinal))
				{
					violations.Add(
						$"{package.Name}: Classic.xaml gives '{brush.Attribute(s_xaml + "Key")?.Value}' the color '{color}' and not a SystemColors member."
					);
				}
			}
		}

		Assert.IsEmpty(violations, Report("High contrast", violations));
	}

	[TestMethod]
	public void TheHolderNamesThemeFilesThatExist()
	{
		List<string> violations = [];

		foreach (LooklessPackage package in Packages().Where(package => package.Holder is not null))
		{
			string text = File.ReadAllText(package.Holder!);

			foreach (Match match in WpfThemeFile().Matches(text))
			{
				if (!File.Exists(Path.Combine(package.WpfThemes, match.Groups["file"].Value)))
					violations.Add($"{package.Name}: the holder names the WPF theme file {match.Groups["file"].Value}, which does not exist.");
			}

			foreach (Match match in AvaloniaThemeFile().Matches(text))
			{
				if (!File.Exists(Path.Combine(package.AvaloniaThemes, match.Groups["file"].Value)))
					violations.Add($"{package.Name}: the holder names the Avalonia theme file {match.Groups["file"].Value}, which does not exist.");
			}
		}

		Assert.IsEmpty(violations, Report("Theme files", violations));
	}

	// The Avalonia project of a WPF project: its sibling folder, because each half sits in the folder of its feature or group.
	private static string AvaloniaTwin(string wpfProject)
	{
		string name = Path.GetFileName(wpfProject)[..^".Wpf".Length] + ".Avalonia";
		return Path.Combine(Path.GetDirectoryName(wpfProject)!, name);
	}

	// The control file of the Avalonia project: directly in the project folder, or in the folder of its slice.
	private static string AvaloniaCodeFile(LooklessPackage package, string type)
	{
		return Directory
			.EnumerateFiles(package.AvaloniaProject, type + ".cs", SearchOption.AllDirectories)
			.First(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal));
	}

	private static string Report(string subject, IReadOnlyList<string> violations) =>
		$"{subject} of a lookless package leave their parity:" + Environment.NewLine + string.Join(Environment.NewLine, violations);

	private static void CheckEngine(
		LooklessPackage package,
		string engine,
		string key,
		Dictionary<string, KeyDefinitions> definitions,
		string[] variants,
		List<string> violations
	)
	{
		if (!definitions.TryGetValue(key, out KeyDefinitions? found))
		{
			violations.Add($"{package.Name}: {key} is declared and the {engine} theme files do not define it.");
			return;
		}

		if (found.Variants.Count > 0 && found.Control.Count > 0)
			violations.Add($"{package.Name}: {key} is defined per variant and in the file of a control in {engine}.");

		if (found.Variants.Count > 0 && !variants.All(found.Variants.Contains))
		{
			string missing = string.Join(", ", variants.Where(variant => !found.Variants.Contains(variant)));
			violations.Add($"{package.Name}: {key} lacks a value in the {engine} variants {missing}.");
		}

		if (found.Control.Count > 1 || found.Variants.GroupBy(variant => variant).Any(group => group.Count() > 1))
			violations.Add($"{package.Name}: {key} is defined twice in {engine}.");
	}

	private static IEnumerable<LooklessPackage> Packages()
	{
		List<LooklessPackage> packages = [];

		foreach (string light in RepositoryModel.EnumerateFiles(RepositoryPaths.Below("src"), "Light.xaml"))
		{
			string themes = Path.GetDirectoryName(light)!;
			string wpfProject = Path.GetDirectoryName(themes)!;

			if (!wpfProject.EndsWith(".Wpf", StringComparison.Ordinal))
				continue;

			string avaloniaProject = AvaloniaTwin(wpfProject);
			string csproj = Directory.GetFiles(wpfProject, "*.csproj").Single(file => !RepositoryPaths.IsTransient(file));
			string name = Path.GetFileName(wpfProject)[..^".Wpf".Length];

			bool wpfOnly = s_wpfOnlyPackages.Allows(name);

			Match home = SharedHome().Match(File.ReadAllText(csproj));

			// A WPF-only package keeps its key holder in the project, and any other package compiles it from a shared home.
			string sharedHome = wpfOnly ? wpfProject : RepositoryPaths.Below("shared", home.Groups["home"].Value);
			string? holder = Directory.Exists(sharedHome) ? Directory.EnumerateFiles(sharedHome, "*ResourceKeys.cs").SingleOrDefault() : null;

			packages.Add(
				new LooklessPackage(
					name,
					Home: home.Groups["home"].Value,
					wpfProject,
					avaloniaProject,
					WpfThemes: themes,
					AvaloniaThemes: Path.Combine(avaloniaProject, "Themes"),
					sharedHome,
					holder,
					wpfOnly
				)
			);
		}

		Assert.IsNotEmpty(packages, "No WPF package with a Themes/Light.xaml was found, so the guard checks nothing.");

		return packages;
	}

	// The properties of the holder that are keys, as {key: owner type name}.
	private static Dictionary<string, string> KeysOf(string holder)
	{
		string text = File.ReadAllText(holder);
		Dictionary<string, string> keys = new(StringComparer.Ordinal);

		foreach (Match match in ResourceKeyDeclaration().Matches(text))
			keys[match.Groups["key"].Value] = match.Groups["owner"].Value;

		Assert.IsNotEmpty(keys, $"The holder {holder} declares no key in the form 'Create(typeof(Owner), nameof(Key))'.");

		return keys;
	}

	// The keys that only the WPF compile of the holder declares: the properties in the '#else' branch of an '#if AVALONIA' block, so an Avalonia
	// holder never carries a key that nothing defines or reads.
	private static HashSet<string> WpfOnlyKeysOf(string holder)
	{
		HashSet<string> keys = new(StringComparer.Ordinal);

		bool inAvaloniaConditional = false;
		bool inWpfBranch = false;

		foreach (string line in File.ReadLines(holder))
		{
			string trimmed = line.TrimStart();

			if (trimmed.StartsWith("#if AVALONIA", StringComparison.Ordinal))
			{
				inAvaloniaConditional = true;
				inWpfBranch = false;
			}
			else if (inAvaloniaConditional && trimmed.StartsWith("#else", StringComparison.Ordinal))
			{
				inWpfBranch = true;
			}
			else if (trimmed.StartsWith("#endif", StringComparison.Ordinal))
			{
				inAvaloniaConditional = false;
				inWpfBranch = false;
			}
			else if (inWpfBranch && s_declaredKey.Match(line) is { Success: true } declaration)
			{
				keys.Add(declaration.Groups["key"].Value);
			}
		}

		return keys;
	}

	private static Dictionary<string, KeyDefinitions> WpfDefinitions(LooklessPackage package)
	{
		Dictionary<string, KeyDefinitions> definitions = new(StringComparer.Ordinal);

		foreach (string file in Directory.EnumerateFiles(package.WpfThemes, "*.xaml"))
		{
			string name = Path.GetFileNameWithoutExtension(file);
			bool isVariant = s_wpfVariants.Contains(name);

			foreach (string key in KeysDefinedIn(XDocument.Load(file).Root!))
				Add(definitions, key, variant: isVariant ? name : null, control: isVariant ? null : name);
		}

		return definitions;
	}

	private static Dictionary<string, KeyDefinitions> AvaloniaDefinitions(LooklessPackage package)
	{
		Dictionary<string, KeyDefinitions> definitions = new(StringComparer.Ordinal);

		foreach (string file in Directory.EnumerateFiles(package.AvaloniaThemes, "*.axaml").Where(file => Path.GetFileName(file) != "Generic.axaml"))
		{
			XElement root = XDocument.Load(file).Root!;

			XElement? themeDictionaries = root.Elements()
				.SingleOrDefault(element => element.Name.LocalName == "ResourceDictionary.ThemeDictionaries");

			foreach (XElement variantDictionary in themeDictionaries?.Elements() ?? [])
			{
				string variant = VariantName((string)variantDictionary.Attribute(s_xaml + "Key")!);

				foreach (string key in KeysDefinedIn(variantDictionary))
					Add(definitions, key, variant, control: null);
			}

			foreach (
				XElement element in root.Elements()
					.Where(element =>
						element.Name.LocalName != "ResourceDictionary.ThemeDictionaries" && element.Attribute(s_xaml + "Key") is not null
					)
			)
			{
				string key = (string)element.Attribute(s_xaml + "Key")!;

				if (!key.StartsWith('{'))
					Add(definitions, key, variant: null, control: Path.GetFileNameWithoutExtension(file));
			}
		}

		return definitions;
	}

	// A variant key is a literal name, or the x:Static of the variant that the theming package declares.
	private static string VariantName(string key) => key.StartsWith('{') ? VariantKeyName().Match(key).Groups["name"].Value : key;

	// The type that the last word of a key promises, or null when the word promises none: a Thickness, a CornerRadius, or the Double of a pen size or a cell size.
	private static string? StructTypeOfName(string key)
	{
		if (
			key.EndsWith("BorderThickness", StringComparison.Ordinal)
			|| key.EndsWith("Padding", StringComparison.Ordinal)
			|| key.EndsWith("Margin", StringComparison.Ordinal)
		)
		{
			return "Thickness";
		}

		if (key.EndsWith("CornerRadius", StringComparison.Ordinal))
			return "CornerRadius";

		return
			key.EndsWith("Thickness", StringComparison.Ordinal)
			|| key.EndsWith("Radius", StringComparison.Ordinal)
			|| key.EndsWith("Size", StringComparison.Ordinal)
			? "Double"
			: null;
	}

	// Every key that a theme file of either engine defines, with the file and the local name of the element type that holds it.
	private static IEnumerable<(string File, string Key, string Type)> TypedDefinitions(LooklessPackage package)
	{
		foreach (string file in Directory.EnumerateFiles(package.WpfThemes, "*.xaml"))
		{
			foreach ((string key, string type) in TypedKeysDefinedIn(XDocument.Load(file).Root!))
				yield return (file, key, type);
		}

		if (package.WpfOnly)
			yield break;

		foreach (string file in Directory.EnumerateFiles(package.AvaloniaThemes, "*.axaml").Where(file => Path.GetFileName(file) != "Generic.axaml"))
		{
			XElement root = XDocument.Load(file).Root!;

			foreach (
				XElement scope in root.Elements()
					.Where(element => element.Name.LocalName == "ResourceDictionary.ThemeDictionaries")
					.SelectMany(element => element.Elements())
					.Append(root)
			)
			{
				foreach ((string key, string type) in TypedKeysDefinedIn(scope))
					yield return (file, key, type);
			}
		}
	}

	private static IEnumerable<string> KeysDefinedIn(XElement scope) => TypedKeysDefinedIn(scope).Select(definition => definition.Key);

	private static IEnumerable<(string Key, string Type)> TypedKeysDefinedIn(XElement scope)
	{
		foreach (XElement element in scope.Elements().Where(element => !element.Name.LocalName.Contains('.', StringComparison.Ordinal)))
		{
			string? key = (string?)element.Attribute(s_xaml + "Key");

			if (key is null)
				continue;

			if (!key.StartsWith('{'))
			{
				yield return (key, element.Name.LocalName);
				continue;
			}

			Match holderKey = ResourceKeysReference().Match(key);

			if (holderKey.Success)
				yield return (holderKey.Groups["name"].Value, element.Name.LocalName);
		}
	}

	private static void Add(Dictionary<string, KeyDefinitions> definitions, string key, string? variant, string? control)
	{
		if (!definitions.TryGetValue(key, out KeyDefinitions? found))
			definitions[key] = found = new KeyDefinitions();

		if (variant is not null)
			found.Variants.Add(variant);

		if (control is not null)
			found.Control.Add(control);
	}

	private static Dictionary<string, string> PartConstantsOf(string commonFile)
	{
		Dictionary<string, string> constants = new(StringComparer.Ordinal);

		foreach (Match match in PartNameConstant().Matches(File.ReadAllText(commonFile)))
			constants[match.Groups["role"].Value] = match.Groups["value"].Value;

		return constants;
	}

	private static HashSet<string> PartNames(string file, string attribute)
	{
		if (!File.Exists(file))
			return [];

		return
		[
			.. XDocument
				.Load(file)
				.Descendants()
				.SelectMany(element => element.Attributes())
				.Where(attr => (attr.Name.LocalName == attribute) && attr.Value.StartsWith("PART_", StringComparison.Ordinal))
				.Select(attr => attr.Value),
		];
	}

	// The states that the template of a control triggers on, as the names of their pseudo-classes: the member of an enum that a trigger names by
	// value, and a bool property that a trigger or a condition of a multi-trigger sets to True, whose name loses its Is prefix. A trigger of a template inside the template, such
	// as the one of a list item, is no state of the control, and a null or an empty value is no state.
	private static IEnumerable<string> StateTriggers(string wpfFile, string type)
	{
		// A trigger on a named part reads the state of that part, not of the themed control, and PartTriggers hands it to the allow-list.
		foreach (XElement trigger in TemplateTriggers(wpfFile, type).Where(trigger => trigger.Attribute("SourceName") is null))
		{
			string? property = (string?)trigger.Attribute("Property");
			string? value = (string?)trigger.Attribute("Value");

			if (value == "True" && property is not null)
				yield return Kebab(IsPrefix().Replace(property, string.Empty));
			else if (value is not null && value != "False" && CapitalizedWord().IsMatch(value))
				yield return Kebab(value);
		}
	}

	// The triggers that name a part of the template as their source, whatever the value they wait for.
	private static IEnumerable<XElement> PartTriggers(string wpfFile, string type) =>
		TemplateTriggers(wpfFile, type).Where(trigger => trigger.Attribute("SourceName") is not null);

	// The triggers of the templates of a control, and the conditions of its multi-triggers, that sit directly in the template.
	private static IEnumerable<XElement> TemplateTriggers(string wpfFile, string type) =>
		XDocument
			.Load(wpfFile)
			.Descendants()
			.Where(element =>
				element.Name.LocalName == "ControlTemplate"
				&& ((string?)element.Attribute("TargetType"))?.EndsWith($":{type}}}", StringComparison.Ordinal) == true
			)
			.SelectMany(template => template.Elements().Where(child => child.Name.LocalName == "ControlTemplate.Triggers"))
			.SelectMany(triggerList => triggerList.Elements())
			.SelectMany(trigger =>
				trigger.Name.LocalName switch
				{
					"Trigger" => [trigger],

					"MultiTrigger" => trigger
						.Elements()
						.Where(child => child.Name.LocalName == "MultiTrigger.Conditions")
						.SelectMany(conditions => conditions.Elements()),

					_ => [],
				}
			);

	// A selector of an Avalonia theme that starts at the themed control selects a state when the pseudo-class stands in it, alone or with others.
	private static bool SelectsState(string avaloniaText, string state) =>
		Regex.IsMatch(avaloniaText, $@"Selector=""\^[^""]*:{Regex.Escape(state)}(?![\w-])");

	private static string Kebab(string value) => InnerCapital().Replace(value, "-$1").ToLowerInvariant();

	private sealed record LooklessPackage(
		string Name,
		string Home,
		string WpfProject,
		string AvaloniaProject,
		string WpfThemes,
		string AvaloniaThemes,
		string SharedHome,
		string? Holder,
		bool WpfOnly
	);

	private sealed record PartTrigger(string Entry, string Selector, string? PseudoClass, string Reason);

	private sealed class KeyDefinitions
	{
		internal List<string> Variants { get; } = [];
		internal List<string> Control { get; } = [];
	}

	[GeneratedRegex(@"ThemeInfo\(\s*ResourceDictionaryLocation\.SourceAssembly,\s*ResourceDictionaryLocation\.SourceAssembly\s*\)")]
	private static partial Regex ThemeInfoOfSourceAssembly();

	[GeneratedRegex(@"component/Themes/(?<file>\w+\.xaml)")]
	private static partial Regex WpfThemeFile();

	[GeneratedRegex(@"/Themes/(?<file>\w+\.axaml)")]
	private static partial Regex AvaloniaThemeFile();

	[GeneratedRegex(@"shared\\(?<home>[\w.]+)\\")]
	private static partial Regex SharedHome();

	[GeneratedRegex(@"public static ResourceKey (?<key>\w+) \{ get; \} =\s*Create\(typeof\((?<owner>\w+)\), nameof\(\k<key>\)\)")]
	private static partial Regex ResourceKeyDeclaration();

	[GeneratedRegex(@"\.(?<name>\w+)\}$")]
	private static partial Regex VariantKeyName();

	[GeneratedRegex(@"ResourceKeys\.(?<name>\w+)\}$")]
	private static partial Regex ResourceKeysReference();

	[GeneratedRegex(@"internal const string (?<role>\w+)PartName = ""(?<value>[^""]+)"";")]
	private static partial Regex PartNameConstant();

	[GeneratedRegex("^Is(?=[A-Z])")]
	private static partial Regex IsPrefix();

	[GeneratedRegex("^[A-Z][a-z]+$")]
	private static partial Regex CapitalizedWord();

	[GeneratedRegex("(?<!^)([A-Z])")]
	private static partial Regex InnerCapital();
}
