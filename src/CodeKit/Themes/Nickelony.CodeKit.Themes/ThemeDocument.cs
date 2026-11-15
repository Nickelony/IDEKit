using Nickelony.CodeKit.TextMate;

namespace Nickelony.CodeKit.Themes;

/// <summary>What one theme file holds, merged with the file it includes, before the colors are mapped.</summary>
internal sealed class ThemeDocument
{
	internal string? Name { get; set; }

	internal ColorThemeKind? Kind { get; set; }

	/// <summary>The <c>colors</c> of the file as written, keyed by the names the file uses.</summary>
	internal Dictionary<string, string> Colors { get; } = new(StringComparer.Ordinal);

	internal List<TextMateTokenThemeRule> TokenRules { get; } = [];

	internal List<SemanticTokenStyleRule> SemanticRules { get; } = [];

	/// <summary>
	/// Returns the document of an including file on top of the document it includes: the later file wins a color, and its rules come last.
	/// </summary>
	internal static ThemeDocument Merge(ThemeDocument included, ThemeDocument including)
	{
		var merged = new ThemeDocument
		{
			Name = including.Name ?? included.Name,
			Kind = including.Kind ?? included.Kind,
		};

		foreach ((string key, string value) in included.Colors)
			merged.Colors[key] = value;

		foreach ((string key, string value) in including.Colors)
			merged.Colors[key] = value;

		merged.TokenRules.AddRange(included.TokenRules);
		merged.TokenRules.AddRange(including.TokenRules);
		merged.SemanticRules.AddRange(included.SemanticRules);
		merged.SemanticRules.AddRange(including.SemanticRules);

		return merged;
	}
}
