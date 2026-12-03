using System.Globalization;

namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Pins each CLDR cardinal rule family with the integer examples that the CLDR lists for it in <c>plurals.xml</c>,
/// and the languages that the localizer maps to each family.
/// </summary>
/// <remarks>
/// An example list holds numbers and ranges, such as <c>2~4, 22~24, 102</c>. A family is pinned through one language,
/// and the family table ties the other languages of the family to it.
/// </remarks>
[TestClass]
public sealed class PluralRulesTests
{
	private const string Powers = "100, 1000, 10000, 100000, 1000000";

	private static readonly (string LanguageTag, string Form, string Examples)[] s_examples =
	[
		("ja", "other", "0~15, " + Powers),
		("en", "one", "1"),
		("en", "other", "0, 2~16, " + Powers),
		("hi", "one", "0, 1"),
		("hi", "other", "2~17, " + Powers),
		("fr", "one", "0, 1"),
		("fr", "many", "1000000"),
		("fr", "other", "2~17, 100, 1000, 10000, 100000"),
		("pt", "one", "0, 1"),
		("pt", "many", "1000000"),
		("pt-BR", "one", "0, 1"),
		("es", "one", "1"),
		("es", "many", "1000000"),
		("es", "other", "0, 2~16, 100, 1000, 10000, 100000"),
		("pt-PT", "one", "1"),
		("pt-PT", "many", "1000000"),
		("pt-PT", "other", "0, 2~16, 100, 1000, 10000, 100000"),
		("hr", "one", "1, 21, 31, 41, 51, 61, 71, 81, 101, 1001"),
		("hr", "few", "2~4, 22~24, 32~34, 42~44, 52~54, 62, 102, 1002"),
		("hr", "other", "0, 5~19, " + Powers),
		("ru", "one", "1, 21, 31, 41, 51, 61, 71, 81, 101, 1001"),
		("ru", "few", "2~4, 22~24, 32~34, 42~44, 52~54, 62, 102, 1002"),
		("ru", "many", "0, 5~19, " + Powers),
		("pl", "one", "1"),
		("pl", "few", "2~4, 22~24, 32~34, 42~44, 52~54, 62, 102, 1002"),
		("pl", "many", "0, 5~19, " + Powers),
		("cs", "one", "1"),
		("cs", "few", "2~4"),
		("cs", "other", "0, 5~19, " + Powers),
		("lt", "one", "1, 21, 31, 41, 51, 61, 71, 81, 101, 1001"),
		("lt", "few", "2~9, 22~29, 102, 1002"),
		("lt", "other", "0, 10~20, 30, 40, 50, 60, " + Powers),
		("lv", "zero", "0, 10~20, 30, 40, 50, 60, " + Powers),
		("lv", "one", "1, 21, 31, 41, 51, 61, 71, 81, 101, 1001"),
		("lv", "other", "2~9, 22~29, 102, 1002"),
		("ro", "one", "1"),
		("ro", "few", "0, 2~16, 102, 1002"),
		("ro", "other", "20~35, " + Powers),
		("he", "one", "1"),
		("he", "two", "2"),
		("he", "other", "0, 3~17, 101, 1001, 10000, 100000, 1000000"),
		("ar", "zero", "0"),
		("ar", "one", "1"),
		("ar", "two", "2"),
		("ar", "few", "3~10, 103~110, 1003, 10003, 100003, 1000003"),
		("ar", "many", "11~26, 111, 1011, 10011, 100011, 1000011"),
		("ar", "other", "100~102, 200~202, 300~302, 400~402, 500~502, 600, 1000, 10000, 100000, 1000000"),
		("ga", "one", "1"),
		("ga", "two", "2"),
		("ga", "few", "3~6"),
		("ga", "many", "7~10"),
		("ga", "other", "0, 11~25, " + Powers),
		("cy", "zero", "0"),
		("cy", "one", "1"),
		("cy", "two", "2"),
		("cy", "few", "3"),
		("cy", "many", "6"),
		("cy", "other", "4, 5, 7~20, " + Powers),
		("br", "one", "1, 21, 31, 41, 51, 61, 81, 101, 1001"),
		("br", "two", "2, 22, 32, 42, 52, 62, 82, 102, 1002"),
		("br", "few", "3, 4, 9, 23, 24, 29, 33, 34, 39, 43, 44, 49, 103, 1003"),
		("br", "many", "1000000"),
		("br", "other", "0, 5~8, 10~20, 70~80, 90~100, 1000, 10000, 100000"),
		("gd", "one", "1, 11"),
		("gd", "two", "2, 12"),
		("gd", "few", "3~10, 13~19"),
		("gd", "other", "0, 20~34, " + Powers),
		("gv", "one", "1, 11, 21, 31, 41, 51, 61, 71, 101, 1001"),
		("gv", "two", "2, 12, 22, 32, 42, 52, 62, 72, 102, 1002"),
		("gv", "few", "0, 20, 40, 60, 80, 100, 120, 140, 160, 1000, 10000, 100000, 1000000"),
		("gv", "other", "3~10, 13~19, 23, 103, 1003"),
		("sl", "one", "1, 101, 201, 301, 401, 501, 601, 701, 1001"),
		("sl", "two", "2, 102, 202, 302, 402, 502, 602, 702, 1002"),
		("sl", "few", "3, 4, 103, 104, 203, 204, 303, 304, 1003"),
		("sl", "other", "0, 5~19, " + Powers),
		("mt", "one", "1"),
		("mt", "two", "2"),
		("mt", "few", "0, 3~10, 103~110, 1003"),
		("mt", "many", "11~19, 111~119, 1011"),
		("mt", "other", "20~35, 100~102, 200~202, 300, 1000, 10000, 100000, 1000000"),
		("mk", "one", "1, 21, 31, 41, 51, 61, 71, 81, 101, 1001"),
		("mk", "other", "0, 2~10, 12~17, " + Powers),
		("is", "one", "1, 21, 31, 41, 51, 61, 71, 81, 101, 1001"),
		("is", "other", "0, 2~16, " + Powers),
		("fil", "one", "0~3, 5, 7, 8, 10~13, 15, 17, 18, 20, 21, " + Powers),
		("fil", "other", "4, 6, 9, 14, 16, 19, 24, 26, 104, 1004"),
		("tzm", "one", "0, 1, 11~24, 99"),
		("tzm", "other", "2~10, 100~106, 1000, 10000, 100000, 1000000"),
		("shi", "one", "0, 1"),
		("shi", "few", "2~10"),
		("shi", "other", "11~26, " + Powers),
		("ksh", "zero", "0"),
		("ksh", "one", "1"),
		("ksh", "other", "2~16, " + Powers),
		("se", "one", "1"),
		("se", "two", "2"),
		("se", "other", "0, 3~17, " + Powers),
	];

	// The languages of each family as the CLDR lists them. The first language pins the family above, and the others must select
	// as it does. Portuguese of Portugal is the one language that leaves the family of its code, so it stands in the Spanish row.
	private static readonly string[][] s_families =
	[
		["en", "af", "ast", "az", "bg", "da", "de", "el", "et", "eu", "fi", "hu", "nb", "nl", "sv", "sw", "tr", "ur"],
		["hi", "am", "bn", "fa", "gu", "kn", "zu", "ff", "hy", "kab", "ak", "ln", "mg", "pa", "ti", "wa", "si"],
		["fr", "pt", "pt-BR", "fr-CA"],
		["es", "ca", "it", "pt-PT", "pt-AO", "pt-MZ", "es-MX"],
		["hr", "bs", "sr", "sh", "sr-Latn"],
		["ru", "uk", "be"],
		["cs", "sk"],
		["lv", "prg"],
		["ro", "mo"],
		["he", "iw"],
		["ar", "ars"],
		["sl", "dsb", "hsb"],
		["mk", "is"],
		["fil", "tl", "ceb"],
		["ksh", "lag"],
		["se", "iu", "naq", "sat", "sma", "smi", "smj", "smn", "sms"],
		["ja", "zh", "ko", "vi", "th", "id", "ms", "my", "km", "lo", "yue", "jv", "ig", "yo", "bm"],
	];

	private static readonly long[] s_probeCounts =
	[
		0,
		1,
		2,
		3,
		4,
		5,
		6,
		7,
		9,
		10,
		11,
		12,
		13,
		14,
		19,
		20,
		21,
		22,
		25,
		71,
		100,
		101,
		102,
		111,
		1000000,
	];

	private static IEnumerable<long> Expand(string examples)
	{
		foreach (string part in examples.Split(',', StringSplitOptions.TrimEntries))
		{
			string[] bounds = part.Split('~');

			long first = long.Parse(bounds[0], CultureInfo.InvariantCulture);
			long last = bounds.Length == 2 ? long.Parse(bounds[1], CultureInfo.InvariantCulture) : first;

			for (long value = first; value <= last; value++)
				yield return value;
		}
	}

	[TestMethod]
	public void Select_EachFamily_SelectsTheFormOfEveryExampleTheCldrLists()
	{
		var failures = new List<string>();

		foreach ((string languageTag, string form, string examples) in s_examples)
		{
			foreach (long count in Expand(examples))
			{
				string selected = PluralRules.Select(languageTag, count);

				if (selected != form)
					failures.Add($"{languageTag} {count}: expected {form}, got {selected}");
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	public void Select_EveryLanguageOfAFamily_SelectsLikeTheLanguageThatPinsIt()
	{
		var failures = new List<string>();

		foreach (string[] family in s_families)
		{
			string pinned = family[0];

			foreach (string languageTag in family.Skip(1))
			{
				if (!PluralRules.HasRule(languageTag))
					failures.Add($"{languageTag} has no rule");

				foreach (long count in s_probeCounts)
				{
					if (PluralRules.Select(languageTag, count) != PluralRules.Select(pinned, count))
						failures.Add($"{languageTag} and {pinned} differ at {count}");
				}
			}
		}

		Assert.IsEmpty(failures, string.Join(Environment.NewLine, failures));
	}

	[TestMethod]
	[DataRow("hr", 2, "few")]
	[DataRow("hr", 3, "few")]
	[DataRow("hr", 21, "one")]
	[DataRow("ro", 0, "few")]
	[DataRow("ro", 2, "few")]
	[DataRow("ro", 3, "few")]
	[DataRow("he", 2, "two")]
	[DataRow("hi", 0, "one")]
	[DataRow("pt-PT", 0, "other")]
	[DataRow("pt-PT", 1, "one")]
	[DataRow("pt", 0, "one")]
	[DataRow("pt-BR", 0, "one")]
	[DataRow("pt_PT", 0, "other")]
	[DataRow("pt-Latn-PT", 0, "other")]
	public void Select_ALanguageTheEnglishRuleGotWrong_FollowsItsOwnCldrRule(string languageTag, int count, string expected) =>
		Assert.AreEqual(expected, PluralRules.Select(languageTag, count));

	[TestMethod]
	public void Select_NegativeCount_SelectsByItsMagnitude()
	{
		Assert.AreEqual("one", PluralRules.Select("en", -1));
		Assert.AreEqual("few", PluralRules.Select("ru", -22));
	}

	[TestMethod]
	public void Select_TheSmallestCount_DoesNotOverflow() => Assert.AreEqual("other", PluralRules.Select("en", long.MinValue));

	[TestMethod]
	public void Select_RegionAndCasing_TakeTheRuleOfTheLanguage()
	{
		Assert.IsTrue(PluralRules.HasRule("RU-ru"));
		Assert.AreEqual("few", PluralRules.Select("RU_by", 2));
	}

	[TestMethod]
	public void HasRule_ALanguageWithNoRule_IsFalseAndTakesTheEnglishRule()
	{
		Assert.IsFalse(PluralRules.HasRule("xx"));
		Assert.AreEqual("one", PluralRules.Select("xx", 1));
		Assert.AreEqual("other", PluralRules.Select("xx", 2));
	}
}
