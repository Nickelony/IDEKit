using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// The color that a drawn surface falls back to while no theme answers its key is the Light value of that key,
/// so a host that includes no theme sees the Light look, and a value has one home that this part of the guard keeps
/// in step.
/// </summary>
/// <remarks>
/// A drawn surface passes a key and a fallback to <c>ThemeResourceSource</c>, <c>ThemePenSource</c>,
/// <c>ThemedTextRunStyle</c> or the constructor of <c>LineStatusIconMarginBase</c>. The fallback is a static
/// field named <c>s_fallback...</c> of the same file, written as an <c>ArgbColor</c> or an engine <c>Color</c>,
/// which the guard reads as text and compares with the Light entry of the key in every engine.
/// A key that no theme defines is skipped, and a key that a theme leaves to a host is skipped for that engine
/// and compared in the other. The guard reads the files below <c>shared</c> and the theme folder
/// of the Avalonia editor package, where the scroll bar follower lives.
/// </remarks>
public sealed partial class LooklessParityGuardTests
{
	private static readonly Regex s_fallbackSite = FallbackSite();

	private static readonly Regex s_numberKey = NumberKeySuffix();

	private static readonly Regex s_keyArgument = KeyArgument();

	private static readonly Regex[] s_colorForms = [ArgbColorConstruction(), ArgbColorFromRgbCall(), ColorFromArgbCall(), ColorFromRgbCall()];

	[TestMethod]
	public void EveryColorFallbackInCodeIsTheLightValueOfItsKeyInBothEngines()
	{
		List<string> violations = [];
		int sites = 0;

		Dictionary<string, uint> wpfLight = [];
		Dictionary<string, uint> avaloniaLight = [];

		foreach (LooklessPackage package in Packages())
		{
			foreach ((string key, uint color) in LightColorsOfWpf(package))
				wpfLight[key] = color;

			foreach ((string key, uint color) in package.WpfOnly ? [] : LightColorsOfAvalonia(package))
				avaloniaLight[key] = color;
		}

		string[] roots =
		[
			RepositoryPaths.Below("shared"),
			RepositoryPaths.Below("src", "CodeKit", "Editor", "Nickelony.CodeKit.Editor.Avalonia", "Themes"),
		];

		foreach (string file in roots.SelectMany(root => RepositoryModel.EnumerateFiles(root, "*.cs")))
		{
			string text = File.ReadAllText(file);

			foreach (Match site in s_fallbackSite.Matches(text))
			{
				List<string> arguments = SplitArguments(text, site.Index + site.Length);
				int keyIndex = site.Value.StartsWith(": base", StringComparison.Ordinal) ? 0 : 1;

				Match keyMatch = arguments.Count > keyIndex + 1 ? s_keyArgument.Match(arguments[keyIndex]) : Match.Empty;

				if (!keyMatch.Success)
					continue;

				string key = keyMatch.Groups["key"].Value;

				// A key that no theme defines has no Light value to repeat, and a key of a number is no color.
				if (s_undefinedKeys.Entries.Any(entry => entry.EndsWith(": " + key, StringComparison.Ordinal)) || s_numberKey.IsMatch(key))
					continue;

				// A key that a theme of one engine leaves to a host has no Light value to repeat there; the row names that engine.
				string[] enginesThatLeaveIt =
				[
					.. s_hostDefinedKeys
						.Entries.Where(entry => entry.EndsWith(": " + key, StringComparison.Ordinal))
						.Select(entry => entry[..entry.IndexOf(':', StringComparison.Ordinal)]),
				];

				sites++;

				string fallback = arguments[keyIndex + 1];
				string where = $"{Path.GetFileName(file)}: {key}";

				if (!FallbackFieldName().IsMatch(fallback))
				{
					violations.Add($"{where}: the fallback '{fallback}' is no static field named s_fallback..., so the guard cannot read its color.");
					continue;
				}

				if (ReadFallbackColor(text, fallback) is not uint color)
				{
					violations.Add($"{where}: the field {fallback} is not an ArgbColor or a Color written with its literal channels.");
					continue;
				}

				foreach ((string engine, Dictionary<string, uint> light) in new[] { ("WPF", wpfLight), ("Avalonia", avaloniaLight) })
				{
					if (enginesThatLeaveIt.Contains(engine))
						continue;

					if (!light.TryGetValue(key, out uint expected))
						violations.Add($"{where}: the {engine} Light theme defines no color for the key.");
					else if (expected != color)
						violations.Add($"{where}: the fallback is #{color:X8} and the {engine} Light entry is #{expected:X8}.");
				}
			}
		}

		Assert.IsGreaterThan(0, sites, "No fallback site was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Color fallbacks", violations));
	}

	[TestMethod]
	public void ADrawnSurfaceLooksNoResourceUpItself()
	{
		string[] drawnTypes =
		[
			": IBackgroundRenderer",
			"DocumentColorizingTransformer",
			"VisualLineElementGenerator",
			"IVisualLineTransformer",
			"LineStatusMarginBase",
			"LineStatusIconMarginBase",
			": AbstractMargin",
		];

		string[] lookups = ["TryFindResource(", "FindResource(", "GetResourceObservable(", "SetResourceReference("];

		List<string> violations = [];
		int surfaces = 0;

		foreach (string home in new[] { "Editor", "Editor.LanguageFeatures", "Editor.Documents.Views" })
		{
			foreach (string file in RepositoryModel.EnumerateFiles(RepositoryPaths.Below("shared", home), "*.cs"))
			{
				string text = File.ReadAllText(file);

				if (
					!drawnTypes.Any(type => text.Contains(type, StringComparison.Ordinal))
					&& !text.Contains("partial class OverviewRuler", StringComparison.Ordinal)
				)
				{
					continue;
				}

				surfaces++;

				foreach (string lookup in lookups.Where(lookup => text.Contains(lookup, StringComparison.Ordinal)))
				{
					violations.Add(
						$"{Path.GetFileName(file)} draws and calls {lookup}; a drawn surface reads a ThemeResourceSource, which caches the value."
					);
				}
			}
		}

		Assert.IsGreaterThan(0, surfaces, "No drawn surface was found, so the guard checks nothing.");
		Assert.IsEmpty(violations, Report("Drawn surfaces", violations));
	}

	[TestMethod]
	public void TheBracketColorizerReadsTheDepthKeysThatTheHolderDeclares()
	{
		string colorizer = File.ReadAllText(RepositoryPaths.Below("shared", "Editor", "Brackets", "BracketPairColorizer.cs"));
		string holder = File.ReadAllText(RepositoryPaths.Below("shared", "Editor", "EditorResourceKeys.cs"));

		HashSet<string> read = [.. BracketDepthKeyReference().Matches(colorizer).Select(match => match.Groups["key"].Value)];

		HashSet<string> declared =
		[
			.. BracketDepthKeyDeclaration().Matches(holder)
				.Select(match => match.Groups["key"].Value),
		];

		Assert.IsNotEmpty(declared);

		Assert.IsTrue(
			read.SetEquals(declared),
			$"The colorizer reads {string.Join(", ", read.Order())} and the holder declares {string.Join(", ", declared.Order())}."
		);

		int highest = declared.Select(key => int.Parse(Digits().Match(key).Value, CultureInfo.InvariantCulture)).Max();

		Assert.AreEqual(declared.Count, highest, "The depth keys count from 1 with no gap.");
	}

	// The arguments of a call as text, split at the commas of the top level; the position is the first character after the opening parenthesis.
	private static List<string> SplitArguments(string text, int start)
	{
		List<string> arguments = [];

		int depth = 0;
		int argumentStart = start;

		for (int index = start; index < text.Length; index++)
		{
			char character = text[index];

			if (character == '"')
			{
				index++;

				while (index < text.Length && text[index] != '"')
					index += text[index] == '\\' ? 2 : 1;

				continue;
			}

			if (character is '(' or '[' or '{')
			{
				depth++;
			}
			else if (character is ')' or ']' or '}')
			{
				if (depth == 0)
				{
					arguments.Add(text[argumentStart..index].Trim());
					return arguments;
				}

				depth--;
			}
			else if (character == ',' && depth == 0)
			{
				arguments.Add(text[argumentStart..index].Trim());
				argumentStart = index + 1;
			}
		}

		return arguments;
	}

	private static uint? ReadFallbackColor(string text, string field)
	{
		Match declaration = Regex.Match(text, $@"\b{Regex.Escape(field)}\s*=\s*(?<expression>[^;]+);");

		if (!declaration.Success)
			return null;

		string expression = declaration.Groups["expression"].Value;

		foreach (Regex form in s_colorForms)
		{
			Match match = form.Match(expression);

			if (!match.Success)
				continue;

			uint alpha = match.Groups["a"].Success ? Channel(match.Groups["a"].Value) : 0xFF;

			return (alpha << 24)
				| (Channel(match.Groups["r"].Value) << 16)
				| (Channel(match.Groups["g"].Value) << 8)
				| Channel(match.Groups["b"].Value);
		}

		return null;
	}

	private static uint Channel(string literal)
	{
		return literal.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
			? uint.Parse(literal[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture)
			: uint.Parse(literal, CultureInfo.InvariantCulture);
	}

	// A color written as #RRGGBB or #AARRGGBB, as the theme files write it.
	private static uint? ParseThemeColor(string? text)
	{
		if (text is null || !HexThemeColor().IsMatch(text))
			return null;

		uint value = uint.Parse(text[1..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);

		return text.Length == 7 ? 0xFF000000u | value : value;
	}

	private static IEnumerable<(string Key, uint Color)> LightColorsOfWpf(LooklessPackage package)
	{
		foreach (XElement element in XDocument.Load(Path.Combine(package.WpfThemes, "Light.xaml")).Root!.Elements())
		{
			string? key = (string?)element.Attribute(s_xaml + "Key");
			Match holderKey = Regex.Match(key ?? string.Empty, @"ResourceKeys\.(?<name>\w+)\}$");

			if (holderKey.Success && ParseThemeColor((string?)element.Attribute("Color")) is uint color)
				yield return (holderKey.Groups["name"].Value, color);
		}
	}

	private static IEnumerable<(string Key, uint Color)> LightColorsOfAvalonia(LooklessPackage package)
	{
		foreach (string file in Directory.EnumerateFiles(package.AvaloniaThemes, "*.axaml").Where(file => Path.GetFileName(file) != "Generic.axaml"))
		{
			XElement? themeDictionaries = XDocument
				.Load(file)
				.Root!.Elements()
				.SingleOrDefault(element => element.Name.LocalName == "ResourceDictionary.ThemeDictionaries");

			XElement? light = themeDictionaries?.Elements().SingleOrDefault(element => (string?)element.Attribute(s_xaml + "Key") == "Light");

			foreach (XElement element in light?.Elements() ?? [])
			{
				if ((string?)element.Attribute(s_xaml + "Key") is { } key && ParseThemeColor((string?)element.Attribute("Color")) is uint color)
					yield return (key, color);
			}
		}
	}

	[GeneratedRegex(@"(?:new ThemeResourceSource<\w+>|new ThemePenSource|new ThemedTextRunStyle|: base)\(", RegexOptions.Compiled)]
	private static partial Regex FallbackSite();

	[GeneratedRegex(@"(Thickness|Opacity|Radius|Size)(Active)?$", RegexOptions.Compiled)]
	private static partial Regex NumberKeySuffix();

	[GeneratedRegex(@"^\w*ResourceKeys\.(?<key>\w+)$", RegexOptions.Compiled)]
	private static partial Regex KeyArgument();

	[GeneratedRegex(@"new ArgbColor\(\s*A:\s*(?<a>\w+),\s*R:\s*(?<r>\w+),\s*G:\s*(?<g>\w+),\s*B:\s*(?<b>\w+)\s*\)", RegexOptions.Compiled)]
	private static partial Regex ArgbColorConstruction();

	[GeneratedRegex(@"ArgbColor\.FromRgb\(\s*(?<r>\w+),\s*(?<g>\w+),\s*(?<b>\w+)\s*\)", RegexOptions.Compiled)]
	private static partial Regex ArgbColorFromRgbCall();

	[GeneratedRegex(@"Color\.FromArgb\(\s*a:\s*(?<a>\w+),\s*r:\s*(?<r>\w+),\s*g:\s*(?<g>\w+),\s*b:\s*(?<b>\w+)\s*\)", RegexOptions.Compiled)]
	private static partial Regex ColorFromArgbCall();

	[GeneratedRegex(@"Color\.FromRgb\(\s*r:\s*(?<r>\w+),\s*g:\s*(?<g>\w+),\s*b:\s*(?<b>\w+)\s*\)", RegexOptions.Compiled)]
	private static partial Regex ColorFromRgbCall();

	[GeneratedRegex(@"^s_fallback\w+$")]
	private static partial Regex FallbackFieldName();

	[GeneratedRegex(@"EditorResourceKeys\.(?<key>BracketPairColorizerDepth\d+Brush)")]
	private static partial Regex BracketDepthKeyReference();

	[GeneratedRegex(@"public static ResourceKey (?<key>BracketPairColorizerDepth\d+Brush) ")]
	private static partial Regex BracketDepthKeyDeclaration();

	[GeneratedRegex(@"\d+")]
	private static partial Regex Digits();

	[GeneratedRegex("^#([0-9A-Fa-f]{6}|[0-9A-Fa-f]{8})$")]
	private static partial Regex HexThemeColor();
}
