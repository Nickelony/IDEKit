using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the texts of the find bar: the English defaults, the labels a host assigns, and a change of the labels while the bar is shown.
/// </summary>
[STATestClass]
public sealed class FindBarCustomLabelsTests
{
	private static readonly FindBarLabels s_german = FindBarLabels.Default with
	{
		AutomationName = "Suchen und ersetzen",
		FindBoxName = "Suchen",
		FindBoxTooltip = "Suchen",
		MatchCaseName = "Gross-/Kleinschreibung",
		MatchCaseTooltip = "Gross-/Kleinschreibung beachten",
		ReplaceToggleName = "Ersetzen zeigen",
		ReplaceToggleTooltip = "Ersetzen zeigen",
		PreviousName = "Vorheriger Treffer",
		PreviousTooltip = "Vorheriger Treffer",
		ReplaceAllName = "Alle ersetzen",
		ReplaceAllTooltip = "Alle ersetzen",
		NoResults = "Keine Treffer",
		MatchPositionFormat = "{0} von {1}",
		ReplaceCaption = "Ersetzen",
		ReplaceAllCaption = "Alle",
		SelectionScopeCaption = "Ausw.",
	};

	[TestMethod]
	public void Labels_ByDefault_AreTheEnglishDefaultsAndTheTooltipsAppendTheirKeys()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			Assert.AreSame(FindBarLabels.Default, bar.Labels);
			Assert.AreEqual("Find and replace", NameOf(bar));

			Assert.AreEqual("Find", NameOf(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Find", TooltipOf(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Match case (Alt+C)", TooltipOf(PartOf(bar, FindBar.MatchCasePartName)));
			Assert.AreEqual("Show replace", TooltipOf(PartOf(bar, FindBar.ReplaceTogglePartName)));
			Assert.AreEqual("Previous match (Shift+Enter)", TooltipOf(PartOf(bar, FindBar.PreviousPartName)));
			Assert.AreEqual("Close (Esc)", TooltipOf(PartOf(bar, FindBar.ClosePartName)));
			Assert.AreEqual("Replace all (Ctrl+Alt+Enter)", TooltipOf(PartOf(bar, FindBar.ReplaceAllPartName)));

			Assert.AreEqual("Replace", ContentOf(PartOf(bar, FindBar.ReplacePartName)));
			Assert.AreEqual("All", ContentOf(PartOf(bar, FindBar.ReplaceAllPartName)));
			Assert.AreEqual("Sel", ContentOf(PartOf(bar, FindBar.SelectionScopePartName)));
		}
	}

	[TestMethod]
	public void Labels_AssignedBeforeTheBarIsShown_NameThePartsAndFillTheCaptionsOfTheTemplate()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo")) { Labels = s_german };

		using (TestHost.Realize(bar))
		{
			Assert.AreEqual("Suchen und ersetzen", NameOf(bar));
			Assert.AreEqual("Suchen", NameOf(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Gross-/Kleinschreibung", NameOf(PartOf(bar, FindBar.MatchCasePartName)));
			Assert.AreEqual("Gross-/Kleinschreibung beachten (Alt+C)", TooltipOf(PartOf(bar, FindBar.MatchCasePartName)));
			Assert.AreEqual("Vorheriger Treffer (Shift+Enter)", TooltipOf(PartOf(bar, FindBar.PreviousPartName)));
			Assert.AreEqual("Alle ersetzen (Ctrl+Alt+Enter)", TooltipOf(PartOf(bar, FindBar.ReplaceAllPartName)));

			// A text that the host left alone stays English.
			Assert.AreEqual("Match whole word", NameOf(PartOf(bar, FindBar.MatchWholeWordPartName)));

			Assert.AreEqual("Ersetzen", ContentOf(PartOf(bar, FindBar.ReplacePartName)));
			Assert.AreEqual("Alle", ContentOf(PartOf(bar, FindBar.ReplaceAllPartName)));
			Assert.AreEqual("Ausw.", ContentOf(PartOf(bar, FindBar.SelectionScopePartName)));
		}
	}

	[TestMethod]
	public void Labels_AssignedBeforeTheBarIsShown_WordTheMatchCounter()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo foo")) { Labels = s_german };

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("zzz");

			Assert.AreEqual("Keine Treffer", bar.SummaryText);
			Assert.AreEqual("Keine Treffer", bar.SummaryPart!.Text);

			bar.Query = new FindQuery("foo");
			bar.FindNext();

			Assert.AreEqual($"{bar.Controller.CurrentIndex + 1} von 2", bar.SummaryText);
		}
	}

	[TestMethod]
	public void Labels_WithKeyTextsAndATooltipFormat_WordTheKeyHintsAndTheCounterCharacters()
	{
		FindBarLabels labels = s_german with
		{
			TooltipWithKeyFormat = "{0} [{1}]",
			MatchCaseKeyText = "Alt+G",
			CloseKeyText = "Esc.",
			ReplaceAllKeyText = "Strg+Alt+Eingabe",
			NextKeyText = string.Empty,
			UnknownPosition = "-",
			MoreMatchesSuffix = " und mehr",
		};

		var bar = new FindBar(TestHost.CreateEditor("foo foo")) { Labels = labels };

		using (TestHost.Realize(bar))
		{
			Assert.AreEqual("Gross-/Kleinschreibung beachten [Alt+G]", TooltipOf(PartOf(bar, FindBar.MatchCasePartName)));
			Assert.AreEqual("Close [Esc.]", TooltipOf(PartOf(bar, FindBar.ClosePartName)));
			Assert.AreEqual("Alle ersetzen [Strg+Alt+Eingabe]", TooltipOf(PartOf(bar, FindBar.ReplaceAllPartName)));
			Assert.AreEqual("Next match", TooltipOf(PartOf(bar, FindBar.NextPartName)));

			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");
			bar.Controller.UpdateSelection(new TextRange(1, 1));

			Assert.AreEqual("- von 2", bar.SummaryText);
		}
	}

	[TestMethod]
	public void Labels_ChangedWhileTheBarIsShown_ApplyToThePartsTheCounterAndTheController()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo foo"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: true);
			bar.Query = new FindQuery("zzz");

			Assert.AreEqual("No results", bar.SummaryText);
			Assert.AreEqual("Find and replace", NameOf(bar));
			Assert.AreEqual("Replace", ContentOf(PartOf(bar, FindBar.ReplacePartName)));

			bar.Labels = s_german;

			Assert.AreEqual("Keine Treffer", bar.SummaryText);
			Assert.AreEqual("Keine Treffer", bar.SummaryPart!.Text);
			Assert.AreEqual("Suchen und ersetzen", NameOf(bar));
			Assert.AreEqual("Suchen", NameOf(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Gross-/Kleinschreibung beachten (Alt+C)", TooltipOf(PartOf(bar, FindBar.MatchCasePartName)));
			Assert.AreEqual("Ersetzen", ContentOf(PartOf(bar, FindBar.ReplacePartName)));
			Assert.AreSame(s_german, bar.Controller.Labels);

			bar.Labels = FindBarLabels.Default;

			Assert.AreEqual("No results", bar.SummaryText);
			Assert.AreEqual("Find and replace", NameOf(bar));
			Assert.AreEqual("Match case (Alt+C)", TooltipOf(PartOf(bar, FindBar.MatchCasePartName)));
			Assert.AreEqual("Replace", ContentOf(PartOf(bar, FindBar.ReplacePartName)));
		}
	}

	[TestMethod]
	public void Labels_ChangedWhileAReasonOfTheControllerIsShown_ChangeTheTooltipOfTheCounter()
	{
		var bar = new FindBar(TestHost.CreateEditor(new string('a', 40) + "b"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Controller.MatchTimeout = TimeSpan.FromMilliseconds(20);
			bar.Query = new FindQuery("(a+)+$", UseRegex: true);

			Assert.AreEqual("Too slow", bar.SummaryText);

			bar.Labels = FindBarLabels.Default with { TooSlow = "Zu langsam", SearchTimedOut = "Die Suche dauerte zu lange." };

			Assert.AreEqual("Zu langsam", bar.SummaryText);
			Assert.AreEqual("Die Suche dauerte zu lange.", bar.Controller.FailureMessage);
		}
	}

	[TestMethod]
	public void Labels_AssignedNull_IsRejected()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		Assert.ThrowsExactly<ArgumentException>(() => bar.Labels = null!);
	}

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		(Control)bar.Template.FindName(name, bar);
#endif

	private static string NameOf(Control element) =>
#if AVALONIA
		ControlAutomationPeer.CreatePeerForElement(element).GetName();
#else
		UIElementAutomationPeer.CreatePeerForElement(element).GetName();
#endif

	private static string? TooltipOf(Control part) =>
#if AVALONIA
		ToolTip.GetTip(part) as string;
#else
		part.ToolTip as string;
#endif

	private static string? ContentOf(Control part) => ((ContentControl)part).Content as string;
}
