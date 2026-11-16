using System.Linq;
using System.Text.RegularExpressions;
using Nickelony.Testing;

namespace Nickelony.Repository.Tests;

/// <summary>
/// Pins what each banned-phrase pattern catches and what it lets through, so a narrowed pattern keeps its honest cases.
/// </summary>
[TestClass]
[TestCategory(TestCategories.Repository)]
public sealed class DocumentationPatternTests
{
	[TestMethod]
	[DataRow("This type was previously public.")]
	[DataRow("The option previously took a string.")]
	public void PreviouslyBansHistory(string text) => AssertBanned("previously", text);

	[TestMethod]
	[DataRow("The tab that was previously focused keeps its place.")]
	[DataRow("Restores the previously selected item.")]
	public void PreviouslyAllowsAParticipleThatNamesRuntimeState(string text) => AssertAllowed("previously", text);

	[TestMethod]
	[DataRow("The option is no longer supported.")]
	[DataRow("The call is no longer needed.")]
	[DataRow("The member is no longer used by the editor.")]
	[DataRow("The file no longer exists in this release.")]
	public void NoLongerBansTheEndOfSupport(string text) => AssertBanned("no longer", text);

	[TestMethod]
	[DataRow("A document that is no longer open keeps its history.")]
	[DataRow("Stops when the server is no longer running.")]
	public void NoLongerAllowsRuntimeState(string text) => AssertAllowed("no longer", text);

	[TestMethod]
	[DataRow("The type was renamed.")]
	[DataRow("The method `Open` was renamed to `Show`.")]
	[DataRow("The properties have been renamed.")]
	public void WasRenamedBansTheHistoryOfACodeElement(string text) => AssertBanned("was renamed", text);

	[TestMethod]
	[DataRow("The tab was renamed by the user.")]
	[DataRow("Reloads the file when it was renamed on disk.")]
	[DataRow("A document that was renamed keeps its undo history.")]
	public void WasRenamedAllowsARunTimeRename(string text) => AssertAllowed("was renamed", text);

	[TestMethod]
	[DataRow("all three packages")]
	[DataRow("All four providers read it.")]
	public void AllCountBansACensusOfAGrowingFamily(string text) => AssertBanned("all of a family", text);

	[TestMethod]
	[DataRow("A reader that handles all three values of the enum.")]
	[DataRow("Checks all three.")]
	public void AllCountAllowsAFixedSet(string text) => AssertAllowed("all of a family", text);

	[TestMethod]
	[DataRow("The three packages share the guard.")]
	[DataRow("The two products agree.")]
	[DataRow("The five tiers form a stack.")]
	public void TheCountedFamilyBansACensus(string text) => AssertBanned("a set census", text);

	[TestMethod]
	[DataRow("The two keys of a pair.")]
	[DataRow("The three options of the mode.")]
	[DataRow("The two states of a toggle.")]
	public void TheCountedFamilyAllowsASetThatATypeFixes(string text) => AssertAllowed("a set census", text);

	[TestMethod]
	public void BindingCountsAreBannedAndAnHonestPhrasePasses()
	{
		AssertBanned("both of a family", "both bindings");
		AssertBanned("all of a family", "all two bindings");
		AssertBanned("a set census", "the two bindings");

		AssertPasses("each binding");
		AssertPasses("both keys");
	}

	[TestMethod]
	public void EngineCountsAreBannedAndAnHonestPhrasePasses()
	{
		AssertBanned("both of a family", "both engines");
		AssertBanned("all of a family", "all two engines");
		AssertBanned("a set census", "the two engines");

		AssertPasses("each engine");
		AssertPasses("both keys");
	}

	[TestMethod]
	public void AdapterCountsAreBannedAndAnHonestPhrasePasses()
	{
		AssertBanned("both of a family", "both adapters");
		AssertBanned("all of a family", "all two adapters");
		AssertBanned("a set census", "the two adapters");

		AssertPasses("each adapter");
		AssertPasses("both keys");
	}

	[TestMethod]
	public void HeadCountsAreBannedAndAnHonestPhrasePasses()
	{
		AssertBanned("both of a family", "both heads");
		AssertBanned("all of a family", "all two heads");
		AssertBanned("a set census", "the two heads");

		AssertPasses("each sample head");
		AssertPasses("both keys");
	}

	[TestMethod]
	public void HalfCountsAreBannedAndAnHonestPhrasePasses()
	{
		AssertBanned("both of a family", "both engine halves");
		AssertBanned("all of a family", "all two engine halves");
		AssertBanned("a set census", "the two engine halves");

		AssertPasses("each engine half");
		AssertPasses("the two halves of a surrogate pair");
		AssertPasses("both keys");
	}

	[TestMethod]
	public void FamilyCountsAreBannedAndAnHonestPhrasePasses()
	{
		AssertBanned("both of a family", "both families");
		AssertBanned("all of a family", "all two families");
		AssertBanned("a set census", "the two families");

		AssertPasses("each family");
		AssertPasses("both keys");
	}

	[TestMethod]
	[DataRow("It just returns the list.")]
	[DataRow("Just call Open.")]
	[DataRow("The value is just a string.")]
	public void JustBansFiller(string text) => AssertBanned("just", text);

	[TestMethod]
	[DataRow("Raised just before the first await.")]
	[DataRow("Cleared just after the callback returns.")]
	[DataRow("Runs just once.")]
	[DataRow("Waits just as long as the request.")]
	[DataRow("Holds just enough text to measure.")]
	[DataRow("The result is not just the first match.")]
	public void JustAllowsATimingAMeasureAndAContrast(string text) => AssertAllowed("just", text);

	[TestMethod]
	[DataRow("The host is able to cancel the call.")]
	[DataRow("Two hosts are able to share it.")]
	public void IsAbleToBansTheLongFormOfCan(string text) => AssertBanned("is able to", text);

	[TestMethod]
	public void AsWellAsPassesTheScan()
	{
		Regex[] patterns = [.. BannedPhrases.Page().Concat(BannedPhrases.Comment()).Select(phrase => phrase.Pattern)];
		Assert.IsFalse(patterns.Any(pattern => pattern.IsMatch("It reads A and B, as well as C.")));
	}

	[TestMethod]
	[DataRow("every rule")]
	[DataRow("Applies all rules of the guide.")]
	[DataRow("Read the following rules first.")]
	public void ACensusOfTheRulesIsBannedOnAPageButNotInAComment(string text)
	{
		Assert.IsTrue(BannedPhrases.Page().Any(phrase => phrase.Pattern.IsMatch(text)));
		Assert.IsFalse(BannedPhrases.Comment().Any(phrase => phrase.Pattern.IsMatch(text)));
	}

	[TestMethod]
	public void SecondPersonIsBannedInAComment()
	{
		Assert.IsTrue(BannedPhrases.Comment().Any(phrase => phrase.Name == "second person" && phrase.Pattern.IsMatch("Pass your callback here.")));
		Assert.IsFalse(BannedPhrases.Page().Any(phrase => phrase.Pattern.IsMatch("Pass your callback here.")));
	}

	[TestMethod]
	[DataRow("Shows what a person typed.")]
	[DataRow("The Person at the keyboard.")]
	public void TheTermGuardCatchesAPerson(string text) => Assert.IsTrue(BannedPhrases.Terms().Any(term => term.Pattern.IsMatch(text)));

	[TestMethod]
	[DataRow("Shows what the user typed.")]
	[DataRow("Opens a personal folder.")]
	[DataRow("The persons array of the sample.")]
	public void TheTermGuardLetsTheUserAndNearWordsThrough(string text) =>
		Assert.IsFalse(BannedPhrases.Terms().Any(term => term.Pattern.IsMatch(text)));

	[TestMethod]
	public void TheFencedBlocksOfAPageAreLeftOutOfTheScanOfThePhrases()
	{
		string[] lines = ["A line of prose.", "```csharp", "// Before: just call it", "```", "Another line of prose."];

		(string Text, int Line)[] scanned = [.. DocumentationModel.LinesOutsideFences(lines)];

		Assert.AreEqual(2, scanned.Length);
		Assert.AreEqual(1, scanned[0].Line);
		Assert.AreEqual(5, scanned[1].Line);
	}

	[TestMethod]
	public void TheStyleGuideIsTheOnlyPageWhoseFencesAreLeftOut()
	{
		Assert.IsTrue(DocumentationModel.IsFenceExempt("docs/DocStyleGuide.md"));
		Assert.IsFalse(DocumentationModel.IsFenceExempt("docs/TextGuide.md"));
	}

	[TestMethod]
	[DataRow("> [!WARNING]")]
	[DataRow("> [!note]")]
	[DataRow("  >  [!IMPORTANT]")]
	public void ACalloutLineOfAReadmeIsFound(string line) =>
		Assert.HasCount(1, PackageReadmeGuardTests.CalloutViolations("Nickelony.Toolkit.Sample", ["Text.", line]));

	[TestMethod]
	[DataRow("> A quotation that opens with a bracket [!] later.")]
	[DataRow("A sentence about [!WARNING] in prose.")]
	[DataRow("> [A link](https://example.com)")]
	public void AQuotationAndAnInlineMarkerAreNotCallouts(string line) =>
		Assert.IsEmpty(PackageReadmeGuardTests.CalloutViolations("Nickelony.Toolkit.Sample", [line]));

	[TestMethod]
	public void ATableRowWithAnExtraOrAMissingCellIsFound()
	{
		string[] lines = ["| A | B |", "|---|---|", "| 1 | 2 |", "| 1 | 2 | 3 |", "| 1 |"];
		Assert.HasCount(2, PackageReadmeGuardTests.TableViolations("README.md", lines));
	}

	[TestMethod]
	public void AnEscapedPipeAndAnAlignedDelimiterAreNotCellBreaks()
	{
		string[] lines = ["| A | B |", "| :--- | ---: |", "| a \\| b | 2 |", "", "text | with | pipes"];

		Assert.IsEmpty(PackageReadmeGuardTests.TableViolations("README.md", lines));
		Assert.AreEqual(1, PackageReadmeGuardTests.TableCount(lines));
	}

	[TestMethod]
	public void ATableWithNoOuterPipesIsRead()
	{
		string[] lines = ["A | B", "--- | ---", "1 | 2", "1 | 2 | 3"];

		Assert.AreEqual(1, PackageReadmeGuardTests.TableCount(lines));
		Assert.HasCount(1, PackageReadmeGuardTests.TableViolations("README.md", lines));
	}

	[TestMethod]
	public void ADelimiterRowWithAnotherCellCountThanItsHeaderIsFound()
	{
		string[] lines = ["| A | B |", "| --- |", "| 1 | 2 |"];

		Assert.AreEqual(1, PackageReadmeGuardTests.TableCount(lines));
		Assert.HasCount(1, PackageReadmeGuardTests.TableViolations("README.md", lines));
	}

	[TestMethod]
	public void ARuleBelowALineWithAPipeButNoDelimiterPipeIsNoTable()
	{
		string[] lines = ["a | b", "---"];
		Assert.AreEqual(0, PackageReadmeGuardTests.TableCount(lines));
	}

	[TestMethod]
	public void ATableInsideAFenceIsNotRead()
	{
		string[] lines = ["```", "| A | B |", "|---|---|", "| 1 | 2 | 3 |", "```"];

		Assert.IsEmpty(PackageReadmeGuardTests.TableViolations("README.md", lines));
		Assert.AreEqual(0, PackageReadmeGuardTests.TableCount(lines));
	}

	private static void AssertBanned(string name, string text) =>
		Assert.IsTrue(BannedPhrases.Named(name).IsMatch(text), $"The pattern '{name}' should ban \"{text}\".");

	private static void AssertAllowed(string name, string text) =>
		Assert.IsFalse(BannedPhrases.Named(name).IsMatch(text), $"The pattern '{name}' should allow \"{text}\".");

	private static void AssertPasses(string text) =>
		Assert.IsFalse(BannedPhrases.Page().Any(phrase => phrase.Pattern.IsMatch(text)), $"No banned phrase should match \"{text}\".");
}
