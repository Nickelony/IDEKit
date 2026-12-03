namespace Nickelony.Toolkit.Localization;

/// <summary>
/// Builds the order in which the languages of a lookup are tried: the tag, its parents, then the fallback language.
/// </summary>
internal static class LanguageFallbackChain
{
	/// <summary>Lists the language tags to try for a language, without repeats.</summary>
	/// <param name="languageTag">The requested tag, such as <c>pt-BR</c>.</param>
	/// <param name="fallbackLanguageTag">
	/// The language every chain ends with, such as <c>en</c>, or <see langword="null"/> for none.
	/// </param>
	/// <returns>The tags from the most specific to the fallback, such as <c>pt-BR</c>, <c>pt</c>, <c>en</c>.</returns>
	internal static IReadOnlyList<string> Build(string languageTag, string? fallbackLanguageTag)
	{
		List<string> chain = [];
		string current = languageTag.Replace('_', '-');

		while (current.Length > 0)
		{
			AddOnce(chain, current);

			int separator = current.LastIndexOf('-');

			current = separator < 0 ? string.Empty : current[..separator];
		}

		if (!string.IsNullOrWhiteSpace(fallbackLanguageTag))
			AddOnce(chain, fallbackLanguageTag.Replace('_', '-'));

		return chain;
	}

	private static void AddOnce(List<string> chain, string tag)
	{
		if (!chain.Exists(existing => string.Equals(existing, tag, StringComparison.OrdinalIgnoreCase)))
			chain.Add(tag);
	}
}
