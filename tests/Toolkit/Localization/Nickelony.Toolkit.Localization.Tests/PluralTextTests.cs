using System.Globalization;

namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Covers the choice of the form of a count, the language that picks it, the validation of the forms, and the
/// reading of a text from a language file.
/// </summary>
[TestClass]
public sealed class PluralTextTests
{
	private static readonly CultureInfo s_polish = CultureInfo.GetCultureInfo("pl-PL");

	private static readonly PluralText s_polishItems = new("pl", "{0} elementu")
	{
		One = "{0} element",
		Few = "{0} elementy",
		Many = "{0} elementow",
	};

	private const string PolishFile = """
		{
			"Items": { "one": "{0} element", "few": "{0} elementy", "many": "{0} elementow", "other": "{0} elementu" },
			"Single": "Zawsze {0}",
			"NoOther": { "one": "jeden" }
		}
		""";

	private const string EnglishFile = """
		{
			"Items": { "one": "{0} item", "other": "{0} items" },
			"Single": "Always {0}",
			"NoOther": { "one": "one", "other": "other {0}" }
		}
		""";

	[TestMethod]
	[DataRow(1, "1 element")]
	[DataRow(2, "2 elementy")]
	[DataRow(3, "3 elementy")]
	[DataRow(4, "4 elementy")]
	[DataRow(5, "5 elementow")]
	[DataRow(12, "12 elementow")]
	[DataRow(22, "22 elementy")]
	[DataRow(25, "25 elementow")]
	[DataRow(0, "0 elementow")]
	public void Format_WithThePolishRule_PicksTheFormOfTheCount(int count, string expected) =>
		Assert.AreEqual(expected, s_polishItems.Format(count, s_polish));

	[TestMethod]
	[DataRow(1, "1 item")]
	[DataRow(0, "0 items")]
	[DataRow(2, "2 items")]
	[DataRow(21, "21 items")]
	public void Format_WithTheEnglishRule_PicksOneOrOther(int count, string expected)
	{
		PluralText items = new("en", "{0} items") { One = "{0} item" };

		Assert.AreEqual(expected, items.Format(count, CultureInfo.GetCultureInfo("en-US")));
	}

	[TestMethod]
	public void Format_AFormThatIsNotSet_TakesOther()
	{
		PluralText items = new("en", "{0} others") { One = "{0} one" };

		Assert.AreEqual("3 others", items.Format(3, CultureInfo.GetCultureInfo("en-US")));
		Assert.AreEqual("0 others", items.Format(0, CultureInfo.GetCultureInfo("en-US")));
	}

	[TestMethod]
	public void Format_TheFormsOfTwoAndZero_AreUsedWhereALanguageSelectsThem()
	{
		PluralText welsh = new("cy", "{0} other") { Zero = "{0} zero", Two = "{0} two" };

		Assert.AreEqual("0 zero", welsh.Format(0, CultureInfo.InvariantCulture));
		Assert.AreEqual("2 two", welsh.Format(2, CultureInfo.InvariantCulture));
		Assert.AreEqual("0 other", (welsh with { LanguageTag = "en" }).Format(0, CultureInfo.InvariantCulture), "English has no zero form.");
	}

	[TestMethod]
	public void Format_APolishText_PicksThePolishFormsWhateverTheProviderIs()
	{
		foreach (IFormatProvider? provider in new IFormatProvider?[] { CultureInfo.InvariantCulture, CultureInfo.GetCultureInfo("en-US"), CultureInfo.GetCultureInfo("ru-RU"), null })
		{
			Assert.AreEqual("5 elementow", s_polishItems.Format(5, provider));
			Assert.AreEqual("3 elementy", s_polishItems.Format(3, provider));
			Assert.AreEqual("1 element", s_polishItems.Format(1, provider));
		}
	}

	[TestMethod]
	[DataRow("ru-RU", 21)]
	[DataRow("uk-UA", 21)]
	[DataRow("hr-HR", 21)]
	[DataRow("lt-LT", 21)]
	[DataRow("is-IS", 21)]
	[DataRow("fil-PH", 2)]
	[DataRow("fr-FR", 0)]
	[DataRow("ja-JP", 1)]
	public void Format_AnEnglishText_IsNeverPickedByTheRuleOfTheProvider(string culture, int count)
	{
		PluralText items = new("en", "{0} items") { One = "{0} item" };

		string expected = count == 1 ? "1 item" : count + " items";

		Assert.AreEqual(expected, items.Format(count, CultureInfo.GetCultureInfo(culture)));
	}

	[TestMethod]
	public void Format_ALanguageWithARegionTag_TakesTheRuleOfTheLanguage() =>
		Assert.AreEqual("3 elementy", (s_polishItems with { LanguageTag = "pl-PL" }).Format(3, CultureInfo.InvariantCulture));

	[TestMethod]
	public void Format_ALanguageWithNoRule_TakesTheEnglishRule()
	{
		PluralText items = new("xx", "{0} items") { One = "{0} item" };

		Assert.AreEqual("1 item", items.Format(1, CultureInfo.InvariantCulture));
		Assert.AreEqual("3 items", items.Format(3, CultureInfo.InvariantCulture));
	}

	[TestMethod]
	public void Format_ANullProvider_FormatsTheNumbersWithTheCurrentCulture()
	{
		PluralText text = new("en", "{0:N0} items");

		Assert.AreEqual(1_234_567.ToString("N0", CultureInfo.CurrentCulture) + " items", text.Format(1_234_567, null));
	}

	[TestMethod]
	public void Format_TheArgumentsAfterTheCount_FillTheIndexesFromOne()
	{
		PluralText text = new("en", "\"{1}\" and {0} more files") { One = "\"{1}\" and {0} more file" };

		Assert.AreEqual("\"a.txt\" and 1 more file", text.Format(1, CultureInfo.InvariantCulture, "a.txt"));
		Assert.AreEqual("\"a.txt\" and 4 more files", text.Format(4, CultureInfo.InvariantCulture, "a.txt"));
	}

	[TestMethod]
	public void Format_TheCount_IsFormattedWithTheCulture()
	{
		PluralText text = new("en", "{0:N0} elementow");

		Assert.AreEqual("1 234 567 elementow", text.Format(1_234_567, s_polish).Replace('\u00A0', ' '));
		Assert.AreEqual("1,234,567 elementow", text.Format(1_234_567, CultureInfo.GetCultureInfo("en-US")));
	}

	[TestMethod]
	public void Format_ANegativeCountAndTheLargestCount_PickByTheMagnitude()
	{
		Assert.AreEqual("-3 elementy", s_polishItems.Format(-3, s_polish));
		Assert.AreEqual(long.MinValue + " elementow", s_polishItems.Format(long.MinValue, s_polish));
	}

	[TestMethod]
	public void Format_NullArguments_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => s_polishItems.Format(1, CultureInfo.InvariantCulture, null!));
	}

	[TestMethod]
	public void Other_AssignedNull_IsRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => new PluralText("en", null!));
		Assert.ThrowsExactly<ArgumentNullException>(() => new PluralText(null!, "{0}"));
		Assert.ThrowsExactly<ArgumentNullException>(() => s_polishItems with { LanguageTag = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => s_polishItems with { Other = null! });
	}

	[TestMethod]
	public void Equality_TwoTextsWithTheSameForms_AreEqual()
	{
		Assert.AreEqual(new PluralText("de", "{0} x") { One = "{0} y" }, new PluralText("de", "{0} x") { One = "{0} y" });
		Assert.AreNotEqual(new PluralText("de", "{0} x") { One = "{0} y" }, new PluralText("de", "{0} x") { Few = "{0} y" });
	}

	[TestMethod]
	public void ValidatePlural_FormsThatTheCallSiteCanFill_AreReturnedUnchanged()
	{
		PluralText text = new("en", "{1} und {0}") { One = "{0}", Few = "{0:N0} {1}" };

		Assert.AreSame(text, CompositeFormatValidation.ValidatePlural(text, "UnsavedMany", 2));
	}

	[TestMethod]
	public void ValidatePlural_AFormThatIsNoCompositeFormat_IsRefusedAndNamesTheForm()
	{
		ArgumentException refusal = Assert.ThrowsExactly<ArgumentException>(() =>
			CompositeFormatValidation.ValidatePlural(new PluralText("de", "{0}") { Many = "{0" }, "Items", 1)
		);

		Assert.AreEqual("Items", refusal.ParamName);
		Assert.Contains("'many'", refusal.Message);
	}

	[TestMethod]
	public void ValidatePlural_AFormThatNamesAnIndexThePast_IsRefused()
	{
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidatePlural(new PluralText("de", "{0}") { Zero = "{2}" }, "Items", 2));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidatePlural(new PluralText("de", "{0} {1}"), "Items", 1));
		Assert.ThrowsExactly<ArgumentException>(() => CompositeFormatValidation.ValidatePlural(new PluralText("de", "{count} items"), "Items", 1));
	}

	[TestMethod]
	public void ValidatePlural_ANullTextOrNameOrACountBelowOne_IsRefused()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.ValidatePlural((PluralText)null!, "Items", 1));
		Assert.ThrowsExactly<ArgumentNullException>(() => CompositeFormatValidation.ValidatePlural(s_polishItems, null!, 1));
		Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => CompositeFormatValidation.ValidatePlural(s_polishItems, "Items", 0));
	}

	[TestMethod]
	public void FromForms_AHostLookup_BuildsTheTextWithTheFormsItReturned()
	{
		var forms = new Dictionary<string, string>
		{
			["one"] = "{0} element",
			["few"] = "{0} elementy",
			["many"] = "{0} elementow",
			["other"] = "{0} elementu",
		};
		var asked = new List<string>();

		PluralText text = PluralText.FromForms(
			"pl",
			name =>
			{
				asked.Add(name);
				return forms.GetValueOrDefault(name);
			}
		);

		Assert.AreEqual("pl", text.LanguageTag);
		Assert.AreEqual("{0} elementu", text.Other);
		Assert.AreEqual("{0} element", text.One);
		Assert.AreEqual("{0} elementy", text.Few);
		Assert.AreEqual("{0} elementow", text.Many);
		Assert.IsNull(text.Zero);
		Assert.IsNull(text.Two);
		CollectionAssert.AreEquivalent(new[] { "zero", "one", "two", "few", "many", "other" }, asked);
		Assert.AreEqual("22 elementy", text.Format(22, CultureInfo.InvariantCulture));
	}

	[TestMethod]
	public void FromForms_AHostWithNoOtherForm_IsRefused()
	{
		ArgumentException refusal = Assert.ThrowsExactly<ArgumentException>(() => PluralText.FromForms("en", name => name == "one" ? "{0} item" : null));

		Assert.AreEqual("getForm", refusal.ParamName);
	}

	[TestMethod]
	public void FromForms_NullArguments_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => PluralText.FromForms(null!, _ => "x"));
		Assert.ThrowsExactly<ArgumentNullException>(() => PluralText.FromForms("en", null!));
	}

	[TestMethod]
	public void GetPluralText_APluralObjectOfTheLoadedLanguage_HoldsItsFormsAndItsLanguage()
	{
		Localizer localizer = Load("pl");

		PluralText text = localizer.GetPluralText("App.Items");

		Assert.AreEqual("{0} element", text.One);
		Assert.AreEqual("{0} elementy", text.Few);
		Assert.AreEqual("{0} elementow", text.Many);
		Assert.AreEqual("{0} elementu", text.Other);
		Assert.IsNull(text.Zero);
		Assert.IsNull(text.Two);
		Assert.AreEqual("pl", text.LanguageTag);
	}

	[TestMethod]
	[DataRow(1, "1 element")]
	[DataRow(2, "2 elementy")]
	[DataRow(5, "5 elementow")]
	[DataRow(22, "22 elementy")]
	[DataRow(25, "25 elementow")]
	public void GetPluralText_APolishText_PicksTheFormEvenWhenTheCultureIsEnglish(int count, string expected) =>
		Assert.AreEqual(expected, Load("pl").GetPluralText("App.Items").Format(count, CultureInfo.GetCultureInfo("en-US")));

	[TestMethod]
	public void GetPluralText_AnObjectOfTheParentLanguage_IsReadWholeFromThatFile()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("pl", "App", """{ "Items": { "one": "{0} element", "other": "{0} elementu" } }""")
			.With("pl-PL", "App", """{ "Items": { "few": "{0} elementy" } }""");

		var localizer = new Localizer(source);

		Assert.IsTrue(localizer.LoadLanguage("pl-PL"));

		PluralText text = localizer.GetPluralText("App.Items");

		Assert.AreEqual("{0} element", text.One);
		Assert.AreEqual("{0} elementu", text.Other);
		Assert.IsNull(text.Few, "A form of another file never joins the forms of this one.");
		Assert.AreEqual("pl-PL", text.LanguageTag);
	}

	[TestMethod]
	public void GetPluralText_AnObjectOnlyTheFallbackLanguageHolds_NamesTheFallbackLanguage()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("en", "App", EnglishFile)
			.With("ru", "App", """{ "Other": "x" }""");

		var localizer = new Localizer(source);

		Assert.IsTrue(localizer.LoadLanguage("ru"));

		PluralText text = localizer.GetPluralText("App.Items");

		Assert.AreEqual("en", text.LanguageTag);
		Assert.AreEqual("21 items", text.Format(21, CultureInfo.GetCultureInfo("ru-RU")));
		Assert.AreEqual("1 item", text.Format(1, CultureInfo.GetCultureInfo("ru-RU")));
	}

	[TestMethod]
	public void GetPluralText_AFallbackSiblingOfTheLoadedRegion_NamesTheLanguageOfTheFile()
	{
		const string portuguese = """{ "Files": { "one": "{0} ficheiro", "other": "{0} ficheiros" } }""";

		var localizer = new Localizer(
			new FakeLocalizationFileSource().With("pt-BR", "App", """{ "Title": "Arquivos" }""").With("pt-PT", "App", portuguese),
			new LocalizerOptions { FallbackLanguageTag = "pt-PT" }
		);

		Assert.IsTrue(localizer.LoadLanguage("pt-BR"));

		PluralText text = localizer.GetPluralText("App.Files");

		Assert.AreEqual("pt-PT", text.LanguageTag, "A fallback of the same language that is no parent keeps its own rule.");
		Assert.AreEqual("0 ficheiros", text.Format(0, CultureInfo.InvariantCulture));
	}

	[TestMethod]
	public void GetPluralText_AnEarlierFileWithFormsButNoOther_IsReportedOnceAsAMissingOtherForm()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("pl", "App", """{ "Items": { "one": "{0} element" } }""")
			.With("en", "App", EnglishFile);

		var localizer = new Localizer(source);
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		Assert.IsTrue(localizer.LoadLanguage("pl"));

		_ = localizer.GetPluralText("App.Items");
		_ = localizer.GetPlural("App.Items", 3);

		LocalizationIssue issue = Assert.ContainsSingle(issues.Where(candidate => candidate.Kind == LocalizationIssueKind.MissingKey));

		Assert.AreEqual("App.Items.other", issue.Key);
		Assert.AreEqual("pl", issue.LanguageTag);
		Assert.AreEqual("App", issue.FileName);
	}

	[TestMethod]
	public void GetPluralText_AFileWithOnlyOneOtherForm_YieldsToAFileThatHoldsOther()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("pl", "App", """{ "Items": { "one": "{0} element" } }""")
			.With("en", "App", EnglishFile);

		var localizer = new Localizer(source);

		Assert.IsTrue(localizer.LoadLanguage("pl"));

		PluralText text = localizer.GetPluralText("App.Items");

		Assert.AreEqual("en", text.LanguageTag);
		Assert.AreEqual("{0} item", text.One);
	}

	[TestMethod]
	public void GetPluralText_APlainString_BecomesTheOtherForm()
	{
		PluralText text = Load("en").GetPluralText("App.Single");

		Assert.AreEqual("Always {0}", text.Other);
		Assert.IsNull(text.One);
		Assert.AreEqual("Always 7", text.Format(7, CultureInfo.InvariantCulture));
	}

	[TestMethod]
	public void GetPluralText_AKeyWithNoOtherForm_ReportsAMissingKeyAndTakesTheLastSegment()
	{
		var localizer = new Localizer(new FakeLocalizationFileSource().With("pl", "App", PolishFile), new LocalizerOptions { FallbackLanguageTag = null });

		Assert.IsTrue(localizer.LoadLanguage("pl"));

		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		PluralText text = localizer.GetPluralText("App.NoOther");

		Assert.AreEqual("NoOther", text.Other);
		Assert.AreEqual("jeden", text.One);
		Assert.IsTrue(issues.Any(issue => issue.Kind == LocalizationIssueKind.MissingKey && issue.Key == "App.NoOther"));
	}

	[TestMethod]
	public void GetPluralText_AMissingKey_ReportsItAndNeverThrows()
	{
		Localizer localizer = Load("en");
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		PluralText text = localizer.GetPluralText("App.Nope");

		Assert.AreEqual("Nope", text.Other);
		Assert.IsTrue(issues.Any(issue => issue.Kind == LocalizationIssueKind.MissingKey));
	}

	[TestMethod]
	public void GetPluralText_ALanguageWithNoPluralRule_ReportsItOnce()
	{
		var localizer = new Localizer(new FakeLocalizationFileSource().With("xx", "App", EnglishFile));
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		Assert.IsTrue(localizer.LoadLanguage("xx"));

		_ = localizer.GetPluralText("App.Items");
		_ = localizer.GetPluralText("App.Items");

		Assert.AreEqual(LocalizationIssueKind.MissingPluralRule, Assert.ContainsSingle(issues).Kind);
	}

	[TestMethod]
	public void GetPluralText_AKeyWithATilde_IsAbsolute() => Assert.AreEqual("{0} items", Load("en").GetPluralText("~App.Items").Other);

	[TestMethod]
	public void GetPluralText_ThroughAScopedLocalizer_ReadsAnAbsoluteKey()
	{
		Localizer localizer = Load("en");

		PluralText text = localizer.For<StubSettingsViewModel>().GetPluralText("~App.Items");

		Assert.AreEqual("{0} items", text.Other);
	}

	[TestMethod]
	public void GetPluralText_ANullKey_IsRejected() => Assert.ThrowsExactly<ArgumentNullException>(() => Load("en").GetPluralText(null!));

	private static Localizer Load(string languageTag)
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource().With("en", "App", EnglishFile).With("pl", "App", PolishFile);
		var localizer = new Localizer(source);

		Assert.IsTrue(localizer.LoadLanguage(languageTag));

		return localizer;
	}
}
