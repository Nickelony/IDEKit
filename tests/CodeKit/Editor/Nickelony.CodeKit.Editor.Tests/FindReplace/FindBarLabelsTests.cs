using System.Globalization;
using Nickelony.CodeKit.Editor.FindReplace;

namespace Nickelony.CodeKit.Editor.Tests;

[TestClass]
public sealed class FindBarLabelsTests
{
	[TestMethod]
	public void Default_HoldsTheEnglishTextsOfTheFindBar()
	{
		FindBarLabels labels = FindBarLabels.Default;

		(string Expected, string Actual)[] texts =
		[
			("Find and replace", labels.AutomationName),
			("Find", labels.FindBoxName),
			("Find", labels.FindBoxTooltip),
			("Replace with", labels.ReplaceBoxName),
			("Replace", labels.ReplaceBoxTooltip),
			("Match case", labels.MatchCaseName),
			("Match case", labels.MatchCaseTooltip),
			("Match whole word", labels.MatchWholeWordName),
			("Match whole word", labels.MatchWholeWordTooltip),
			("Use regular expression", labels.UseRegexName),
			("Use regular expression", labels.UseRegexTooltip),
			("Preserve case", labels.PreserveCaseName),
			("Preserve case", labels.PreserveCaseTooltip),
			("Find in selection", labels.SelectionScopeName),
			("Find in selection", labels.SelectionScopeTooltip),
			("Show replace", labels.ReplaceToggleName),
			("Show replace", labels.ReplaceToggleTooltip),
			("Previous match", labels.PreviousName),
			("Previous match", labels.PreviousTooltip),
			("Next match", labels.NextName),
			("Next match", labels.NextTooltip),
			("Close", labels.CloseName),
			("Close", labels.CloseTooltip),
			("Replace", labels.ReplaceName),
			("Replace", labels.ReplaceTooltip),
			("Replace all", labels.ReplaceAllName),
			("Replace all", labels.ReplaceAllTooltip),
			("Searching...", labels.Searching),
			("Too slow", labels.TooSlow),
			("Too large", labels.TooLarge),
			("Invalid pattern", labels.InvalidPattern),
			("No results", labels.NoResults),
			("{0} of {1}", labels.MatchPositionFormat),
			("The search took too long. Use a simpler pattern.", labels.SearchTimedOut),
			("Replace All would make the text longer than {0:N0} characters, so nothing was replaced.", labels.ReplaceTooLargeFormat),
			("Replace", labels.ReplaceCaption),
			("All", labels.ReplaceAllCaption),
			("Sel", labels.SelectionScopeCaption),
			("{0} ({1})", labels.TooltipWithKeyFormat),
			("Alt+C", labels.MatchCaseKeyText),
			("Alt+W", labels.MatchWholeWordKeyText),
			("Alt+R", labels.UseRegexKeyText),
			("Alt+P", labels.PreserveCaseKeyText),
			("Alt+L", labels.SelectionScopeKeyText),
			("Shift+Enter", labels.PreviousKeyText),
			("Enter", labels.NextKeyText),
			("Esc", labels.CloseKeyText),
			("Enter", labels.ReplaceKeyText),
			("Ctrl+Alt+Enter", labels.ReplaceAllKeyText),
			("?", labels.UnknownPosition),
			("+", labels.MoreMatchesSuffix),
		];

		foreach ((string expected, string actual) in texts)
			Assert.AreEqual(expected, actual);
	}

	[TestMethod]
	public void With_ReplacesOnlyTheTextsItNames()
	{
		FindBarLabels labels = FindBarLabels.Default with { NoResults = "Keine Treffer" };

		Assert.AreEqual("Keine Treffer", labels.NoResults);
		Assert.AreEqual(FindBarLabels.Default.TooSlow, labels.TooSlow);
		Assert.AreEqual("No results", FindBarLabels.Default.NoResults);
	}

	[TestMethod]
	public void Texts_AssignedNull_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { AutomationName = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { MatchCaseTooltip = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { NoResults = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { MatchPositionFormat = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { ReplaceTooLargeFormat = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { TooltipWithKeyFormat = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { CloseKeyText = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => FindBarLabels.Default with { MoreMatchesSuffix = null! });
	}

	[TestMethod]
	public void Formats_ThatAreNoCompositeFormat_AreRejected()
	{
		Assert.ThrowsExactly<ArgumentException>(() => FindBarLabels.Default with { MatchPositionFormat = "{0} of {2}" });
		Assert.ThrowsExactly<ArgumentException>(() => FindBarLabels.Default with { MatchPositionFormat = "{0" });
		Assert.ThrowsExactly<ArgumentException>(() => FindBarLabels.Default with { ReplaceTooLargeFormat = "{x}" });
		Assert.ThrowsExactly<ArgumentException>(() => FindBarLabels.Default with { ReplaceTooLargeFormat = "Zu gross: {1}" });
		Assert.ThrowsExactly<ArgumentException>(() => FindBarLabels.Default with { TooltipWithKeyFormat = "{0} ({2})" });

		FindBarLabels labels = FindBarLabels.Default with { MatchPositionFormat = "{1} / {0}" };

		Assert.AreEqual("7 / 3", string.Format(CultureInfo.InvariantCulture, labels.MatchPositionFormat, 3, 7));
	}

	[TestMethod]
	public void FailureMessage_InTheWordsOfTheLabels_FollowsTheLabelsOfTheController()
	{
		var controller = new FindController { Text = new string('a', 40) + "b", MatchTimeout = TimeSpan.FromMilliseconds(20) };

		controller.Query = new FindQuery("(a+)+$", UseRegex: true);

		Assert.AreEqual(FindFailureKind.TimedOut, controller.FailureKind);
		Assert.AreEqual(FindBarLabels.Default.SearchTimedOut, controller.FailureMessage);

		controller.Labels = FindBarLabels.Default with { SearchTimedOut = "Suche zu langsam" };

		Assert.AreEqual("Suche zu langsam", controller.FailureMessage);
	}

	[TestMethod]
	public void FailureMessage_OfARefusedReplaceAll_FormatsTheBoundIntoTheTextOfTheLabels()
	{
		var controller = new FindController { Text = new string('a', 50_000) };

		controller.Query = new FindQuery("a");

		Assert.IsEmpty(controller.GetReplaceAllEdits(new string('b', 2_100)));
		Assert.AreEqual(FindFailureKind.ResultTooLarge, controller.FailureKind);

		string bound = FindController.MaxReplaceResultLength.ToString("N0", CultureInfo.CurrentCulture);

		Assert.AreEqual($"Replace All would make the text longer than {bound} characters, so nothing was replaced.", controller.FailureMessage);

		controller.Labels = FindBarLabels.Default with { ReplaceTooLargeFormat = "Zu lang: {0:N0}" };

		Assert.AreEqual($"Zu lang: {bound}", controller.FailureMessage);
	}

	[TestMethod]
	public void FailureMessage_OfAnInvalidPattern_IsTheMessageOfTheParserWhateverTheLabels()
	{
		var controller = new FindController { Text = "abc", Labels = FindBarLabels.Default with { SearchTimedOut = "x" } };

		controller.Query = new FindQuery("(", UseRegex: true);

		Assert.AreEqual(FindFailureKind.InvalidPattern, controller.FailureKind);
		Assert.IsFalse(string.IsNullOrEmpty(controller.FailureMessage));
		Assert.AreNotEqual("x", controller.FailureMessage);
	}

	[TestMethod]
	public void Labels_AssignedNull_IsRejected() => Assert.ThrowsExactly<ArgumentNullException>(() => new FindController().Labels = null!);
}
