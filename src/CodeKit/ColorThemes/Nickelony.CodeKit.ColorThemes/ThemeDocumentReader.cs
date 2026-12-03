using System.Globalization;
using Microsoft.Extensions.Logging;
using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// Reads the entries of the root object of a theme file that the importer uses: its name, its type,
/// its colors and its rules.
/// </summary>
/// <remarks>
/// A member of the wrong shape stops the read with an issue at its place. An entry of the right shape with a value
/// the reader cannot use, such as a color that is no hexadecimal color, is logged and left out, so one bad entry
/// does not cost the theme.
/// </remarks>
internal sealed partial class ThemeDocumentReader
{
	// The 5000 block belongs to the Themes package.
	[LoggerMessage(
		EventId = 5001,
		EventName = "IgnoredThemeEntry",
		Level = LogLevel.Warning,
		Message = "The {Entry} '{Name}' of the color theme file '{File}' is not valid, and the reader ignores it."
	)]
	private static partial void LogIgnoredEntry(ILogger logger, string entry, string name, string file);

	private readonly ILogger? _logger;

	internal ThemeDocumentReader(ILogger? logger) => _logger = logger;

	/// <summary>Reads what the file itself holds, without the file it includes.</summary>
	/// <exception cref="ColorThemeFormatException">A member that the importer reads has the wrong shape.</exception>
	internal ThemeDocument Read(ThemeJsonNode root, ThemeFile file)
	{
		var document = new ThemeDocument();

		if (root.FindEntry("name") is { Value: var name })
			document.Name = ReadString(name, "name", file);

		if (root.FindEntry("type") is { Value: var type })
			document.Kind = ReadKind(type, file);

		if (root.FindEntry("colors") is { Value: var colors })
			ReadColors(colors, document, file);

		if (root.FindEntry("tokenColors") is { Value: var tokenColors })
			ReadTokenColors(tokenColors, document, file);

		if (root.FindEntry("semanticTokenColors") is { Value: var semanticTokenColors })
			ReadSemanticTokenColors(semanticTokenColors, document, file);

		return document;
	}

	private static string ReadString(ThemeJsonNode node, string member, ThemeFile file)
	{
		if (node.Kind != ThemeJsonKind.String)
			throw file.Fail(node.Offset, $"The member '{member}' must be a string.");

		return node.Text ?? string.Empty;
	}

	private static ColorThemeKind ReadKind(ThemeJsonNode node, ThemeFile file)
	{
		string text = ReadString(node, "type", file);

		return text switch
		{
			"dark" => ColorThemeKind.Dark,
			"light" => ColorThemeKind.Light,
			"hc" => ColorThemeKind.HighContrast,
			"hcLight" => ColorThemeKind.HighContrastLight,
			_ => throw file.Fail(node.Offset, $"The type '{text}' is none of dark, light, hc and hcLight."),
		};
	}

	private void ReadColors(ThemeJsonNode node, ThemeDocument document, ThemeFile file)
	{
		if (node.Kind != ThemeJsonKind.Object || node.Entries is null)
			throw file.Fail(node.Offset, "The member 'colors' must be an object.");

		foreach (ThemeJsonEntry member in node.Entries)
		{
			if (member.Value.Kind == ThemeJsonKind.String)
				document.Colors[member.Name] = member.Value.Text ?? string.Empty;
			else
				LogIgnored("color", member.Name, file);
		}
	}

	private void ReadTokenColors(ThemeJsonNode node, ThemeDocument document, ThemeFile file)
	{
		if (node.Kind == ThemeJsonKind.String)
			throw file.Fail(node.Offset, "The member 'tokenColors' names a theme file; only a list of rules is read.");

		if (node.Kind != ThemeJsonKind.Array || node.Items is null)
			throw file.Fail(node.Offset, "The member 'tokenColors' must be a list of rules.");

		foreach (ThemeJsonNode item in node.Items)
		{
			if (item.FindEntry("settings") is not { Value: { Kind: ThemeJsonKind.Object } settings })
			{
				LogIgnored("token color rule at offset", item.Offset.ToString(CultureInfo.InvariantCulture), file);
				continue;
			}

			string foreground = ReadOptionalString(settings, "foreground") ?? string.Empty;
			string? fontStyle = ReadOptionalString(settings, "fontStyle");

			if (foreground.Length == 0 && fontStyle is null)
				continue;

			document.TokenRules.Add(
				new TextMateTokenThemeRule
				{
					Scope = ReadScope(item),
					Foreground = foreground,
					FontStyle = fontStyle,
				}
			);
		}
	}

	// A rule without a scope is the default of the theme, which the rule type reads from an empty scope.
	private static string ReadScope(ThemeJsonNode rule)
	{
		ThemeJsonNode? scope = rule.FindEntry("scope")?.Value;

		return scope switch
		{
			{ Kind: ThemeJsonKind.String } => scope.Text ?? string.Empty,

			{ Kind: ThemeJsonKind.Array, Items: { } items } => string.Join(
				", ",
				items.Where(item => item.Kind == ThemeJsonKind.String).Select(item => item.Text)
			),

			_ => string.Empty,
		};
	}

	private void ReadSemanticTokenColors(ThemeJsonNode node, ThemeDocument document, ThemeFile file)
	{
		if (node.Kind != ThemeJsonKind.Object || node.Entries is null)
			throw file.Fail(node.Offset, "The member 'semanticTokenColors' must be an object.");

		foreach (ThemeJsonEntry member in node.Entries)
		{
			if (!SemanticTokenStyleRule.TryParseSelector(selector: member.Name, out string tokenType, out string[] modifiers, out string? languageId))
			{
				LogIgnored("semantic token selector", member.Name, file);
				continue;
			}

			SemanticTokenStyleRule? rule = member.Value.Kind switch
			{
				ThemeJsonKind.String => CreateRule(
					tokenType,
					modifiers,
					languageId,
					foreground: member.Value.Text,
					fontStyle: null,
					flags: null,
					selector: member.Name,
					file
				),

				ThemeJsonKind.Object => CreateRule(
					tokenType,
					modifiers,
					languageId,
					foreground: ReadOptionalString(member.Value, "foreground"),
					fontStyle: ReadOptionalString(member.Value, "fontStyle"),
					flags: member.Value,
					selector: member.Name,
					file
				),

				_ => null,
			};

			if (rule is null)
				LogIgnored("semantic token style", member.Name, file);
			else
				document.SemanticRules.Add(rule);
		}
	}

	private static string? ReadOptionalString(ThemeJsonNode node, string member) =>
		node.FindEntry(member)?.Value is { Kind: ThemeJsonKind.String } value ? value.Text : null;

	private SemanticTokenStyleRule CreateRule(
		string tokenType,
		string[] modifiers,
		string? languageId,
		string? foreground,
		string? fontStyle,
		ThemeJsonNode? flags,
		string selector,
		ThemeFile file
	)
	{
		ArgbColor? color = null;

		if (foreground is not null)
		{
			if (TextMateColorParser.TryParse(foreground, out ArgbColor parsed))
				color = parsed;
			else
				LogIgnored("semantic token foreground", selector, file);
		}

		// A font style that is present sets all four traits, as the style of a TextMate rule does, and a flag of the object then sets one trait.
		string[] traits = fontStyle?.Split(' ', StringSplitOptions.RemoveEmptyEntries) ?? [];

		bool? Trait(string name) => ReadFlag(flags, name) ?? (fontStyle is null ? null : traits.Contains(name, StringComparer.Ordinal));

		return new SemanticTokenStyleRule(
			tokenType,
			modifiers,
			languageId,
			Foreground: color,
			IsBold: Trait("bold"),
			IsItalic: Trait("italic"),
			IsUnderline: Trait("underline"),
			IsStrikethrough: Trait("strikethrough")
		);
	}

	private static bool? ReadFlag(ThemeJsonNode? node, string name)
	{
		return node?.FindEntry(name)?.Value is { Kind: ThemeJsonKind.Other } value
			? value.Text switch
			{
				"true" => true,
				"false" => false,
				_ => null,
			}
			: null;
	}

	private void LogIgnored(string entry, string name, ThemeFile file) => LogIgnored(entry, name, file.Description);

	/// <summary>Logs an entry of a theme file that the reader cannot use.</summary>
	internal void LogIgnored(string entry, string name, string fileDescription)
	{
		if (_logger is not null)
			LogIgnoredEntry(logger: _logger, entry, name, file: fileDescription);
	}
}
