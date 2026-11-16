namespace Nickelony.Toolkit.Localization;

/// <summary>Selects the plural form of a count by the CLDR cardinal rules of a language.</summary>
/// <remarks>
/// The rules cover whole counts, which is what a user interface counts. A region tag on a known language takes the rule
/// of the language, and an unknown language takes the English rule, whose forms are <c>one</c> and <c>other</c>.
/// </remarks>
internal static class PluralRules
{
	/// <summary>The forms a JSON plural object names, as the CLDR spells them.</summary>
	internal static readonly string[] FormNames = ["zero", "one", "two", "few", "many", "other"];

	/// <summary>Picks the plural form of a count.</summary>
	/// <param name="languageTag">The language tag, such as <c>pl</c> or <c>pt-BR</c>.</param>
	/// <param name="count">The whole count.</param>
	/// <returns>One of <see cref="FormNames"/>.</returns>
	internal static string Select(string languageTag, long count)
	{
		long n = Math.Abs(count);

		return PrimaryLanguage(languageTag) switch
		{
			"ja" or "zh" or "ko" or "vi" or "th" or "id" or "ms" => "other",
			"fr" or "pt" => n <= 1 ? "one" : "other",
			"pl" => Polish(n),
			"ru" or "uk" or "be" => EastSlavic(n),
			"cs" or "sk" => Czech(n),
			"ar" => Arabic(n),
			_ => n == 1 ? "one" : "other",
		};
	}

	/// <summary>Gets the language part of a tag, in lower case.</summary>
	/// <param name="languageTag">The language tag.</param>
	internal static string PrimaryLanguage(string languageTag)
	{
		int separator = languageTag.AsSpan().IndexOfAny('-', '_');
		return (separator < 0 ? languageTag : languageTag[..separator]).ToLowerInvariant();
	}

	private static string Polish(long n)
	{
		if (n == 1)
			return "one";

		return IsFewEnding(n) ? "few" : "many";
	}

	private static string EastSlavic(long n)
	{
		if (n % 10 == 1 && n % 100 != 11)
			return "one";

		return IsFewEnding(n) ? "few" : "many";
	}

	private static string Czech(long n)
	{
		if (n == 1)
			return "one";

		return n is >= 2 and <= 4 ? "few" : "other";
	}

	private static string Arabic(long n)
	{
		long mod100 = n % 100;

		if (n == 0)
			return "zero";

		if (n == 1)
			return "one";

		if (n == 2)
			return "two";

		if (mod100 is >= 3 and <= 10)
			return "few";

		return mod100 is >= 11 and <= 99 ? "many" : "other";
	}

	// The count ends in 2, 3 or 4 but not in 12, 13 or 14.
	private static bool IsFewEnding(long n) => n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14;
}
