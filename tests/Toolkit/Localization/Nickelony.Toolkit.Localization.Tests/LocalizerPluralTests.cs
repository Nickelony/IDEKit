namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>Covers the plural forms and the placeholders of <see cref="Localizer"/>.</summary>
[TestClass]
public sealed class LocalizerPluralTests
{
	private const string Polish = """
		{
			"Items": { "one": "{count} element", "few": "{count} elementy", "many": "{count} elementow", "other": "{count} elementu" },
			"Plain": "Zawsze {0}",
			"NoMany": { "one": "jeden", "other": "inne {count}" }
		}
		""";

	private const string English = """
		{
			"Items": { "one": "{count} item", "other": "{count} items" },
			"Greeting": "Hello {name}, you have {0:N1} points and {missing}.",
			"Broken": "Open { and {0:Z} and {name",
			"Braces": "Use {{braces}} {0}"
		}
		""";

	private static Localizer Load(string languageTag)
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource().With("en", "App", English).With("pl", "App", Polish);
		var localizer = new Localizer(source);

		Assert.IsTrue(localizer.LoadLanguage(languageTag));

		return localizer;
	}

	[TestMethod]
	[DataRow(1, "1 element")]
	[DataRow(2, "2 elementy")]
	[DataRow(3, "3 elementy")]
	[DataRow(4, "4 elementy")]
	[DataRow(5, "5 elementow")]
	[DataRow(0, "0 elementow")]
	[DataRow(12, "12 elementow")]
	[DataRow(14, "14 elementow")]
	[DataRow(22, "22 elementy")]
	[DataRow(25, "25 elementow")]
	[DataRow(112, "112 elementow")]
	public void GetPlural_Polish_SelectsTheFormByTheCldrRules(int count, string expected) =>
		Assert.AreEqual(expected, Load("pl").GetPlural("App.Items", count));

	[TestMethod]
	[DataRow(1, "1 item")]
	[DataRow(0, "0 items")]
	[DataRow(2, "2 items")]
	[DataRow(21, "21 items")]
	public void GetPlural_English_SelectsOneOrOther(int count, string expected) =>
		Assert.AreEqual(expected, Load("en").GetPlural("App.Items", count));

	[TestMethod]
	[DataRow("ru", 1, "one")]
	[DataRow("ru", 21, "one")]
	[DataRow("ru", 11, "many")]
	[DataRow("ru", 3, "few")]
	[DataRow("ru", 5, "many")]
	[DataRow("fr", 0, "one")]
	[DataRow("fr", 2, "other")]
	[DataRow("pt-BR", 1, "one")]
	[DataRow("cs", 3, "few")]
	[DataRow("cs", 5, "other")]
	[DataRow("ja", 1, "other")]
	[DataRow("ar", 0, "zero")]
	[DataRow("ar", 2, "two")]
	[DataRow("ar", 5, "few")]
	[DataRow("ar", 15, "many")]
	[DataRow("ar", 100, "other")]
	[DataRow("xx", 1, "one")]
	public void PluralRules_Select_FollowsTheCldrRuleOfTheLanguage(string languageTag, int count, string expected) =>
		Assert.AreEqual(expected, PluralRules.Select(languageTag, count));

	[TestMethod]
	public void GetPlural_ALanguageWithNoPluralRule_ReportsItOnceAndTakesTheEnglishRule()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource().With("xx", "App", English);

		var localizer = new Localizer(source);
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		Assert.IsTrue(localizer.LoadLanguage("xx"));
		Assert.AreEqual("1 item", localizer.GetPlural("App.Items", 1));
		Assert.AreEqual("2 items", localizer.GetPlural("App.Items", 2));
		Assert.AreEqual("3 items", localizer.GetPlural("App.Items", 3));

		LocalizationIssue issue = issues.Single();

		Assert.AreEqual(LocalizationIssueKind.MissingPluralRule, issue.Kind);
		Assert.AreEqual("xx", issue.LanguageTag);
	}

	[TestMethod]
	public void GetPlural_ALanguageWithAPluralRule_ReportsNoIssue()
	{
		Localizer localizer = Load("pl");
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		_ = localizer.GetPlural("App.Items", 3);

		Assert.IsEmpty(issues);
	}

	[TestMethod]
	public void GetPlural_EuropeanPortugueseZero_TakesTheOtherForm()
	{
		const string portuguese = """{ "Files": { "one": "{count} ficheiro", "other": "{count} ficheiros" } }""";

		var localizer = new Localizer(new FakeLocalizationFileSource().With("pt-PT", "App", portuguese).With("pt-BR", "App", portuguese));

		Assert.IsTrue(localizer.LoadLanguage("pt-PT"));
		Assert.AreEqual("0 ficheiros", localizer.GetPlural("App.Files", 0));
		Assert.IsTrue(localizer.LoadLanguage("pt-BR"));
		Assert.AreEqual("0 ficheiro", localizer.GetPlural("App.Files", 0));
	}

	[TestMethod]
	public void GetPlural_AnObjectOnlyTheFallbackLanguageHolds_IsSelectedByTheRuleOfThatLanguage()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("en", "App", English)
			.With("ru", "App", """{ "Other": "x" }""");

		var localizer = new Localizer(source);
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		Assert.IsTrue(localizer.LoadLanguage("ru"));
		Assert.AreEqual("21 items", localizer.GetPlural("App.Items", 21), "The Russian rule would pick the one form.");
		Assert.AreEqual("1 item", localizer.GetPlural("App.Items", 1));
		Assert.IsEmpty(issues);
	}

	[TestMethod]
	public void GetPlural_ARegionWhoseFileIsTheParent_KeepsTheRuleOfTheRegion()
	{
		const string portuguese = """{ "Files": { "one": "{count} ficheiro", "other": "{count} ficheiros" } }""";

		var localizer = new Localizer(new FakeLocalizationFileSource().With("pt", "App", portuguese));

		Assert.IsTrue(localizer.LoadLanguage("pt-PT"));
		Assert.AreEqual("0 ficheiros", localizer.GetPlural("App.Files", 0));
		Assert.AreEqual("pt-PT", localizer.GetPluralText("App.Files").LanguageTag);

		Assert.IsTrue(localizer.LoadLanguage("pt-BR"));
		Assert.AreEqual("0 ficheiro", localizer.GetPlural("App.Files", 0));
	}

	[TestMethod]
	public void GetPlural_AFallbackSiblingOfTheLoadedRegion_KeepsItsOwnRule()
	{
		const string brazilian = """{ "Title": "Arquivos" }""";
		const string portuguese = """{ "Files": { "one": "{count} ficheiro", "other": "{count} ficheiros" } }""";

		var localizer = new Localizer(
			new FakeLocalizationFileSource().With("pt-BR", "App", brazilian).With("pt-PT", "App", portuguese),
			new LocalizerOptions { FallbackLanguageTag = "pt-PT" }
		);

		Assert.IsTrue(localizer.LoadLanguage("pt-BR"));
		Assert.AreEqual("0 ficheiros", localizer.GetPlural("App.Files", 0), "The pt-PT file picks by the rule of pt-PT.");
		Assert.AreEqual("1 ficheiro", localizer.GetPlural("App.Files", 1));
	}

	[TestMethod]
	public void GetPlural_AFormTheFileLacks_FallsBackToOther() => Assert.AreEqual("inne 3", Load("pl").GetPlural("App.NoMany", 3));

	[TestMethod]
	public void GetPlural_APlainString_IsUsedForEveryCount() => Assert.AreEqual("Zawsze 7", Load("pl").GetPlural("App.Plain", 7));

	[TestMethod]
	public void GetPlural_NamedArguments_FillTheString()
	{
		Localizer localizer = Load("en");

		string text = localizer.GetPlural("App.Items", 3, new Dictionary<string, object?> { ["extra"] = 1 });

		Assert.AreEqual("3 items", text);
	}

	[TestMethod]
	public void Format_PositionalNamedAndFormattedPlaceholders_AreFilled()
	{
		Localizer localizer = Load("en");

		string text = localizer.Format("App.Greeting", new Dictionary<string, object?> { ["name"] = "Ana", ["missing"] = "nothing" });

		Assert.AreEqual("Hello Ana, you have {0:N1} points and nothing.", text, "A positional placeholder has no argument here, so it stays.");
	}

	[TestMethod]
	public void Format_APositionalArgument_IsFormattedWithTheCultureOfTheLanguage()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("en", "App", """{ "Size": "{0:N1} MB" }""")
			.With("pl", "App", """{ "Size": "{0:N1} MB" }""");

		var localizer = new Localizer(source);

		localizer.LoadLanguage("pl");

		Assert.AreEqual("1,5 MB", localizer.Format("App.Size", 1.5), "Polish writes the decimal comma.");

		localizer.LoadLanguage("en");

		Assert.AreEqual("1.5 MB", localizer.Format("App.Size", 1.5));
	}

	[TestMethod]
	[DataRow("pl-PL")]
	[DataRow("pl_PL")]
	public void Format_ATagWithAnUnderscore_IsFormattedWithTheCultureOfTheLanguage(string tag)
	{
		var localizer = new Localizer(new FakeLocalizationFileSource().With("pl", "App", """{ "Size": "{0:N1} MB" }"""));

		Assert.IsTrue(localizer.LoadLanguage(tag));
		Assert.AreEqual("1,5 MB", localizer.Format("App.Size", 1.5));
	}

	[TestMethod]
	public void Format_AnInvalidPlaceholder_DoesNotThrowKeepsTheTextAndReportsIt()
	{
		Localizer localizer = Load("en");
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (_, e) => issues.Add(e.Issue);

		string text = localizer.Format("App.Broken", 1);

		Assert.AreEqual("Open { and {0:Z} and {name", text.Replace("{0:Z}", "{0:Z}"));
		Assert.IsNotEmpty(issues);
		Assert.IsTrue(issues.All(issue => issue.Kind == LocalizationIssueKind.InvalidPlaceholder));
	}

	[TestMethod]
	public void Format_ADoubledBrace_StandsForOneBrace() => Assert.AreEqual("Use {braces} 9", Load("en").Format("App.Braces", 9));

	[TestMethod]
	public void Format_AMissingKey_FillsThePlaceholdersOfTheLastSegmentWithoutThrowing() =>
		Assert.AreEqual("Nope", Load("en").Format("App.Nope", 1, 2));
}
