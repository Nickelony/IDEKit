using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The WPF and the Avalonia half of a package that holds a lookless control stay one design: the key holder is the one declaration
/// of the keys, and each engine's theme files define them in every variant; each part constant of a control is named by the template of each engine;
/// a state that WPF triggers on is a pseudo-class of Avalonia that the control sets; and the WPF package ships the Classic and the empty Aero files
/// that select high contrast.
/// </summary>
/// <remarks>
/// A WPF package is found by its <c>Themes/Light.xaml</c>, its Avalonia twin by the name with <c>.Avalonia</c> for <c>.Wpf</c>, and its key
/// holder by the <c>shared</c> home that the WPF project compiles. A key that every variant of an engine defines is a variant key. A key whose value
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

	// The names of the control types that a default template gives a part; a role never ends in one, because a host may swap the type.
	private static readonly string[] s_typeWords = ["TextBox", "ToggleButton", "CheckBox", "Button", "Box", "Panel", "Border", "Presenter", "TextBlock", "ScrollBar", "Icon"];

	// A key the holder declares that the theme files of an engine do not define, keyed "{package}: {key}".
	private static readonly AllowList s_undefinedKeys = new(
		"undefined keys",

		(
			"Nickelony.Toolkit.MessageBox: MessageBoxContentButtonStyle",
			"The WPF style of the message box buttons, which a host defines to style them apart from its other buttons; the theme leaves the buttons to the style of the button type. Avalonia styles the class that the box adds to each button."
		),

		(
			"Nickelony.Toolkit.MessageBox: MessageBoxWindowStyle",
			"The WPF style of the message box window, which a host defines to restyle the window because an implicit style for Window never reaches a derived type; the theme defines none. Avalonia styles the class that the window carries."
		),

		(
			"Nickelony.CodeKit.Editor: DiagnosticTagColorizerDeprecatedStrikeBrush",
			"The brush of the line through deprecated text, which a host defines to color the line apart from the text; without it the line takes the color of the text it crosses."
		),

		(
			"Nickelony.CodeKit.Editor: DiagnosticTagColorizerUnnecessaryOpacity",
			"The opacity of unnecessary text, which a host defines to fade it more or less; the colorizer fades by the default its key documents in every variant."
		)
	);

	// A key that only the WPF theme defines, keyed "{package}: {key}": Avalonia reaches the same part of the look another way.
	private static readonly AllowList s_wpfOnlyKeys = new(
		"WPF-only keys",

		(
			"Nickelony.CodeKit.Editor: EditorSurfaceStyle",
			"The WPF style of the text editor, which the code that creates an editor applies by key because a style of this assembly never reaches an engine type; Avalonia selects the style class that EditorSurface.ApplyStyle adds."
		),

		(
			"Nickelony.CodeKit.Editor: EditorSurfaceTextAreaStyle",
			"The WPF style of the text area of an editor, applied by key like the style of the editor; Avalonia styles the text area through the same style class."
		),

		(
			"Nickelony.CodeKit.Editor: EditorSurfaceTextViewStyle",
			"The WPF style of the text view of an editor, applied by key like the style of the editor; Avalonia styles the text view through the same style class."
		),

		(
			"Nickelony.Toolkit.TreeList: TreeListViewEditSelectionBrush",
			"The WPF text boxes of the rename and filter inputs take their selection fill from the key; the Avalonia text box draws its own selection from the Fluent accent."
		),

		(
			"Nickelony.CodeKit.Editor: EditorSurfaceSelectionForeground",
			"The WPF Classic dictionary recolors the selected text with the system highlight text color, and Light and Dark keep the colors of the syntax; the Avalonia binding keeps them in every variant."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterTooltipBackground",
			"AvaloniaEdit builds no completion tooltip, so the binding has no tooltip to style."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterTooltipForeground",
			"AvaloniaEdit builds no completion tooltip, so the binding has no tooltip to style."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterTooltipBorderBrush",
			"AvaloniaEdit builds no completion tooltip, so the binding has no tooltip to style."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterTooltipBorderThickness",
			"AvaloniaEdit builds no completion tooltip, so the binding has no tooltip to style."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterTooltipPadding",
			"AvaloniaEdit builds no completion tooltip, so the binding has no tooltip to style."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterTooltipStyle",
			"AvaloniaEdit builds no completion tooltip, so the binding has no tooltip to style."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CodeActionPresenterMenuStyle",
			"The WPF style of the code-action menu, which the presenter applies by key because a style of this assembly never reaches a platform type; Avalonia selects the style class that the presenter adds to the menu."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: BreadcrumbBarSegmentStyle",
			"The WPF style of a segment of the breadcrumb bar, which the bar applies by key because a style of this assembly never reaches a platform type; Avalonia selects the style class that the bar adds to the segment."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: BreadcrumbBarMenuStyle",
			"The WPF style of the list of the sibling symbols of a segment, applied by key like the style of a segment; Avalonia selects the style class that the bar adds to the list."
		),

		(
			"Nickelony.CodeKit.LanguageFeatures: CompletionPresenterWindowStyle",
			"The WPF style of the frame of the completion window, which the popup applies by key because a style of this assembly never reaches an engine type; Avalonia selects the style class that the completion presenter adds to the completion list."
		)
	);

	[TestMethod]
	public void EveryLooklessPackageHasAnAvaloniaTwinAndAKeyHolder()
	{
		List<string> violations = [];

		foreach (LooklessPackage package in Packages())
		{
			if (!Directory.Exists(package.AvaloniaThemes))
				violations.Add($"{package.Name}: the WPF package has theme files and the Avalonia package has no Themes folder.");

			if (package.Holder is null)
				violations.Add($"{package.Name}: the shared home '{package.Home}' holds no '*ResourceKeys.cs' key holder.");
		}

		Assert.IsEmpty(violations, Report("Lookless packages", violations));
	}

	[TestMethod]
	public void TheKeyHolderIsTheOneDeclarationOfTheKeysAndEachEngineDefinesThemInEveryVariant()
	{
		List<string> violations = [];

		foreach (LooklessPackage package in Packages().Where(package => package.Holder is not null))
		{
			Dictionary<string, string> declared = KeysOf(package.Holder!);

			Dictionary<string, KeyDefinitions> wpf = WpfDefinitions(package);
			Dictionary<string, KeyDefinitions> avalonia = AvaloniaDefinitions(package);

			foreach (string key in declared.Keys.Order(StringComparer.Ordinal))
			{
				string entry = $"{package.Name}: {key}";

				if (!wpf.ContainsKey(key) && !avalonia.ContainsKey(key))
				{
					if (!s_undefinedKeys.Allows(entry))
						violations.Add($"{entry}: the holder declares the key and no theme file of either engine defines it.");

					continue;
				}

				if (s_wpfOnlyKeys.Allows(entry))
				{
					CheckEngine(package, engine: "WPF", key, definitions: wpf, variants: [], violations);

					if (avalonia.ContainsKey(key))
						violations.Add($"{entry}: the key is listed as WPF-only and the Avalonia theme files define it.");

					continue;
				}

				CheckEngine(package, engine: "WPF", key, definitions: wpf, variants: s_wpfVariants, violations);
				CheckEngine(package, engine: "Avalonia", key, definitions: avalonia, variants: s_avaloniaVariants, violations);

				bool wpfVariant = wpf.TryGetValue(key, out KeyDefinitions? w) && w.Variants.Count > 0;
				bool avaloniaVariant = avalonia.TryGetValue(key, out KeyDefinitions? a) && a.Variants.Count > 0;

				if (wpfVariant != avaloniaVariant)
					violations.Add($"{entry}: one engine defines the key per variant and the other once; both use one form for a key.");
			}

			foreach (string key in wpf.Keys.Concat(avalonia.Keys).Distinct(StringComparer.Ordinal).Where(key => !declared.ContainsKey(key)).Order(StringComparer.Ordinal))
				violations.Add($"{package.Name}: {key} is defined in a theme file and the holder does not declare it.");

			string ownerPrefixViolation = string.Join(
				", ",
				declared.Where(pair => !pair.Key.StartsWith(pair.Value, StringComparison.Ordinal)).Select(pair => pair.Key)
			);

			if (ownerPrefixViolation.Length > 0)
				violations.Add($"{package.Name}: the keys {ownerPrefixViolation} do not start with the name of their owner type.");
		}

		violations.AddRange(s_undefinedKeys.UnmatchedMessages(Guard));
		violations.AddRange(s_wpfOnlyKeys.UnmatchedMessages(Guard));

		Assert.IsEmpty(violations, Report("Keys", violations));
	}

	[TestMethod]
	public void EveryPartConstantIsNamedByTheTemplateOfEachEngine_AndEveryPartOfATemplateHasAConstant()
	{
		List<string> violations = [];
		int controls = 0;

		foreach (LooklessPackage package in Packages())
		{
			foreach (string file in Directory.EnumerateFiles(package.SharedHome, "*.Common.cs", SearchOption.AllDirectories))
			{
				string type = Path.GetFileName(file)[..^".Common.cs".Length];
				Dictionary<string, string> constants = PartConstantsOf(file);

				foreach ((string role, string value) in constants)
				{
					if (value != $"PART_{role}")
						violations.Add($"{package.Name}: {type}.{role}PartName is '{value}', and a part is named 'PART_' and its role.");

					if (s_typeWords.FirstOrDefault(word => role.EndsWith(word, StringComparison.Ordinal) && role.Length > word.Length) is { } typeWord)
						violations.Add($"{package.Name}: {type}.{role}PartName ends in the type word '{typeWord}', and a part is named for its role and never for the type that the template gives it.");
				}

				HashSet<string> wpfNames = PartNames(Path.Combine(package.WpfThemes, type + ".xaml"), "Name");
				HashSet<string> avaloniaNames = PartNames(Path.Combine(package.AvaloniaThemes, type + ".axaml"), "Name");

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

		Assert.IsGreaterThan(0, controls, "No lookless control with a part was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Template parts", violations));
	}

	[TestMethod]
	public void AStateThatWpfTriggersOnIsAPseudoClassThatAvaloniaSelectsAndTheControlSets()
	{
		List<string> violations = [];
		int states = 0;

		foreach (LooklessPackage package in Packages())
		{
			foreach (string wpfFile in Directory.EnumerateFiles(package.WpfThemes, "*.xaml").Where(file => File.ReadAllText(file).Contains("ControlTemplate.Triggers", StringComparison.Ordinal)))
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

					if (!SelectsState(avaloniaText, state))
						violations.Add($"{package.Name}: WPF triggers on the state '{state}' of {type}, and the Avalonia theme selects no '^:{state}'.");

					if (!code.Contains($"\":{state}\"", StringComparison.Ordinal))
						violations.Add($"{package.Name}: the Avalonia {type} never sets the pseudo-class ':{state}'.");
				}
			}
		}

		Assert.IsGreaterThan(0, states, "No state trigger was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("States", violations));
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

			if (!File.Exists(assemblyInfo) || !Regex.IsMatch(File.ReadAllText(assemblyInfo), @"ThemeInfo\(\s*ResourceDictionaryLocation\.SourceAssembly,\s*ResourceDictionaryLocation\.SourceAssembly\s*\)"))
				violations.Add($"{package.Name}: the assembly lacks ThemeInfo(SourceAssembly, SourceAssembly), so WPF reads neither Generic.xaml nor Classic.xaml from it.");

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
					violations.Add($"{package.Name}: Classic.xaml gives '{brush.Attribute(s_xaml + "Key")?.Value}' the color '{color}' and not a SystemColors member.");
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

			foreach (Match match in Regex.Matches(text, @"component/Themes/(?<file>\w+\.xaml)"))
			{
				if (!File.Exists(Path.Combine(package.WpfThemes, match.Groups["file"].Value)))
					violations.Add($"{package.Name}: the holder names the WPF theme file {match.Groups["file"].Value}, which does not exist.");
			}

			foreach (Match match in Regex.Matches(text, @"/Themes/(?<file>\w+\.axaml)"))
			{
				if (!File.Exists(Path.Combine(package.AvaloniaThemes, match.Groups["file"].Value)))
					violations.Add($"{package.Name}: the holder names the Avalonia theme file {match.Groups["file"].Value}, which does not exist.");
			}
		}

		Assert.IsEmpty(violations, Report("Theme files", violations));
	}

	// The Avalonia project of a WPF project: its sibling folder in the Toolkit family, and the same name in the Avalonia folder beside the Wpf folder in the CodeKit family.
	private static string AvaloniaTwin(string wpfProject)
	{
		string name = Path.GetFileName(wpfProject)[..^".Wpf".Length] + ".Avalonia";
		string parent = Path.GetDirectoryName(wpfProject)!;

		return Path.GetFileName(parent) == "Wpf" ? Path.Combine(Path.GetDirectoryName(parent)!, "Avalonia", name) : Path.Combine(parent, name);
	}

	// The control file of the Avalonia project: directly in the project folder, or in the folder of its slice.
	private static string AvaloniaCodeFile(LooklessPackage package, string type) =>
		Directory.EnumerateFiles(package.AvaloniaProject, type + ".cs", SearchOption.AllDirectories).First(file => !file.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar, StringComparison.Ordinal));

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
			string csproj = Directory.GetFiles(wpfProject, "*.csproj").Single();

			Match home = Regex.Match(File.ReadAllText(csproj), @"shared\\(?<home>[\w.]+)\\");

			string sharedHome = RepositoryPaths.Below("shared", home.Groups["home"].Value);
			string? holder = Directory.Exists(sharedHome) ? Directory.EnumerateFiles(sharedHome, "*ResourceKeys.cs").SingleOrDefault() : null;

			packages.Add(
				new LooklessPackage(
					Name: Path.GetFileName(wpfProject)[..^".Wpf".Length],
					Home: home.Groups["home"].Value,
					wpfProject,
					avaloniaProject,
					WpfThemes: themes,
					AvaloniaThemes: Path.Combine(avaloniaProject, "Themes"),
					sharedHome,
					holder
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

		foreach (Match match in Regex.Matches(text, @"public static ResourceKey (?<key>\w+) \{ get; \} =\s*Create\(typeof\((?<owner>\w+)\), nameof\(\k<key>\)\)"))
			keys[match.Groups["key"].Value] = match.Groups["owner"].Value;

		Assert.IsNotEmpty(keys, $"The holder {holder} declares no key in the form 'Create(typeof(Owner), nameof(Key))'.");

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
			XElement? themeDictionaries = root.Elements().SingleOrDefault(element => element.Name.LocalName == "ResourceDictionary.ThemeDictionaries");

			foreach (XElement variantDictionary in themeDictionaries?.Elements() ?? [])
			{
				string variant = VariantName((string)variantDictionary.Attribute(s_xaml + "Key")!);

				foreach (string key in KeysDefinedIn(variantDictionary))
					Add(definitions, key, variant, control: null);
			}

			foreach (XElement element in root.Elements().Where(element => element.Name.LocalName != "ResourceDictionary.ThemeDictionaries" && element.Attribute(s_xaml + "Key") is not null))
			{
				string key = (string)element.Attribute(s_xaml + "Key")!;

				if (!key.StartsWith('{'))
					Add(definitions, key, variant: null, control: Path.GetFileNameWithoutExtension(file));
			}
		}

		return definitions;
	}

	// A variant key is a literal name, or the x:Static of the variant that the theming package declares.
	private static string VariantName(string key) => key.StartsWith('{') ? Regex.Match(key, @"\.(?<name>\w+)\}$").Groups["name"].Value : key;

	// The type that the last word of a key promises, or null when the word promises none: a Thickness, a CornerRadius, or the Double of a pen size.
	private static string? StructTypeOfName(string key)
	{
		if (key.EndsWith("BorderThickness", StringComparison.Ordinal) || key.EndsWith("Padding", StringComparison.Ordinal) || key.EndsWith("Margin", StringComparison.Ordinal))
			return "Thickness";

		if (key.EndsWith("CornerRadius", StringComparison.Ordinal))
			return "CornerRadius";

		return key.EndsWith("Thickness", StringComparison.Ordinal) || key.EndsWith("Radius", StringComparison.Ordinal) ? "Double" : null;
	}

	// Every key that a theme file of either engine defines, with the file and the local name of the element type that holds it.
	private static IEnumerable<(string File, string Key, string Type)> TypedDefinitions(LooklessPackage package)
	{
		foreach (string file in Directory.EnumerateFiles(package.WpfThemes, "*.xaml"))
		{
			foreach ((string key, string type) in TypedKeysDefinedIn(XDocument.Load(file).Root!))
				yield return (file, key, type);
		}

		foreach (string file in Directory.EnumerateFiles(package.AvaloniaThemes, "*.axaml").Where(file => Path.GetFileName(file) != "Generic.axaml"))
		{
			XElement root = XDocument.Load(file).Root!;

			foreach (XElement scope in root.Elements().Where(element => element.Name.LocalName == "ResourceDictionary.ThemeDictionaries").SelectMany(element => element.Elements()).Append(root))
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

			Match holderKey = Regex.Match(key, @"ResourceKeys\.(?<name>\w+)\}$");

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

		foreach (Match match in Regex.Matches(File.ReadAllText(commonFile), @"internal const string (?<role>\w+)PartName = ""(?<value>[^""]+)"";"))
			constants[match.Groups["role"].Value] = match.Groups["value"].Value;

		return constants;
	}

	private static HashSet<string> PartNames(string file, string attribute)
	{
		if (!File.Exists(file))
			return [];

		return [.. XDocument.Load(file).Descendants().SelectMany(element => element.Attributes()).Where(attr => (attr.Name.LocalName == attribute) && attr.Value.StartsWith("PART_", StringComparison.Ordinal)).Select(attr => attr.Value)];
	}

	// The states that the template of a control triggers on, as the names of their pseudo-classes: the member of an enum that a trigger names by
	// value, and a bool property that a trigger or a condition of a multi-trigger sets to True, whose name loses its Is prefix. A trigger of a template inside the template, such
	// as the one of a list item, is no state of the control, and a null or an empty value is no state.
	private static IEnumerable<string> StateTriggers(string wpfFile, string type)
	{
		IEnumerable<XElement> triggers = XDocument
			.Load(wpfFile)
			.Descendants()
			.Where(element =>
				element.Name.LocalName == "ControlTemplate"
				&& ((string?)element.Attribute("TargetType"))?.EndsWith($":{type}}}", StringComparison.Ordinal) == true
			)
			.SelectMany(template => template.Elements().Where(child => child.Name.LocalName == "ControlTemplate.Triggers"))
			.SelectMany(triggerList => triggerList.Elements())
			.SelectMany(trigger => trigger.Name.LocalName switch
			{
				"Trigger" => [trigger],
				"MultiTrigger" => trigger.Elements().Where(child => child.Name.LocalName == "MultiTrigger.Conditions").SelectMany(conditions => conditions.Elements()),
				_ => [],
			});

		foreach (XElement trigger in triggers)
		{
			string? property = (string?)trigger.Attribute("Property");
			string? value = (string?)trigger.Attribute("Value");

			if (value == "True" && property is not null)
				yield return Kebab(Regex.Replace(property, "^Is(?=[A-Z])", string.Empty));
			else if (value is not null && value != "False" && Regex.IsMatch(value, "^[A-Z][a-z]+$"))
				yield return Kebab(value);
		}
	}

	// A selector of an Avalonia theme that starts at the themed control selects a state when the pseudo-class stands in it, alone or with others.
	private static bool SelectsState(string avaloniaText, string state) =>
		Regex.IsMatch(avaloniaText, $@"Selector=""\^[^""]*:{Regex.Escape(state)}(?![\w-])");

	private static string Kebab(string value) => Regex.Replace(value, "(?<!^)([A-Z])", "-$1").ToLowerInvariant();

	private sealed record LooklessPackage(
		string Name,
		string Home,
		string WpfProject,
		string AvaloniaProject,
		string WpfThemes,
		string AvaloniaThemes,
		string SharedHome,
		string? Holder
	);

	private sealed class KeyDefinitions
	{
		internal List<string> Variants { get; } = [];
		internal List<string> Control { get; } = [];
	}
}
