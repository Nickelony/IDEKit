namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>Covers the folder source: the language folder match, the file read and the missing cases.</summary>
[TestClass]
public sealed class FolderLocalizationFileSourceTests
{
	[TestMethod]
	public void ReadFile_ALanguageFolderInAnotherCase_IsFoundAndItsFileIsRead()
	{
		using var folder = new TemporaryDirectory("localization-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "EN"));
		File.WriteAllText(Path.Combine(folder.Path, "EN", "App.json"), """{ "Title": "Hello" }""");

		var source = new FolderLocalizationFileSource(folder.Path);

		Assert.IsTrue(source.HasLanguage("en"));
		Assert.AreEqual("""{ "Title": "Hello" }""", source.ReadFile("en", "App"));
	}

	[TestMethod]
	public void ReadFile_AMissingFileOrLanguage_ReturnsNullAndHasLanguageIsFalse()
	{
		using var folder = new TemporaryDirectory("localization-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "en"));

		var source = new FolderLocalizationFileSource(folder.Path);

		Assert.IsNull(source.ReadFile("en", "Missing"));
		Assert.IsNull(source.ReadFile("de", "App"));
		Assert.IsFalse(source.HasLanguage("de"));
	}

	[TestMethod]
	public void HasLanguage_AMissingRootFolder_IsFalse() =>
		Assert.IsFalse(new FolderLocalizationFileSource(Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"))).HasLanguage("en"));

	[TestMethod]
	public void Localizer_OverAFolder_ResolvesAndFallsBack()
	{
		using var folder = new TemporaryDirectory("localization-");

		Directory.CreateDirectory(Path.Combine(folder.Path, "EN"));
		Directory.CreateDirectory(Path.Combine(folder.Path, "pl"));

		File.WriteAllText(Path.Combine(folder.Path, "EN", "App.json"), """{ "Title": "Hello", "Only": "English" }""", System.Text.Encoding.UTF8);
		File.WriteAllText(Path.Combine(folder.Path, "pl", "App.json"), """{ "Title": "Witaj" }""", System.Text.Encoding.UTF8);

		var localizer = new Localizer(new FolderLocalizationFileSource(folder.Path));

		Assert.IsTrue(localizer.LoadLanguage("pl"));
		Assert.AreEqual("Witaj", localizer["App.Title"]);
		Assert.AreEqual("English", localizer["App.Only"]);
	}
}
