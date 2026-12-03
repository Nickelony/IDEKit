using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The color theme import maps the keys of a Visual Studio Code theme file to keys of the editor, language-feature and Markdown
/// holders, and the colors that it uses for a key that a file leaves out are the Dark and Light values of the theme files, so the table
/// of the reader, the holder, the engines and the theming guide stay one list.
/// </summary>
/// <remarks>
/// The reader writes each mapping on one line of <c>EditorColorMap.cs</c> as a call of <c>Composed</c>
/// or <c>Overlay</c> with the named arguments <c>key</c>, <c>sources</c>, <c>dark</c> and <c>light</c>. The guide lists
/// the same mappings in the table below its heading <c>The keys that an import writes</c>.
/// </remarks>
public sealed partial class LooklessParityGuardTests
{
	private static readonly Regex s_importMapping = ImportMapping();

	[TestMethod]
	public void EveryKeyOfTheColorThemeImportIsAKeyOfAHolderWithTheColorsOfBothThemes()
	{
		var mappings = ReadImportMappings().Select(mapping => (mapping.Key, mapping.Dark, mapping.Light)).ToList();

		// A key belongs to the package whose holder declares it, and the theme files of that package hold its colors.
		string[] importedPackages = ["Nickelony.CodeKit.Editor", "Nickelony.CodeKit.LanguageFeatures", "Nickelony.CodeKit.Markdown"];

		List<(LooklessPackage Package, HashSet<string> Keys)> holders =
		[
			.. Packages()
				.Where(package => importedPackages.Contains(package.Name))
				.Select(package => (package, new HashSet<string>(KeysOf(package.Holder!).Keys))),
		];

		Assert.HasCount(importedPackages.Length, holders, "A package that the import colors has no holder that the guard can read.");

		Dictionary<string, (string Engine, string Variant, Dictionary<string, uint> Colors)[]> themes = [];
		List<string> violations = [];

		foreach ((string key, string darkText, string lightText) in mappings)
		{
			LooklessPackage[] owners = [.. holders.Where(holder => holder.Keys.Contains(key)).Select(holder => holder.Package)];

			if (owners.Length != 1)
			{
				violations.Add($"{key}: the reader maps it, and {owners.Length} holders of the imported packages declare such a key.");
				continue;
			}

			LooklessPackage owner = owners[0];

			if (!themes.TryGetValue(owner.Name, out (string Engine, string Variant, Dictionary<string, uint> Colors)[]? ownerThemes))
			{
				themes[owner.Name] = ownerThemes =
				[
					("WPF", "Dark", ThemeColorsOfWpf(owner, "Dark")),
					("WPF", "Light", ThemeColorsOfWpf(owner, "Light")),
					("Avalonia", "Dark", ThemeColorsOfAvalonia(owner, "Dark")),
					("Avalonia", "Light", ThemeColorsOfAvalonia(owner, "Light")),
				];
			}

			foreach ((string engine, string variant, Dictionary<string, uint> colors) in ownerThemes)
			{
				string text = variant == "Dark" ? darkText : lightText;

				if (!colors.TryGetValue(key, out uint expected))
					violations.Add($"{key}: the {engine} {variant} theme defines no color for the key.");
				else if (ParseThemeColor(text) is not uint actual || actual != expected)
					violations.Add($"{key}: the reader holds {text} for {variant} and the {engine} {variant} theme holds #{expected:X8}.");
			}
		}

		Assert.IsNotEmpty(mappings, "EditorColorMap.cs holds no mapping in the form the guard reads.");
		Assert.IsEmpty(violations.Distinct().ToList(), Report("Color theme import", [.. violations.Distinct()]));
	}

	[TestMethod]
	public void TheThemingGuideListsTheKeysOfTheColorThemeImportInOrder()
	{
		var mapped = ReadImportMappings()
			.Select(mapping => $"{string.Join(", then ", mapping.Sources.Select(source => $"`{source}`"))} -> `{mapping.Key}`")
			.ToList();

		string[] lines = File.ReadAllLines(RepositoryPaths.Below("docs", "ThemingGuide.md"));
		int heading = Array.FindIndex(lines, line => line == "### The keys that an import writes");

		Assert.IsGreaterThanOrEqualTo(0, heading, "docs/ThemingGuide.md has no section 'The keys that an import writes'.");

		List<string> listed = [];

		foreach (string line in lines.Skip(heading + 1).SkipWhile(line => !line.StartsWith('|')).TakeWhile(line => line.StartsWith('|')).Skip(2))
		{
			string[] cells = line.Split('|', StringSplitOptions.TrimEntries);

			if (cells.Length >= 4)
				listed.Add($"{cells[1]} -> {cells[2]}");
		}

		Assert.AreSequenceEqual(mapped, listed, "The table of the theming guide differs from the mappings of EditorColorMap.cs, in the same order.");
	}

	private static List<(string Key, string[] Sources, string Dark, string Light)> ReadImportMappings()
	{
		string text = File.ReadAllText(RepositoryPaths.Below("src", "CodeKit", "ColorThemes", "Nickelony.CodeKit.ColorThemes", "EditorColorMap.cs"));

		return
		[
			.. s_importMapping
				.Matches(text)
				.Select(match =>
					(match.Groups["key"].Value, match.Groups["sources"].Value.Split('|'), match.Groups["dark"].Value, match.Groups["light"].Value)
				),
		];
	}

	private static Dictionary<string, uint> ThemeColorsOfWpf(LooklessPackage package, string variant)
	{
		Dictionary<string, uint> colors = [];

		foreach (XElement element in XDocument.Load(Path.Combine(package.WpfThemes, variant + ".xaml")).Root!.Elements())
		{
			string? key = (string?)element.Attribute(s_xaml + "Key");
			Match holderKey = ImportedKeyReference().Match(key ?? string.Empty);

			if (holderKey.Success && ParseThemeColor((string?)element.Attribute("Color")) is uint color)
				colors[holderKey.Groups["name"].Value] = color;
		}

		return colors;
	}

	private static Dictionary<string, uint> ThemeColorsOfAvalonia(LooklessPackage package, string variant)
	{
		Dictionary<string, uint> colors = [];

		foreach (string file in Directory.EnumerateFiles(package.AvaloniaThemes, "*.axaml").Where(file => Path.GetFileName(file) != "Generic.axaml"))
		{
			XElement? themeDictionaries = XDocument
				.Load(file)
				.Root!.Elements()
				.SingleOrDefault(element => element.Name.LocalName == "ResourceDictionary.ThemeDictionaries");

			XElement? dictionary = themeDictionaries?.Elements().SingleOrDefault(element => (string?)element.Attribute(s_xaml + "Key") == variant);

			foreach (XElement element in dictionary?.Elements() ?? [])
			{
				if ((string?)element.Attribute(s_xaml + "Key") is { } key && ParseThemeColor((string?)element.Attribute("Color")) is uint color)
					colors[key] = color;
			}
		}

		return colors;
	}

	[GeneratedRegex(
		@"(?:Composed|Overlay)\(\s*key:\s*""(?<key>\w+)"",\s*sources:\s*""(?<sources>[^""]+)"",\s*dark:\s*""(?<dark>#[0-9A-Fa-f]+)"",\s*light:\s*""(?<light>#[0-9A-Fa-f]+)""",
		RegexOptions.Compiled
	)]
	private static partial Regex ImportMapping();

	[GeneratedRegex(@"ResourceKeys\.(?<name>\w+)\}$")]
	private static partial Regex ImportedKeyReference();
}
