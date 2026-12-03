using Nickelony.Toolkit.ColorSpaces;

namespace Nickelony.CodeKit.ColorThemes;

/// <summary>
/// One entry of <c>semanticTokenColors</c>: a selector and the style properties it sets,
/// where <see langword="null"/> leaves a property to a less specific rule.
/// </summary>
/// <param name="TokenType">The semantic token type that the selector names, or <c>*</c> for every type.</param>
/// <param name="Modifiers">The modifiers that a token must all carry.</param>
/// <param name="LanguageId">The language that the token must belong to, or <see langword="null"/> for any.</param>
/// <param name="Foreground">The foreground color of the rule.</param>
/// <param name="IsBold">Whether the rule sets bold or clears it.</param>
/// <param name="IsItalic">Whether the rule sets italic or clears it.</param>
/// <param name="IsUnderline">Whether the rule sets underline or clears it.</param>
/// <param name="IsStrikethrough">Whether the rule sets strikethrough or clears it.</param>
internal sealed record SemanticTokenStyleRule(
	string TokenType,
	string[] Modifiers,
	string? LanguageId,
	ArgbColor? Foreground,
	bool? IsBold,
	bool? IsItalic,
	bool? IsUnderline,
	bool? IsStrikethrough
)
{
	internal const string AnyTokenType = "*";

	/// <summary>Splits a selector of the form <c>type.modifier.modifier:language</c> into its parts.</summary>
	/// <returns>
	/// <see langword="true"/> when the selector has a type, and no empty modifier
	/// and no empty language; otherwise, <see langword="false"/>.
	/// </returns>
	internal static bool TryParseSelector(string selector, out string tokenType, out string[] modifiers, out string? languageId)
	{
		tokenType = string.Empty;
		modifiers = [];
		languageId = null;

		string head = selector.Trim();
		int colon = head.IndexOf(':', StringComparison.Ordinal);

		if (colon >= 0)
		{
			languageId = head[(colon + 1)..];
			head = head[..colon];

			if (languageId.Length == 0 || languageId.Any(char.IsWhiteSpace))
				return false;
		}

		string[] parts = head.Split('.');

		if (parts.Any(part => part.Length == 0 || part.Any(char.IsWhiteSpace)))
			return false;

		tokenType = parts[0];
		modifiers = parts[1..];

		return true;
	}

	/// <summary>Tells whether the rule applies to a token.</summary>
	internal bool Matches(string tokenType, IReadOnlyList<string>? tokenModifiers, string? tokenLanguageId)
	{
		if (TokenType != AnyTokenType && !string.Equals(TokenType, tokenType, StringComparison.Ordinal))
			return false;

		if (LanguageId is not null && !string.Equals(LanguageId, tokenLanguageId, StringComparison.OrdinalIgnoreCase))
			return false;

		foreach (string modifier in Modifiers)
		{
			if (tokenModifiers is null || !tokenModifiers.Contains(modifier, StringComparer.Ordinal))
				return false;
		}

		return true;
	}
}
