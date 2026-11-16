namespace Nickelony.Toolkit.Localization.Tests;

/// <summary>
/// Covers the pseudo-language conversion and a localizer that runs on it, which proves the switch,
/// the fallback and the growth of text.
/// </summary>
[TestClass]
public sealed class PseudoLocalizerTests
{
	[TestMethod]
	public void Convert_AccentsTheLettersMarksBothEndsAndGrowsTheText()
	{
		string converted = PseudoLocalizer.Convert("Save the file");

		Assert.StartsWith("[", converted);
		Assert.EndsWith("]", converted);

		Assert.IsGreaterThan((int)("Save the file".Length * 1.3), converted.Length);
		Assert.AreNotEqual("Save the file", converted);
		Assert.DoesNotContain("Save", converted);
	}

	[TestMethod]
	public void Convert_PlaceholdersAndEscapedBraces_StayAsWritten()
	{
		string converted = PseudoLocalizer.Convert("Open {0} of {name:N1} {{x}}");

		Assert.Contains("{0}", converted);
		Assert.Contains("{name:N1}", converted);
		Assert.Contains("{{x}}", converted);
	}

	[TestMethod]
	public void Convert_AnEmptyString_StaysEmpty() => Assert.AreEqual(string.Empty, PseudoLocalizer.Convert(string.Empty));

	[TestMethod]
	public void Localizer_RunningOnThePseudoLanguage_SwitchesFallsBackAndStillFillsPlaceholders()
	{
		var english = new Dictionary<string, string>
		{
			["Title"] = "Save the file",
			["Count"] = "{0} files",
			["OnlyEnglish"] = "Fallback text",
		};

		var pseudo = new Dictionary<string, string>
		{
			["Title"] = PseudoLocalizer.Convert(english["Title"]),
			["Count"] = PseudoLocalizer.Convert(english["Count"]),
		};

		FakeLocalizationFileSource source = new FakeLocalizationFileSource()
			.With("en", "App", System.Text.Json.JsonSerializer.Serialize(english))
			.With("qps-ploc", "App", System.Text.Json.JsonSerializer.Serialize(pseudo));

		var localizer = new Localizer(source);
		var names = new List<string?>();

		((System.ComponentModel.INotifyPropertyChanged)localizer).PropertyChanged += (_, e) => names.Add(e.PropertyName);

		localizer.LoadLanguage("en");

		string plainTitle = localizer["App.Title"];

		localizer.LoadLanguage("qps-ploc");

		string pseudoTitle = localizer["App.Title"];

		Assert.AreEqual("Save the file", plainTitle);
		Assert.AreNotEqual(plainTitle, pseudoTitle);
		Assert.IsGreaterThan(plainTitle.Length, pseudoTitle.Length);
		Assert.AreEqual("Fallback text", localizer["App.OnlyEnglish"], "A string the pseudo-language lacks falls back to English.");
		Assert.Contains("12", localizer.Format("App.Count", 12), "The placeholder of the pseudo-string still fills.");
		Assert.AreEqual(2, names.Count(name => name == "Item[]"), "Each switch refreshes the bindings.");
	}
}
