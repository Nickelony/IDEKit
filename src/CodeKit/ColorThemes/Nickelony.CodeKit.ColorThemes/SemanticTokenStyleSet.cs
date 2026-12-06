using Nickelony.CodeKit.TextMate;
using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>The styles that the <c>semanticTokenColors</c> of a color theme give to semantic tokens.</summary>
/// <remarks>
/// The <c>ThemeSemanticTokenStyleResolver</c> of the WPF and Avalonia language-feature packages resolves tokens
/// through <see cref="Resolve"/> for the colorizer; a host with another toolkit converts the neutral style to the brush
/// and the decorations of its own. A token that no rule styles resolves to a style without formatting, so the TextMate
/// colors show through.
/// </remarks>
public sealed class SemanticTokenStyleSet
{
	// The rules from the most specific to the least: an exact type before the wildcard, then more modifiers, then a language, then a later rule.
	private readonly SemanticTokenStyleRule[] _rules;

	internal SemanticTokenStyleSet(IReadOnlyList<SemanticTokenStyleRule> rules)
	{
		_rules =
		[
			.. rules
				.Select((rule, index) => (Rule: rule, Index: index))
				.OrderByDescending(entry => entry.Rule.TokenType != SemanticTokenStyleRule.AnyTokenType)
				.ThenByDescending(entry => entry.Rule.Modifiers.Length)
				.ThenByDescending(entry => entry.Rule.LanguageId is not null)
				.ThenByDescending(entry => entry.Index)
				.Select(entry => entry.Rule),
		];
	}

	/// <summary>A set with no rule, which resolves every token to a style without formatting.</summary>
	public static SemanticTokenStyleSet Empty { get; } = new([]);

	/// <summary>Resolves the style of a semantic token.</summary>
	/// <param name="tokenType">The semantic token type, such as <c>function</c>.</param>
	/// <param name="modifiers">The modifiers of the token, or <see langword="null"/> for none.</param>
	/// <param name="languageId">
	/// The language of the document, or <see langword="null"/> when it is not known; a rule that names a language
	/// never matches then.
	/// </param>
	/// <returns>
	/// The style of the most specific rule that sets each property: the foreground, and each of bold, italic,
	/// underline and strikethrough come from the first rule in the order of specificity that sets it.
	/// </returns>
	/// <exception cref="ArgumentNullException"><paramref name="tokenType"/> is <see langword="null"/>.</exception>
	public TokenStyle Resolve(string tokenType, IReadOnlyList<string>? modifiers = null, string? languageId = null)
	{
		ArgumentNullException.ThrowIfNull(tokenType);

		ArgbColor? foreground = null;

		bool? isBold = null;
		bool? isItalic = null;
		bool? isUnderline = null;
		bool? isStrikethrough = null;

		foreach (SemanticTokenStyleRule rule in _rules)
		{
			if (!rule.Matches(tokenType, modifiers, languageId))
				continue;

			foreground ??= rule.Foreground;
			isBold ??= rule.IsBold;
			isItalic ??= rule.IsItalic;
			isUnderline ??= rule.IsUnderline;
			isStrikethrough ??= rule.IsStrikethrough;
		}

		return new TokenStyle(
			foreground,
			IsBold: isBold ?? false,
			IsItalic: isItalic ?? false,
			IsUnderline: isUnderline ?? false,
			IsStrikethrough: isStrikethrough ?? false
		);
	}
}
