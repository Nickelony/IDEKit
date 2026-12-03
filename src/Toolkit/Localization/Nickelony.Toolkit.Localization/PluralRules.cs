namespace Nickelony.Toolkit.Localization;

/// <summary>Selects the plural form of a count by the CLDR cardinal rules of a language.</summary>
/// <remarks>
/// The rules cover whole counts, which is what a user interface counts, so a rule never reads a fraction.
/// A region tag on a known language takes the rule of the language, except that European Portuguese takes
/// a rule of its own. A language with no rule takes the English rule, whose forms are <c>one</c> and <c>other</c>,
/// and <see cref="HasRule"/> tells the two cases apart.
/// </remarks>
internal static class PluralRules
{
	/// <summary>The forms a JSON plural object names, as the CLDR spells them.</summary>
	internal static readonly string[] FormNames = ["zero", "one", "two", "few", "many", "other"];

	// The Portuguese regions whose locale data inherits from European Portuguese in the CLDR.
	private static readonly HashSet<string> s_europeanPortugueseRegions = new(StringComparer.OrdinalIgnoreCase)
	{
		"PT",
		"AO",
		"CH",
		"CV",
		"GQ",
		"GW",
		"LU",
		"MO",
		"MZ",
		"ST",
		"TL",
	};

	private static readonly Dictionary<string, Func<ulong, string>> s_rules = CreateRules();

	/// <summary>Picks the plural form of a count.</summary>
	/// <param name="languageTag">The language tag, such as <c>pl</c> or <c>pt-BR</c>.</param>
	/// <param name="count">The whole count.</param>
	/// <returns>One of <see cref="FormNames"/>.</returns>
	internal static string Select(string languageTag, long count)
	{
		// The magnitude as an unsigned number, which also holds the magnitude of the smallest long.
		ulong magnitude = count < 0 ? (ulong)-(count + 1) + 1 : (ulong)count;
		return (Find(languageTag) ?? One)(magnitude);
	}

	/// <summary>
	/// Tells whether a rule exists for the language, so a count does not take the English rule by default.
	/// </summary>
	/// <param name="languageTag">The language tag.</param>
	internal static bool HasRule(string languageTag) => Find(languageTag) is not null;

	/// <summary>Returns the language part of a tag, in lower case.</summary>
	/// <param name="languageTag">The language tag.</param>
	internal static string PrimaryLanguage(string languageTag)
	{
		int separator = languageTag.AsSpan().IndexOfAny('-', '_');
		return (separator < 0 ? languageTag : languageTag[..separator]).ToLowerInvariant();
	}

	private static Func<ulong, string>? Find(string languageTag)
	{
		string language = PrimaryLanguage(languageTag);

		if (language == "pt" && IsEuropeanPortuguese(languageTag))
			language = "pt-PT";

		return s_rules.GetValueOrDefault(language);
	}

	private static bool IsEuropeanPortuguese(string languageTag)
	{
		foreach (string subtag in languageTag.Split('-', '_').Skip(1))
		{
			if (subtag.Length == 2 && s_europeanPortugueseRegions.Contains(subtag))
				return true;
		}

		return false;
	}

	// Each rule family is written once with the languages that follow it, the old codes that the CLDR still lists included.
	private static Dictionary<string, Func<ulong, string>> CreateRules()
	{
		var rules = new Dictionary<string, Func<ulong, string>>(StringComparer.Ordinal);

		void Family(Func<ulong, string> rule, string languageTags)
		{
			foreach (string languageTag in languageTags.Split(' '))
				rules.Add(languageTag, rule);
		}

		Family(None, "bm bo dz hnj id ig ii in ja jbo jv jw kde kea km ko lkt lo ms my nqo sah ses sg th to vi wo yo yue zh");

		Family(
			One,
			"af an asa ast az bem bez bg brx ce cgg chr ckb da de dv ee el en eo et eu fi fo fur fy gl gsw ha haw hu ia io jgo jmc ji ka kaj kcg kk kkj kl ks ksb ku ky lb lg lij mas mgo ml mn mr nah nb nd ne nl nn nnh no nr ny nyn om or os pap ps rm rof rwk saq sc scn sd sdh seh sn so sq ss ssy st sv sw syr ta te teo tig tk tn tr ts ug ur uz ve vo vun wae xh xog yi"
		);

		Family(ZeroOrOne, "ak am as bho bn doi fa ff gu guw hi hy kab kn ln mg nso pa pcm si ti wa zu");
		Family(FrenchAndPortuguese, "fr pt");
		Family(SpanishAndItalian, "ca es it pt-PT");
		Family(SouthSlavic, "bs hr sh sr");
		Family(EastSlavic, "be ru uk");
		Family(Polish, "pl");
		Family(Czech, "cs sk");
		Family(Lithuanian, "lt");
		Family(Latvian, "lv prg");
		Family(Romanian, "mo ro");
		Family(Hebrew, "he iw");
		Family(Arabic, "ar ars");
		Family(Irish, "ga");
		Family(Welsh, "cy");
		Family(Breton, "br");
		Family(ScottishGaelic, "gd");
		Family(Manx, "gv");
		Family(Slovenian, "dsb hsb sl");
		Family(Maltese, "mt");
		Family(EndsInOne, "is mk");
		Family(Filipino, "ceb fil tl");
		Family(Tamazight, "tzm");
		Family(Tachelhit, "shi");
		Family(ZeroOneOther, "ksh lag");
		Family(OneTwo, "iu naq sat se sma smi smj smn sms");

		return rules;
	}

	private static string None(ulong n) => "other";

	private static string One(ulong n) => n == 1 ? "one" : "other";

	private static string ZeroOrOne(ulong n) => n <= 1 ? "one" : "other";

	private static string FrenchAndPortuguese(ulong n)
	{
		if (n <= 1)
			return "one";

		return IsWholeMillions(n) ? "many" : "other";
	}

	private static string SpanishAndItalian(ulong n)
	{
		if (n == 1)
			return "one";

		return IsWholeMillions(n) ? "many" : "other";
	}

	private static string SouthSlavic(ulong n)
	{
		if (EndsInOneNotEleven(n))
			return "one";

		return IsFewEnding(n) ? "few" : "other";
	}

	private static string EastSlavic(ulong n)
	{
		if (EndsInOneNotEleven(n))
			return "one";

		return IsFewEnding(n) ? "few" : "many";
	}

	private static string Polish(ulong n)
	{
		if (n == 1)
			return "one";

		return IsFewEnding(n) ? "few" : "many";
	}

	private static string Czech(ulong n)
	{
		if (n == 1)
			return "one";

		return n is >= 2 and <= 4 ? "few" : "other";
	}

	private static string Lithuanian(ulong n)
	{
		bool isTeen = n % 100 is >= 11 and <= 19;

		if (n % 10 == 1 && !isTeen)
			return "one";

		return n % 10 is >= 2 and <= 9 && !isTeen ? "few" : "other";
	}

	private static string Latvian(ulong n)
	{
		if (n % 10 == 0 || n % 100 is >= 11 and <= 19)
			return "zero";

		return EndsInOneNotEleven(n) ? "one" : "other";
	}

	private static string Romanian(ulong n)
	{
		if (n == 1)
			return "one";

		return n == 0 || n % 100 is >= 1 and <= 19 ? "few" : "other";
	}

	private static string Hebrew(ulong n)
	{
		return n switch
		{
			1 => "one",
			2 => "two",
			_ => "other",
		};
	}

	private static string Arabic(ulong n)
	{
		if (n <= 2)
		{
			return n switch
			{
				0 => "zero",
				1 => "one",
				_ => "two",
			};
		}

		ulong mod100 = n % 100;

		if (mod100 is >= 3 and <= 10)
			return "few";

		return mod100 >= 11 ? "many" : "other";
	}

	private static string Irish(ulong n)
	{
		return n switch
		{
			1 => "one",
			2 => "two",
			>= 3 and <= 6 => "few",
			>= 7 and <= 10 => "many",
			_ => "other",
		};
	}

	private static string Welsh(ulong n)
	{
		return n switch
		{
			0 => "zero",
			1 => "one",
			2 => "two",
			3 => "few",
			6 => "many",
			_ => "other",
		};
	}

	private static string Breton(ulong n)
	{
		ulong mod10 = n % 10;
		ulong mod100 = n % 100;

		if (mod10 == 1 && mod100 is not (11 or 71 or 91))
			return "one";

		if (mod10 == 2 && mod100 is not (12 or 72 or 92))
			return "two";

		if (mod10 is 3 or 4 or 9 && mod100 is not ((>= 10 and <= 19) or (>= 70 and <= 79) or (>= 90 and <= 99)))
			return "few";

		return IsWholeMillions(n) ? "many" : "other";
	}

	private static string ScottishGaelic(ulong n)
	{
		return n switch
		{
			1 or 11 => "one",
			2 or 12 => "two",
			(>= 3 and <= 10) or (>= 13 and <= 19) => "few",
			_ => "other",
		};
	}

	private static string Manx(ulong n)
	{
		if (n % 10 == 1)
			return "one";

		if (n % 10 == 2)
			return "two";

		return n % 100 is 0 or 20 or 40 or 60 or 80 ? "few" : "other";
	}

	private static string Slovenian(ulong n)
	{
		return (n % 100) switch
		{
			1 => "one",
			2 => "two",
			3 or 4 => "few",
			_ => "other",
		};
	}

	private static string Maltese(ulong n)
	{
		if (n == 1)
			return "one";

		if (n == 2)
			return "two";

		ulong mod100 = n % 100;

		if (n == 0 || mod100 is >= 3 and <= 10)
			return "few";

		return mod100 is >= 11 and <= 19 ? "many" : "other";
	}

	private static string EndsInOne(ulong n) => EndsInOneNotEleven(n) ? "one" : "other";

	private static string Filipino(ulong n) => n is >= 1 and <= 3 || n % 10 is not (4 or 6 or 9) ? "one" : "other";

	private static string Tamazight(ulong n) => n is <= 1 or (>= 11 and <= 99) ? "one" : "other";

	private static string Tachelhit(ulong n)
	{
		if (n <= 1)
			return "one";

		return n is >= 2 and <= 10 ? "few" : "other";
	}

	private static string ZeroOneOther(ulong n)
	{
		return n switch
		{
			0 => "zero",
			1 => "one",
			_ => "other",
		};
	}

	private static string OneTwo(ulong n)
	{
		return n switch
		{
			1 => "one",
			2 => "two",
			_ => "other",
		};
	}

	private static bool EndsInOneNotEleven(ulong n) => n % 10 == 1 && n % 100 != 11;

	// The count ends in 2, 3 or 4 but not in 12, 13 or 14.
	private static bool IsFewEnding(ulong n) => n % 10 is >= 2 and <= 4 && n % 100 is < 12 or > 14;

	private static bool IsWholeMillions(ulong n) => n != 0 && n % 1_000_000 == 0;
}
