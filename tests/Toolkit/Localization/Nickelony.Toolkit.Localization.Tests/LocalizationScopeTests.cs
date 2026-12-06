namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>Covers how a type scopes the keys of its strings, and the absolute marker.</summary>
[TestClass]
public sealed class LocalizationScopeTests
{
	private static readonly string[] ViewModelSuffix = ["ViewModel"];

	private static readonly string[] ViewSuffixes = ["View", "Window", "Page", "Dialog", "ViewModel"];

	[TestMethod]
	public void PrefixOf_AViewModel_DropsOnlyTheSuffix() =>
		Assert.AreEqual("Nickelony.StubSettings", LocalizationScope.PrefixOf(typeof(StubSettingsViewModel), ViewModelSuffix));

	[TestMethod]
	public void PrefixOf_AViewWithAWindowName_KeepsTheNameAsWritten() =>
		Assert.AreEqual("Nickelony.StubGeometryIOSettingsWindow", LocalizationScope.PrefixOf(typeof(StubGeometryIOSettingsWindow), ViewModelSuffix));

	[TestMethod]
	public void PrefixOf_SeveralSuffixes_DropsTheOneTheNameEndsWith() =>
		Assert.AreEqual("Nickelony.StubGeometryIOSettings", LocalizationScope.PrefixOf(typeof(StubGeometryIOSettingsWindow), ViewSuffixes));

	[TestMethod]
	public void PrefixOfTypeName_ANameThatEndsInTwoSuffixes_DropsBoth() =>
		Assert.AreEqual("Nickelony.Stub", LocalizationScope.PrefixOfTypeName("Nickelony.Views.StubDialogView", ["View", "Dialog"]));

	[TestMethod]
	public void PrefixOfTypeName_AViewModelOfAWindow_SharesTheScopeOfTheWindow() =>
		Assert.AreEqual(
			LocalizationScope.PrefixOfTypeName("Nickelony.Views.MainWindow", ViewSuffixes),
			LocalizationScope.PrefixOfTypeName("Nickelony.ViewModels.MainWindowViewModel", ViewSuffixes)
		);

	[TestMethod]
	public void PrefixOfTypeName_SuffixesThatWouldLeaveNothing_KeepTheLastOne() =>
		Assert.AreEqual("Nickelony.Window", LocalizationScope.PrefixOfTypeName("Nickelony.ViewModels.WindowViewModel", ViewSuffixes));

	[TestMethod]
	public void PrefixOfTypeName_ANameThatEndsInASecondSuffixOnly_DropsIt() =>
		Assert.AreEqual("Nickelony.Stub", LocalizationScope.PrefixOfTypeName("Nickelony.Views.StubPage", ViewSuffixes));

	[TestMethod]
	public void PrefixOf_AnEmptyList_KeepsTheName() =>
		Assert.AreEqual("Nickelony.StubSettingsViewModel", LocalizationScope.PrefixOf(typeof(StubSettingsViewModel), []));

	[TestMethod]
	public void PrefixOfTypeName_ANameThatIsOnlyTheSuffix_KeepsTheName() =>
		Assert.AreEqual("Nickelony.ViewModel", LocalizationScope.PrefixOfTypeName("Nickelony.Views.ViewModel", ViewModelSuffix));

	[TestMethod]
	public void PrefixOf_AGenericType_DropsTheArityAndTheSuffix() =>
		Assert.AreEqual("Nickelony.StubList", LocalizationScope.PrefixOf(typeof(StubListViewModel<int>), ViewModelSuffix));

	[TestMethod]
	public void PrefixOf_ANullSuffixList_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalizationScope.PrefixOf(typeof(StubSettingsViewModel), null!));

	[TestMethod]
	public void PrefixOfTypeName_ANullSuffixList_Throws() =>
		Assert.ThrowsExactly<ArgumentNullException>(() => LocalizationScope.PrefixOfTypeName("Nickelony.Views.StubPage", null!));

	[TestMethod]
	public void PrefixOfTypeName_ASpelledOutName_MatchesTheType()
	{
		Assert.AreEqual(
			LocalizationScope.PrefixOf(typeof(StubSettingsViewModel), ViewModelSuffix),
			LocalizationScope.PrefixOfTypeName("Nickelony.Toolkit.Localization.Tests.StubSettingsViewModel", ViewModelSuffix)
		);
	}

	[TestMethod]
	public void Compose_AnAbsoluteKey_DropsTheTildeAndAddsNoScope() =>
		Assert.AreEqual("Common.Close", LocalizationScope.Compose("Nickelony.StubSettings", "~Common.Close"));

	[TestMethod]
	public void Compose_ARelativeKey_AddsTheScope() =>
		Assert.AreEqual("Nickelony.StubSettings.Title", LocalizationScope.Compose("Nickelony.StubSettings", "Title"));

	[TestMethod]
	public void For_AViewModelType_LooksUpInTheScopeAndHonorsTheTilde()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With(
				"en",
				"Nickelony",
				"""{ "StubSettings": { "Title": "Settings", "Count": { "one": "{count} option", "other": "{count} options" } } }"""
			)
			.With("en", "Common", """{ "Close": "Close" }""");

		var localizer = new Localizer(source);

		localizer.LoadLanguage("en");

		ScopedLocalizer scoped = localizer.For<StubSettingsViewModel>();

		Assert.AreEqual("Nickelony.StubSettings", scoped.Prefix);
		Assert.AreEqual("Settings", scoped["Title"]);
		Assert.AreEqual("Close", scoped["~Common.Close"]);
		Assert.AreEqual("3 options", scoped.GetPlural("Count", 3));
		Assert.AreEqual("Nickelony.StubSettings.Title", localizer.KeyOf(typeof(StubSettingsViewModel), "Title"));
	}

	[TestMethod]
	public void For_AViewTypeUnderTheOptionOfSeveralSuffixes_ScopesTheStringsOfItsViewModel()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource().With(
			"en",
			"Nickelony",
			"""{ "StubGeometryIOSettings": { "Title": "Geometry" } }"""
		);

		var localizer = new Localizer(source, new LocalizerOptions { TypeNameSuffixes = ViewSuffixes });

		localizer.LoadLanguage("en");

		Assert.AreEqual("Geometry", localizer.For<StubGeometryIOSettingsWindow>()["Title"]);
		Assert.AreEqual("Nickelony.StubGeometryIOSettings.Title", localizer.KeyOf(typeof(StubGeometryIOSettingsWindow), "Title"));
	}

	[TestMethod]
	public void TypeNameSuffixes_ByDefault_IsViewModelOnly() =>
		Assert.AreSequenceEqual(["ViewModel"], LocalizerOptions.Default.TypeNameSuffixes);

	[TestMethod]
	public void For_TwoScopesOfOneLocalizer_DoNotChangeEachOther()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource().With(
			"en",
			"Nickelony",
			"""{ "StubSettings": { "Title": "Settings" }, "StubGeometryIOSettingsWindow": { "Title": "Geometry" } }"""
		);

		var localizer = new Localizer(source);

		localizer.LoadLanguage("en");

		ScopedLocalizer first = localizer.For<StubSettingsViewModel>();
		ScopedLocalizer second = localizer.For<StubGeometryIOSettingsWindow>();

		Assert.AreEqual("Settings", first["Title"]);
		Assert.AreEqual("Geometry", second["Title"]);
		Assert.AreEqual("Settings", first["Title"]);
	}
}

internal sealed class StubSettingsViewModel;

internal sealed class StubGeometryIOSettingsWindow;

internal sealed class StubListViewModel<T>;
