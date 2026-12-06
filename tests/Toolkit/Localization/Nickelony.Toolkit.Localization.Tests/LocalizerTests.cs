using System.ComponentModel;

namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Covers the lookup, the fallback chain, the language switch and the reports of a <see cref="Localizer"/>.
/// </summary>
[TestClass]
public sealed class LocalizerTests
{
	private const string English = """
		{
			// A comment and a trailing comma are allowed.
			"MainWindow": { "Title": "Editor", "Hint": "Line one\\nLine two", },
			"Only": "English only"
		}
		""";

	private static FakeLocalizationFileSource Source() => new FakeLocalizationFileSource().With("en", "Editor", English);

	private static Localizer LoadedLocalizer(FakeLocalizationFileSource source, string languageTag = "en", LocalizerOptions? options = null)
	{
		var localizer = new Localizer(source, options);

		Assert.IsTrue(localizer.LoadLanguage(languageTag));

		return localizer;
	}

	[TestMethod]
	public void Indexer_AKeyOfALoadedFile_ReturnsTheString()
	{
		Localizer localizer = LoadedLocalizer(Source());

		Assert.AreEqual("Editor", localizer["Editor.MainWindow.Title"]);
		Assert.AreEqual("Line one\nLine two", localizer["Editor.MainWindow.Hint"], "The escapes of a value become characters.");
		Assert.AreEqual("English only", localizer["Editor.Only"]);
	}

	[TestMethod]
	public void Indexer_ALeadingTilde_IsDropped() => Assert.AreEqual("Editor", LoadedLocalizer(Source())["~Editor.MainWindow.Title"]);

	[TestMethod]
	public void Indexer_AMissingKey_ReturnsTheLastSegmentAndReportsItOnce()
	{
		Localizer localizer = LoadedLocalizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.AreEqual("Nope", localizer["Editor.MainWindow.Nope"]);
		Assert.AreEqual("Nope", localizer["Editor.MainWindow.Nope"]);

		LocalizationIssue issue = Assert.ContainsSingle(issues);

		Assert.AreEqual(LocalizationIssueKind.MissingKey, issue.Kind);
		Assert.AreEqual("Editor.MainWindow.Nope", issue.Key);
	}

	[TestMethod]
	public void Indexer_AKeyWhoseFileExistsInNoLanguage_ReportsAMissingFile()
	{
		Localizer localizer = LoadedLocalizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.AreEqual("Browse", localizer["Generic.Browse"]);

		Assert.AreEqual(LocalizationIssueKind.MissingFile, Assert.ContainsSingle(issues).Kind);
	}

	[TestMethod]
	public void Indexer_AKeyWithoutAFileSegment_ReportsAMissingKey()
	{
		Localizer localizer = LoadedLocalizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.AreEqual("Title", localizer["Title"]);
		Assert.AreEqual("", localizer[""]);

		Assert.IsNotEmpty(issues);
		Assert.IsTrue(issues.All(issue => issue.Kind == LocalizationIssueKind.MissingKey));
	}

	[TestMethod]
	public void Indexer_BeforeALanguageIsLoaded_ReturnsTheLastSegmentWithoutThrowing()
	{
		var localizer = new Localizer(Source());

		Assert.AreEqual("Title", localizer["Editor.MainWindow.Title"]);
		Assert.IsFalse(localizer.IsLanguageLoaded);
		Assert.IsNull(localizer.LanguageTag);
	}

	[TestMethod]
	public void LoadLanguage_ARegionalTag_FallsBackToTheLanguageAndThenToEnglish()
	{
		FakeLocalizationFileSource source = Source()
			.With("pt", "Editor", """{ "MainWindow": { "Title": "Editor PT" } }""")
			.With("pt-BR", "Editor", """{ "MainWindow": { "Title": "Editor BR", "Hint": "Dica" } }""");

		Localizer localizer = LoadedLocalizer(source, "pt-BR");

		Assert.AreEqual("Editor BR", localizer["Editor.MainWindow.Title"], "The regional file wins.");
		Assert.AreEqual("Dica", localizer["Editor.MainWindow.Hint"]);
		Assert.AreEqual("English only", localizer["Editor.Only"], "A string only English holds comes last.");

		Assert.AreEqual("pt-BR", localizer.LanguageTag);

		localizer.LoadLanguage("pt");

		Assert.AreEqual("Editor PT", localizer["Editor.MainWindow.Title"]);
		Assert.AreEqual("Line one\nLine two", localizer["Editor.MainWindow.Hint"], "The parent lacks the string, so English supplies it.");
	}

	[TestMethod]
	public void LoadLanguage_TheTagIsComparedIgnoringCase()
	{
		FakeLocalizationFileSource source = Source().With("PT-br", "Editor", """{ "MainWindow": { "Title": "Editor BR" } }""");
		Assert.AreEqual("Editor BR", LoadedLocalizer(source, "pt-BR")["Editor.MainWindow.Title"]);
	}

	[TestMethod]
	public void LoadLanguage_ALanguageTheSourceLacks_ReturnsFalseReportsItAndKeepsTheLoadedLanguage()
	{
		Localizer localizer = LoadedLocalizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.AreEqual("en", localizer.LanguageTag);
		Assert.AreEqual(LocalizationIssueKind.MissingLanguage, Assert.ContainsSingle(issues).Kind);
		Assert.AreEqual("Editor", localizer["Editor.MainWindow.Title"]);
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagOnTheFirstLoad_LoadsTheFallbackReportsTheTagAndReturnsFalse()
	{
		var localizer = new Localizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.AreEqual("en", localizer.LanguageTag);
		Assert.IsTrue(localizer.IsLanguageLoaded);
		Assert.AreEqual("Editor", localizer["Editor.MainWindow.Title"]);

		LocalizationIssue issue = Assert.ContainsSingle(issues);

		Assert.AreEqual(LocalizationIssueKind.MissingLanguage, issue.Kind);
		Assert.AreEqual("de", issue.LanguageTag);
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagOnTheFirstLoad_RaisesTheSameNotificationsAsAnyLoad()
	{
		var localizer = new Localizer(Source());
		var names = new List<string?>();

		((INotifyPropertyChanged)localizer).PropertyChanged += (_, e) => names.Add(e.PropertyName);

		localizer.LoadLanguage("de");

		Assert.Contains(nameof(Localizer.LanguageTag), names);
		Assert.Contains(nameof(Localizer.IsLanguageLoaded), names);
		Assert.Contains("Item[]", names);
		Assert.Contains("Item", names);
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagOnTheFirstLoad_LoadsTheParentsOfARegionalFallback()
	{
		FakeLocalizationFileSource source = Source().With("en-GB", "Editor", """{ "MainWindow": { "Title": "Editor GB" } }""");
		var localizer = new Localizer(source, new LocalizerOptions { FallbackLanguageTag = "en-GB" });

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.AreEqual("en-GB", localizer.LanguageTag);
		Assert.AreEqual("Editor GB", localizer["Editor.MainWindow.Title"]);
		Assert.AreEqual("English only", localizer["Editor.Only"], "The parent of the fallback tag supplies the rest.");
	}

	[TestMethod]
	public void LoadLanguage_TheFallbackOfAMissingTag_IsReplacedByALaterLoadAndKeptByALaterMissingTag()
	{
		FakeLocalizationFileSource source = Source().With("pt", "Editor", """{ "MainWindow": { "Title": "Editor PT" } }""");
		var localizer = new Localizer(source);

		Assert.IsFalse(localizer.LoadLanguage("de"));
		Assert.IsTrue(localizer.LoadLanguage("pt"));
		Assert.IsFalse(localizer.LoadLanguage("fr"));

		Assert.AreEqual("pt", localizer.LanguageTag, "A later missing tag leaves the language that the later load put there.");
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagWhenTheSourceLacksTheFallbackToo_LoadsNothing()
	{
		var localizer = new Localizer(new FakeLocalizationFileSource().With("pt", "Editor", English));

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.IsNull(localizer.LanguageTag);
		Assert.IsFalse(localizer.IsLanguageLoaded);
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagWithoutAFallbackLanguage_LoadsNothing()
	{
		var localizer = new Localizer(Source(), new LocalizerOptions { FallbackLanguageTag = null });

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.IsNull(localizer.LanguageTag);
	}

	[TestMethod]
	public void LoadLanguage_ASourceWhoseProbeThrows_ReportsAnInvalidFileReturnsFalseAndKeepsTheLoadedLanguage()
	{
		foreach (Exception failure in new Exception[] { new IOException("The share is gone."), new UnauthorizedAccessException("Access denied.") })
		{
			FakeLocalizationFileSource source = Source().WithFailingProbe("de", failure);
			Localizer localizer = LoadedLocalizer(source);
			List<LocalizationIssue> issues = Collect(localizer);

			Assert.IsFalse(localizer.LoadLanguage("de"));

			LocalizationIssue issue = Assert.ContainsSingle(issues);

			Assert.AreEqual(LocalizationIssueKind.InvalidFile, issue.Kind);
			Assert.AreEqual("de", issue.LanguageTag);
			Assert.AreSame(failure, issue.Exception);
			Assert.Contains(failure.Message, issue.Message);

			Assert.AreEqual("en", localizer.LanguageTag);
			Assert.AreEqual("Editor", localizer["Editor.MainWindow.Title"]);
		}
	}

	[TestMethod]
	public void LoadLanguage_ASourceWhoseProbeThrowsOnTheFirstLoad_LoadsNothingNotEvenTheFallback()
	{
		FakeLocalizationFileSource source = Source().WithFailingProbe("de", new IOException("The share is gone."));
		var localizer = new Localizer(source);
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.IsNull(localizer.LanguageTag);
		Assert.IsFalse(localizer.IsLanguageLoaded);
		Assert.AreEqual(LocalizationIssueKind.InvalidFile, Assert.ContainsSingle(issues).Kind);
	}

	[TestMethod]
	public void LoadLanguage_ASourceWhoseProbeThrowsForTheFallbackOfALanguageItHolds_LoadsTheLanguageWithoutTheFallback()
	{
		FakeLocalizationFileSource source = Source().With("pt", "Editor", """{ "MainWindow": { "Title": "Editor PT" } }""");
		Localizer localizer = LoadedLocalizer(source, "pt");
		List<LocalizationIssue> issues = Collect(localizer);

		source.WithFailingProbe("en", new IOException("The share is gone."));

		Assert.IsTrue(localizer.LoadLanguage("pt-BR"));

		LocalizationIssue issue = Assert.ContainsSingle(issues);

		Assert.AreEqual(LocalizationIssueKind.InvalidFile, issue.Kind);
		Assert.AreEqual("en", issue.LanguageTag, "The issue names the tag whose answer failed, not the tag that was requested.");

		Assert.AreEqual("pt-BR", localizer.LanguageTag);
		Assert.AreEqual("Editor PT", localizer["Editor.MainWindow.Title"]);
		Assert.AreEqual("Only", localizer["Editor.Only"], "The fallback whose answer failed is left out of the chain.");
	}

	[TestMethod]
	public void LoadLanguage_ASourceWhoseProbeThrowsForTheRequestedTagOfAParentItHolds_LoadsTheParentAndNamesTheTag()
	{
		FakeLocalizationFileSource source = Source()
			.With("pt", "Editor", """{ "MainWindow": { "Title": "Editor PT" } }""")
			.WithFailingProbe("pt-BR", new UnauthorizedAccessException("Access denied."));

		var localizer = new Localizer(source);
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsTrue(localizer.LoadLanguage("pt-BR"));

		LocalizationIssue issue = Assert.ContainsSingle(issues);

		Assert.AreEqual(LocalizationIssueKind.InvalidFile, issue.Kind);
		Assert.AreEqual("pt-BR", issue.LanguageTag);

		Assert.AreEqual("pt-BR", localizer.LanguageTag);
		Assert.AreEqual("Editor PT", localizer["Editor.MainWindow.Title"]);
		Assert.AreEqual("English only", localizer["Editor.Only"], "The fallback that answered still serves.");
	}

	[TestMethod]
	public void LoadLanguage_ASourceWhoseProbeThrowsForAParentOfAMissingTag_ReturnsFalseWithoutMissingLanguageOrFallback()
	{
		FakeLocalizationFileSource source = Source().WithFailingProbe("pt", new IOException("The share is gone."));
		var localizer = new Localizer(source);
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsFalse(localizer.LoadLanguage("pt-BR"));

		LocalizationIssue issue = Assert.ContainsSingle(issues);

		Assert.AreEqual(LocalizationIssueKind.InvalidFile, issue.Kind);
		Assert.AreEqual("pt", issue.LanguageTag);

		Assert.IsFalse(localizer.IsLanguageLoaded, "The source could not tell, so not even the fallback loads.");
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagWhoseFallbackProbeThrows_ReportsBothAndLoadsNothing()
	{
		FakeLocalizationFileSource source = Source().WithFailingProbe("en", new IOException("The share is gone."));
		var localizer = new Localizer(source);
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.IsFalse(localizer.IsLanguageLoaded);

		Assert.AreSequenceEqual(
			[LocalizationIssueKind.InvalidFile, LocalizationIssueKind.MissingLanguage],
			issues.Select(issue => issue.Kind)
		);

		Assert.AreEqual("en", issues[0].LanguageTag);
		Assert.AreEqual("de", issues[1].LanguageTag);
	}

	[TestMethod]
	public void LoadLanguage_AMissingTagOnTheFirstLoad_AsksTheSourceOncePerTag()
	{
		FakeLocalizationFileSource source = Source();
		var localizer = new Localizer(source);

		Assert.IsFalse(localizer.LoadLanguage("de"));

		Assert.AreEqual(2, source.ProbeCount, "The tag and the fallback are asked once each, and the load of the fallback reuses the answer.");
	}

	[TestMethod]
	public void LoadLanguage_AfterAProbeThatThrew_LoadsWhenTheSourceRecovers()
	{
		FakeLocalizationFileSource source = Source().With("de", "Editor", """{ "MainWindow": { "Title": "Editor DE" } }""");
		var localizer = new Localizer(source);

		source.WithFailingProbe("de", new IOException("The share is gone."));

		Assert.IsFalse(localizer.LoadLanguage("de"));
		Assert.IsFalse(localizer.IsLanguageLoaded);

		source.WithRecoveredProbe("de");

		Assert.IsTrue(localizer.LoadLanguage("de"));
		Assert.AreEqual("Editor DE", localizer["Editor.MainWindow.Title"]);
	}

	[TestMethod]
	public void LoadLanguage_ASourceThatThrowsAnotherException_LetsItEscape()
	{
		FakeLocalizationFileSource source = Source().WithFailingProbe("de", new InvalidOperationException("A bug of the source."));
		Assert.ThrowsExactly<InvalidOperationException>(() => new Localizer(source).LoadLanguage("de"));
	}

	[TestMethod]
	public void LoadLanguage_ABlankTag_Throws()
	{
		var localizer = new Localizer(Source());

		Assert.ThrowsExactly<ArgumentException>(() => localizer.LoadLanguage(" "));
		Assert.ThrowsExactly<ArgumentException>(() => localizer.LoadLanguage(null!));
	}

	[TestMethod]
	public void LoadLanguage_RaisesTheIndexerNotificationSoABindingRefreshes()
	{
		var localizer = new Localizer(Source());
		var names = new List<string?>();

		((INotifyPropertyChanged)localizer).PropertyChanged += (_, e) => names.Add(e.PropertyName);

		localizer.LoadLanguage("en");

		Assert.Contains("Item[]", names);
		Assert.Contains("Item", names, "Avalonia listens for the second spelling of the indexer.");
		Assert.Contains(nameof(Localizer.LanguageTag), names);
	}

	[TestMethod]
	public void LoadLanguage_PreloadedFiles_AreReadOnceAndNotAgainByLookups()
	{
		FakeLocalizationFileSource source = Source();

		Localizer localizer = LoadedLocalizer(source, options: new LocalizerOptions { PreloadedFiles = ["Editor"] });

		int afterLoad = source.ReadCount;

		_ = localizer["Editor.MainWindow.Title"];
		_ = localizer["Editor.Only"];

		Assert.AreEqual(afterLoad, source.ReadCount);
	}

	[TestMethod]
	public void Indexer_AFileThatIsNotPreloaded_IsReadOnFirstUseOnce()
	{
		FakeLocalizationFileSource source = Source();
		Localizer localizer = LoadedLocalizer(source);

		_ = localizer["Editor.Only"];
		_ = localizer["Editor.MainWindow.Title"];

		Assert.AreEqual(1, source.ReadCount, "The language is its own fallback, so the file is read once.");
	}

	[TestMethod]
	public void Indexer_AnInvalidFile_IsReportedOnceAndTheOtherFilesStillResolve()
	{
		FakeLocalizationFileSource source = Source().With("en", "Broken", "{ not json").WithUnreadable("en", "Locked");
		Localizer localizer = LoadedLocalizer(source);

		List<LocalizationIssue> issues = Collect(localizer);

		Assert.AreEqual("A", localizer["Broken.A"]);
		Assert.AreEqual("A", localizer["Broken.A"]);
		Assert.AreEqual("B", localizer["Locked.B"]);
		Assert.AreEqual("Close", localizer["Common.Close"], "Common is a missing file, so the last segment shows.");

		Assert.AreEqual(2, issues.Count(issue => issue.Kind == LocalizationIssueKind.InvalidFile));
		Assert.IsNotNull(issues.First(issue => issue.Kind == LocalizationIssueKind.InvalidFile).Exception);
	}

	[TestMethod]
	public void Indexer_AFileWhoseRootIsNotAnObject_IsReportedAsAnInvalidFile()
	{
		Localizer localizer = LoadedLocalizer(Source().With("en", "List", "[1, 2]"));
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.AreEqual("Item", localizer["List.Item"]);
		Assert.AreEqual(LocalizationIssueKind.InvalidFile, issues[0].Kind);
		Assert.AreEqual(LocalizationIssueKind.MissingKey, issues[1].Kind, "The invalid file holds no strings, so the key is missing too.");
	}

	[TestMethod]
	public void IssueReported_AHandlerThatThrows_DoesNotBreakTheLookup()
	{
		Localizer localizer = LoadedLocalizer(Source());

		localizer.IssueReported += static (_, _) => throw new InvalidOperationException("The host handler failed.");

		Assert.AreEqual("Nope", localizer["Editor.Nope"]);
	}

	[TestMethod]
	public void TryGetValue_AMissingKey_ReportsNothing()
	{
		Localizer localizer = LoadedLocalizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.IsFalse(localizer.TryGetValue("Editor.Nope", out _));
		Assert.IsTrue(localizer.TryGetValue("~Editor.MainWindow.Title", out string? value));
		Assert.AreEqual("Editor", value);
		Assert.IsEmpty(issues);
	}

	[TestMethod]
	public void Current_HoldsTheInstanceAHostSets()
	{
		Localizer? before = Localizer.Current;

		try
		{
			var localizer = new Localizer(Source());

			Localizer.Current = localizer;

			Assert.AreSame(localizer, Localizer.Current);
		}
		finally
		{
			Localizer.Current = before;
		}
	}

	[TestMethod]
	public async Task Indexer_ConcurrentLookupsAndASwitch_NeverThrowAndSeeAWholeLanguage()
	{
		FakeLocalizationFileSource source = Source().With("pt", "Editor", """{ "MainWindow": { "Title": "Editor PT" } }""");
		Localizer localizer = LoadedLocalizer(source);

		void ReadRepeatedly()
		{
			for (int i = 0; i < 2000; i++)
				Assert.IsTrue(localizer["Editor.MainWindow.Title"] is "Editor" or "Editor PT");
		}

		Task[] readers = [.. Enumerable.Range(0, 4).Select(_ => Task.Run(ReadRepeatedly, TestContext.CancellationToken))];

		for (int i = 0; i < 200; i++)
			localizer.LoadLanguage(i % 2 == 0 ? "pt" : "en");

		await Task.WhenAll(readers).ConfigureAwait(false);
	}

	[TestMethod]
	public void Indexer_BeforeALanguageIsLoaded_SaysThatNoLanguageIsLoaded()
	{
		var localizer = new Localizer(Source());
		List<LocalizationIssue> issues = Collect(localizer);

		Assert.AreEqual("Title", localizer["Editor.MainWindow.Title"]);

		LocalizationIssue issue = Assert.ContainsSingle(issues);

		Assert.AreEqual(LocalizationIssueKind.MissingKey, issue.Kind);
		Assert.Contains("No language is loaded", issue.Message);
	}

	[TestMethod]
	public void GetLoadedKeys_ARegionWhoseFilesExistOnlyForItsParent_HoldsNoKeysOfTheParent()
	{
		FakeLocalizationFileSource source = Source().With("pt", "Editor", """{ "MainWindow": { "Title": "Editor pt" } }""");
		Localizer localizer = LoadedLocalizer(source, languageTag: "pt-BR");

		Assert.AreEqual("Editor pt", localizer["Editor.MainWindow.Title"], "The parent still answers the lookup.");
		Assert.IsEmpty(localizer.GetLoadedKeys());
	}

	[TestMethod]
	public void GetLoadedKeys_ALanguageWithFilesOfItsOwn_HoldsTheirKeys()
	{
		FakeLocalizationFileSource source = Source().With("pt", "Editor", """{ "MainWindow": { "Title": "Editor pt" } }""");
		Localizer localizer = LoadedLocalizer(source, languageTag: "pt");

		_ = localizer["Editor.MainWindow.Title"];

		Assert.AreSequenceEqual(["Editor.MainWindow.Title"], [.. localizer.GetLoadedKeys()]);
	}

	private static List<LocalizationIssue> Collect(Localizer localizer)
	{
		var issues = new List<LocalizationIssue>();

		localizer.IssueReported += (object? _, IssueReportedEventArgs e) => issues.Add(e.Issue);

		return issues;
	}

	public required TestContext TestContext { get; set; }
}
