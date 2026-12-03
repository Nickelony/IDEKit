using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers what the find bar shows like the find widget of Visual Studio: the placeholders of its boxes, the counter and its colors,
/// the controls that are disabled while they have nothing to act on, the tooltips with their keys, the chevron and the order of the focus.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindBarWidgetParityTests
{
	// The order of the focus in the find widget when the replace row is shown, by the name of the part.
	private static readonly string[] s_focusOrder =
	[
		FindBar.FindInputPartName,
		FindBar.NextPartName,
		FindBar.ClosePartName,
		FindBar.ReplaceInputPartName,
		FindBar.ReplacePartName,
		FindBar.ReplaceAllPartName,
		FindBar.MatchCasePartName,
		FindBar.MatchWholeWordPartName,
		FindBar.UseRegexPartName,
		FindBar.PreserveCasePartName,
		FindBar.ScopePartName,
		FindBar.ReplaceTogglePartName,
	];

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		(Control)bar.Template.FindName(name, bar);
#endif

	private static string? TooltipOf(Control part) =>
#if AVALONIA
		ToolTip.GetTip(part) as string;
#else
		part.ToolTip as string;
#endif

	private static void Settle(HostWindow window)
	{
		for (int round = 0; round < 6; round++)
		{
#if AVALONIA
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
			TestHost.PumpDispatcher(window.Dispatcher, DispatcherPriority.Background);
#endif
		}
	}

	// A bar over an editor of three matches of foo, shown in an active window.
	private static (FindBar Bar, TextEditor Editor, HostWindow Window) Show(bool showReplace)
	{
		TextEditor editor = TestHost.CreateEditor("foo foo foo\nbar");
		var bar = new FindBar(editor);
		HostWindow window = TestHost.ShowInHostWindow(bar);

		TestWindowActivation.Activate(window);

		bar.Open(showReplace);
		Settle(window);

		return (bar, editor, window);
	}

	private static string? FocusedPartName(FindBar bar) => s_focusOrder.FirstOrDefault(name => PartOf(bar, name).IsKeyboardFocusWithin);

	private static List<string?> TabThrough(FindBar bar, bool backwards, int steps)
	{
		List<string?> visited = [];

		for (int step = 0; step < steps; step++)
		{
			if (!bar.MoveFocus(backwards))
				break;

			visited.Add(FocusedPartName(bar));
		}

		return visited;
	}

	[TestMethod]
	public void Placeholders_OfTheBoxes_AreFindAndReplaceAndFollowTheLabels()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
#if AVALONIA
			Assert.AreEqual("Find", ((TextBox)PartOf(bar, FindBar.FindInputPartName)).Watermark);
			Assert.AreEqual("Replace", ((TextBox)PartOf(bar, FindBar.ReplaceInputPartName)).Watermark);
#else
			Assert.AreEqual("Find", FindBar.GetPlaceholder(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Replace", FindBar.GetPlaceholder(PartOf(bar, FindBar.ReplaceInputPartName)));
#endif

			bar.Labels = FindBarLabels.Default with { FindBoxPlaceholder = "Suchen", ReplaceBoxPlaceholder = "Ersetzen" };

#if AVALONIA
			Assert.AreEqual("Suchen", ((TextBox)PartOf(bar, FindBar.FindInputPartName)).Watermark);
			Assert.AreEqual("Ersetzen", ((TextBox)PartOf(bar, FindBar.ReplaceInputPartName)).Watermark);
#else
			Assert.AreEqual("Suchen", FindBar.GetPlaceholder(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Ersetzen", FindBar.GetPlaceholder(PartOf(bar, FindBar.ReplaceInputPartName)));
#endif
		}
	}

	[TestMethod]
	public void Placeholder_OfAnEmptyBox_ShowsOnlyWhileTheBoxIsEmpty()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			bar.Query = new FindQuery(string.Empty);
			Settle(window);

			Assert.IsTrue(IsPlaceholderShown(bar), "An empty query box shows its placeholder.");
			Assert.AreEqual("Find", PlaceholderTextOf(bar), "The placeholder reads the label of the box.");

			bar.Query = new FindQuery("foo");
			Settle(window);

			Assert.IsFalse(IsPlaceholderShown(bar), "A box with a query shows none.");
		}
	}

	private static string? PlaceholderTextOf(FindBar bar)
	{
#if AVALONIA
		return PartOf(bar, FindBar.FindInputPartName).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Placeholder").Text;
#else
		return ((TextBlock)bar.Template.FindName("FindPlaceholder", bar)).Text;
#endif
	}

	// The placeholder of the query box: a part of the template of the box on Avalonia, and a text over the box in the template of the bar on WPF.
	private static bool IsPlaceholderShown(FindBar bar)
	{
#if AVALONIA
		return PartOf(bar, FindBar.FindInputPartName).GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Placeholder").IsVisible;
#else
		return ((FrameworkElement)bar.Template.FindName("FindPlaceholder", bar)).Visibility == Visibility.Visible;
#endif
	}

	[TestMethod]
	public void Counter_ReadsNoResultsForAnEmptyQuery_WithoutTheProblemColor()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			Assert.AreEqual("No results", bar.SummaryText);
			Assert.IsFalse(bar.HasProblem, "An empty query has no result, and that is no problem.");
		}
	}

	[TestMethod]
	public void Counter_ReadsNoResultsInTheProblemColorForAQueryThatFindsNothing()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			bar.Query = new FindQuery("zzz");

			Assert.AreEqual("No results", bar.SummaryText);
			Assert.IsTrue(bar.HasProblem);
		}
	}

	[TestMethod]
	public void Counter_ReadsThePositionOfTheCurrentMatchOutOfTheTotal()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			bar.Query = new FindQuery("foo");

			Assert.AreEqual("1 of 3", bar.SummaryText);
			Assert.IsFalse(bar.HasProblem);

			bar.FindNext();

			Assert.AreEqual("2 of 3", bar.SummaryText);
		}
	}

	[TestMethod]
	public void Counter_ReadsAQuestionMarkWhileNoMatchIsCurrent()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			bar.Controller.HandleSelectionChanged(new TextRange(1, 1));

			Assert.AreEqual("? of 3", bar.SummaryText);
		}
	}

	[TestMethod]
	public void Counter_HasTheMinimumWidthOfTheCounterOfTheFindWidget()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
			Assert.AreEqual(69.0, bar.SummaryPart!.MinWidth);
	}

	[TestMethod]
	public void Steps_AreDisabledWhileNoMatchExists_AndEnabledWhenOneDoes()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			Assert.IsFalse(PartOf(bar, FindBar.NextPartName).IsEnabled, "An empty query has no match.");

			bar.Query = new FindQuery("zzz");

			Assert.IsFalse(PartOf(bar, FindBar.NextPartName).IsEnabled, "A query that finds nothing has no match.");

			bar.Query = new FindQuery("foo");

			Assert.IsTrue(PartOf(bar, FindBar.NextPartName).IsEnabled);

			// The arrow of the split button opens the menu of the finds, so it is there with or without a match while the bar is open.
			Assert.IsTrue(PartOf(bar, FindBar.NextMenuPartName).IsEnabled);

			bar.Query = new FindQuery("zzz");

			Assert.IsTrue(PartOf(bar, FindBar.NextMenuPartName).IsEnabled);
		}
	}

	[TestMethod]
	public void ReplaceButtons_AreDisabledWhileTheQueryIsEmpty_AndEnabledForAQuery()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			Assert.IsFalse(PartOf(bar, FindBar.ReplacePartName).IsEnabled);
			Assert.IsFalse(PartOf(bar, FindBar.ReplaceAllPartName).IsEnabled);

			bar.Query = new FindQuery("zzz");

			// The find widget asks for a query and not for a match, so the buttons are on for a query that finds nothing.
			Assert.IsTrue(PartOf(bar, FindBar.ReplacePartName).IsEnabled);
			Assert.IsTrue(PartOf(bar, FindBar.ReplaceAllPartName).IsEnabled);

			bar.Query = new FindQuery(string.Empty);

			Assert.IsFalse(PartOf(bar, FindBar.ReplacePartName).IsEnabled);
		}
	}

	[TestMethod]
	public void SelectionScope_IsOfferedWithLinesSelectedOrWhileChosen()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			static bool OffersSelection(FindBar bar) => bar.ScopeItems.Any(option => option.Kind == FindScopeKind.Selection);

			editor.Select(0, 0);

			Assert.IsFalse(OffersSelection(bar), "Nothing is selected to limit the search to.");

			// The text has two lines, and the selection spans both.
			editor.Select(0, 14);

			Assert.IsTrue(OffersSelection(bar));

			bar.LimitsToSelection = true;
			editor.Select(0, 0);

			Assert.IsTrue(OffersSelection(bar), "The chosen scope stays in the list as it was chosen.");

			bar.Scope = FindScopeKind.CurrentDocument;

			Assert.IsFalse(OffersSelection(bar), "A scope that was taken off leaves the list, as no lines are selected.");
		}
	}

	[TestMethod]
	public void ScopeList_FollowsTheScopesThatApply_AndSelectsTheChosenOne()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			var combo = (ComboBox)PartOf(bar, FindBar.ScopePartName);

			Assert.IsTrue(combo.IsEnabled);
			Assert.AreEqual("Current document", ((FindScopeItem)combo.SelectedItem!).Label);
			Assert.HasCount(1, combo.Items);

			editor.Select(0, 14);

			Assert.HasCount(2, combo.Items);
			Assert.AreEqual("Selection", ((FindScopeItem)combo.Items[0]!).Label);

			combo.SelectedIndex = 0;

			Assert.AreEqual(FindScopeKind.Selection, bar.Scope);
			Assert.IsTrue(bar.LimitsToSelection);
		}
	}

	[TestMethod]
	public void Controls_WhileTheBarIsClosed_AreDisabled()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			bar.Close();

			string[] names =
			[
				FindBar.NextPartName,
				FindBar.ReplacePartName,
				FindBar.ReplaceAllPartName,
				FindBar.NextMenuPartName,
				FindBar.ClearFindPartName,
				FindBar.ScopePartName,
			];

			foreach (string name in names)
				Assert.IsFalse(PartOf(bar, name).IsEnabled, name);
		}
	}

	[TestMethod]
	public void Tooltips_NameTheKeysOfTheFindWidget()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			(string Part, string Tooltip)[] expected =
			[
				(FindBar.NextPartName, "Find Next (F3)"),
				(FindBar.MatchCasePartName, "Match Case (Alt+C)"),
				(FindBar.MatchWholeWordPartName, "Match Whole Word (Alt+W)"),
				(FindBar.UseRegexPartName, "Use Regular Expression (Alt+R)"),
				(FindBar.PreserveCasePartName, "Preserve Case (Alt+P)"),
				(FindBar.ClosePartName, "Close (Escape)"),
				(FindBar.ReplacePartName, "Replace Next (Enter)"),
				(FindBar.ReplaceAllPartName, "Replace All (Ctrl+Alt+Enter)"),
				(FindBar.ReplaceTogglePartName, "Toggle Replace"),
				(FindBar.NextMenuPartName, "Find Next options (Alt+Down)"),
				(FindBar.ClearFindPartName, "Clear"),
				(FindBar.FindHistoryPartName, "Recent searches (Alt+Down)"),
				(FindBar.ReplaceHistoryPartName, "Recent replacements (Alt+Down)"),
				(FindBar.ScopePartName, "Search scope"),
			];

			foreach ((string part, string tooltip) in expected)
				Assert.AreEqual(tooltip, TooltipOf(PartOf(bar, part)), part);
		}
	}

	[TestMethod]
	public void Chevron_SpansTheRowOfTheQueryAndTheRowOfTheReplacement()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			Assert.AreEqual(2, Grid.GetRowSpan(PartOf(bar, FindBar.ReplaceTogglePartName)));
			Assert.AreEqual(0, Grid.GetColumn(PartOf(bar, FindBar.ReplaceTogglePartName)));
		}
	}

	[TestMethod]
	public void Tab_WithTheReplaceRowHiddenAndNoMatch_SkipsTheHiddenAndTheDisabledControls()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			bar.Query = new FindQuery("zzz");
			Settle(window);

			string[] expected =
			[
				FindBar.ClosePartName,
				FindBar.MatchCasePartName,
				FindBar.MatchWholeWordPartName,
				FindBar.UseRegexPartName,
				FindBar.ScopePartName,
				FindBar.ReplaceTogglePartName,
			];

			// The focus starts in the query box. The replace row is hidden and the steps have no match to go to, so the order goes from the close button
			// over the switches and the list of scopes to the chevron.
			List<string?> visited = TabThrough(bar, backwards: false, steps: expected.Length);

			CollectionAssert.AreEqual(expected, visited);
		}
	}
}
