namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Covers the comparison of the keys in use with the keys of the files, and the scan of XAML for the keys it uses.
/// </summary>
[TestClass]
public sealed class LocalizationKeyCheckTests
{
	private static Localizer Load()
	{
		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With(
				"en",
				"TombEditor",
				"""{ "MainWindow": { "Title": "Editor", "Unused": "Nothing uses me" }, "Items": { "one": "x", "other": "y" } }"""
			)
			.With("en", "Common", """{ "Close": "Close" }""");

		var localizer = new Localizer(source, new LocalizerOptions { PreloadedFiles = ["TombEditor", "Common"] });

		localizer.LoadLanguage("en");

		return localizer;
	}

	[TestMethod]
	public void Check_AKeyThatDoesNotResolve_IsReportedAsUnresolved()
	{
		KeyCheckReport report = LocalizationKeyCheck.Check(
			Load(),
			["TombEditor.MainWindow.Title", "~Generic.Browse", "Common.Close", "TombEditor.MainWindow.Nope"]
		);

		Assert.IsFalse(report.IsComplete);
		Assert.AreSequenceEqual(["Generic.Browse", "TombEditor.MainWindow.Nope"], report.Unresolved);
	}

	[TestMethod]
	public void Check_EveryKeyResolves_IsComplete()
	{
		KeyCheckReport report = LocalizationKeyCheck.Check(Load(), ["TombEditor.MainWindow.Title", "Common.Close", "TombEditor.Items"]);
		Assert.IsTrue(report.IsComplete, "A plural key resolves through its other form.");
	}

	[TestMethod]
	public void Check_ListsTheKeysOfTheFilesThatNothingUses()
	{
		KeyCheckReport report = LocalizationKeyCheck.Check(Load(), ["TombEditor.MainWindow.Title", "Common.Close", "TombEditor.Items"]);
		Assert.AreSequenceEqual(["TombEditor.MainWindow.Unused"], report.Unused);
	}

	[TestMethod]
	public void Check_NoLanguageLoaded_Throws()
	{
		var localizer = new Localizer(new FakeLocalizationFileSource());
		Assert.ThrowsExactly<InvalidOperationException>(() => LocalizationKeyCheck.Check(localizer, ["A.B"]));
	}

	[TestMethod]
	public void FindKeysInXaml_ScopesRelativeKeysByTheClassOfTheFileAndKeepsAbsoluteKeys()
	{
		const string xaml = """
			<Window x:Class="TombEditor.Views.MainWindow" xmlns:loc="clr-namespace:Nickelony.Toolkit.Localization.Wpf">
				<TextBlock Text="{loc:Localize Title}" />
				<Button Content="{loc:Localize ~Common.Close}" ToolTip="{Localize Key=Hint}" />
				<TextBlock Text="{Binding Name}" />
			</Window>
			""";

		Assert.AreSequenceEqual(
			["TombEditor.MainWindow.Title", "Common.Close", "TombEditor.MainWindow.Hint"],
			LocalizationKeyCheck.FindKeysInXaml(xaml)
		);
	}

	[TestMethod]
	public void FindKeysInXaml_TheOptionsOfTheLocalizer_ScopeTheKeysWithItsSuffixes()
	{
		const string xaml = "<Window x:Class=\"TombEditor.Views.MainWindow\"><TextBlock Text=\"{loc:Localize Title}\" /></Window>";
		var options = new LocalizerOptions { TypeNameSuffixes = ["Window", "ViewModel"] };

		Assert.AreSequenceEqual(["TombEditor.Main.Title"], LocalizationKeyCheck.FindKeysInXaml(xaml, options));
		Assert.AreSequenceEqual(["TombEditor.MainWindow.Title"], LocalizationKeyCheck.FindKeysInXaml(xaml));
	}

	[TestMethod]
	public void FindKeysInXaml_NullOptions_ScopeTheKeysAsTheDefaultOptionsDo()
	{
		const string xaml = "<Window x:Class=\"TombEditor.MainWindowViewModel\"><TextBlock Text=\"{loc:Localize Title}\" /></Window>";

		Assert.AreSequenceEqual(["TombEditor.MainWindow.Title"], LocalizationKeyCheck.FindKeysInXaml(xaml, options: null));
		Assert.AreSequenceEqual(LocalizationKeyCheck.FindKeysInXaml(xaml, LocalizerOptions.Default), LocalizationKeyCheck.FindKeysInXaml(xaml));
	}

	[TestMethod]
	public void FindKeysInXaml_AFileWithoutAClass_ContributesOnlyAbsoluteKeys()
	{
		const string xaml =
			"<ResourceDictionary><TextBlock Text=\"{loc:Localize Title}\" /><TextBlock Text=\"{loc:Localize ~Common.Close}\" /></ResourceDictionary>";

		Assert.AreSequenceEqual(["Common.Close"], LocalizationKeyCheck.FindKeysInXaml(xaml));
	}

	[TestMethod]
	public void Check_ThroughXaml_FindsTheKeyAScreenCannotResolve()
	{
		const string xaml = "<Window x:Class=\"TombEditor.MainWindow\"><TextBlock Text=\"{loc:Localize Titel}\" /></Window>";

		KeyCheckReport report = LocalizationKeyCheck.Check(Load(), LocalizationKeyCheck.FindKeysInXaml(xaml));

		Assert.AreSequenceEqual(["TombEditor.MainWindow.Titel"], report.Unresolved);
	}
}
