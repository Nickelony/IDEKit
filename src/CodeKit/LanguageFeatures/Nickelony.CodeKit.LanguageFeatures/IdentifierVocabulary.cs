namespace Nickelony.CodeKit.LanguageFeatures;

/// <summary>
/// The single home for the custom-identifier rule shared by the open-vocabulary types: an identifier is trimmed
/// and must not be blank, and a well-known identifier names the well-known member.
/// </summary>
/// <remarks>
/// <see cref="Completion.CompletionItemKind"/>, <see cref="Completion.CompletionContext"/>
/// and <see cref="Folding.FoldingRangeKind"/> share only these rules and no base type.
/// </remarks>
internal static class IdentifierVocabulary
{
	// Validates that an identifier is not null or blank and returns it with surrounding whitespace
	// trimmed; the rule is identical for every open-vocabulary type.
	internal static string Normalize(string identifier)
	{
		ArgumentException.ThrowIfNullOrWhiteSpace(identifier);
		return identifier.Trim();
	}

	// Reports whether a normalized identifier matches a reserved well-known identifier, ignoring case
	// so a differently-cased spelling of the well-known name is still rejected.
	internal static bool IsReserved(string normalizedIdentifier, string reservedIdentifier) =>
		string.Equals(normalizedIdentifier, reservedIdentifier, StringComparison.OrdinalIgnoreCase);
}
