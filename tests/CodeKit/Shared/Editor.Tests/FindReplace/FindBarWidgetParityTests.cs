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
/// Covers what the find bar shows like the find widget of Visual Studio Code: the placeholders of its boxes, the counter and its colors,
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
		FindBar.ReplaceTogglePartName,
		FindBar.FindInputPartName,
		FindBar.ReplaceInputPartName,
		FindBar.MatchCasePartName,
		FindBar.MatchWholeWordPartName,
		FindBar.UseRegexPartName,
		FindBar.PreserveCasePartName,
		FindBar.PreviousPartName,
		FindBar.NextPartName,
		FindBar.SelectionScopePartName,
		FindBar.ClosePartName,
		FindBar.ReplacePartName,
		FindBar.ReplaceAllPartName,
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

			Assert.IsTrue(IsPlaceholderShown(PartOf(bar, FindBar.FindInputPartName)), "An empty query box shows its placeholder.");

			bar.Query = new FindQuery("foo");
			Settle(window);

			Assert.IsFalse(IsPlaceholderShown(PartOf(bar, FindBar.FindInputPartName)), "A box with a query shows none.");
		}
	}

	private static bool IsPlaceholderShown(Control box)
	{
#if AVALONIA
		return box.GetVisualDescendants().OfType<TextBlock>().Single(text => text.Name == "Placeholder").IsVisible;
#else
		return ((FrameworkElement)box.Template.FindName("Placeholder", box)).Visibility == Visibility.Visible;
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
			bar.Controller.UpdateSelection(new TextRange(1, 1));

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
			Assert.IsFalse(PartOf(bar, FindBar.PreviousPartName).IsEnabled, "An empty query has no match.");
			Assert.IsFalse(PartOf(bar, FindBar.NextPartName).IsEnabled);

			bar.Query = new FindQuery("zzz");

			Assert.IsFalse(PartOf(bar, FindBar.PreviousPartName).IsEnabled, "A query that finds nothing has no match.");
			Assert.IsFalse(PartOf(bar, FindBar.NextPartName).IsEnabled);

			bar.Query = new FindQuery("foo");

			Assert.IsTrue(PartOf(bar, FindBar.PreviousPartName).IsEnabled);
			Assert.IsTrue(PartOf(bar, FindBar.NextPartName).IsEnabled);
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
	public void SelectionScopeSwitch_IsDisabledWithoutASelection_AndEnabledForOneOrWhileOn()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: false);

		using (window)
		{
			editor.Select(0, 0);

			Assert.IsFalse(PartOf(bar, FindBar.SelectionScopePartName).IsEnabled, "Nothing is selected to limit the search to.");

			editor.Select(0, 3);

			Assert.IsTrue(PartOf(bar, FindBar.SelectionScopePartName).IsEnabled);

			bar.LimitsToSelection = true;
			editor.Select(0, 0);

			Assert.IsTrue(PartOf(bar, FindBar.SelectionScopePartName).IsEnabled, "A switch that is on stays available, because it takes the scope off.");

			bar.LimitsToSelection = false;

			Assert.IsFalse(PartOf(bar, FindBar.SelectionScopePartName).IsEnabled);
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

			foreach (string name in new[] { FindBar.PreviousPartName, FindBar.NextPartName, FindBar.ReplacePartName, FindBar.ReplaceAllPartName })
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
				(FindBar.PreviousPartName, "Previous Match (Shift+F3)"),
				(FindBar.NextPartName, "Next Match (F3)"),
				(FindBar.SelectionScopePartName, "Find in Selection (Alt+L)"),
				(FindBar.MatchCasePartName, "Match Case (Alt+C)"),
				(FindBar.MatchWholeWordPartName, "Match Whole Word (Alt+W)"),
				(FindBar.UseRegexPartName, "Use Regular Expression (Alt+R)"),
				(FindBar.PreserveCasePartName, "Preserve Case (Alt+P)"),
				(FindBar.ClosePartName, "Close (Escape)"),
				(FindBar.ReplacePartName, "Replace (Enter)"),
				(FindBar.ReplaceAllPartName, "Replace All (Ctrl+Alt+Enter)"),
				(FindBar.ReplaceTogglePartName, "Toggle Replace"),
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
	public void Tab_WithTheReplaceRowShown_VisitsTheControlsInTheOrderOfTheFindWidgetAndThenLeavesTheBar()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle(window);

			Assert.AreEqual(FindBar.FindInputPartName, FocusedPartName(bar), "Open puts the focus in the query box.");

			// The query box starts the walk, and the replace controls come last, after the close button.
			List<string?> visited = TabThrough(bar, backwards: false, steps: s_focusOrder.Length - 1);

			CollectionAssert.AreEqual(s_focusOrder.Skip(2).ToList(), visited.Take(s_focusOrder.Length - 2).ToList());

			// The walk ends at the last control, and a step past it hands the focus to the editor and does not wrap around to the chevron.
			Assert.AreNotEqual(FindBar.ReplaceTogglePartName, visited[^1]);
		}
	}

	[TestMethod]
	public void ShiftTab_FromTheQueryBox_ReachesTheChevronAndThenLeavesTheBar()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle(window);

			List<string?> visited = TabThrough(bar, backwards: true, steps: 2);

			Assert.AreEqual(FindBar.ReplaceTogglePartName, visited[0]);

			// A step before the chevron hands the focus to the editor and does not wrap around to the last control.
			Assert.AreNotEqual(FindBar.ReplaceAllPartName, visited[1]);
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
				FindBar.MatchCasePartName,
				FindBar.MatchWholeWordPartName,
				FindBar.UseRegexPartName,
				FindBar.ClosePartName,
			];

			// The replace row is hidden, the steps have no match to go to, and the selection scope has no selection to take.
			List<string?> visited = TabThrough(bar, backwards: false, steps: expected.Length);

			CollectionAssert.AreEqual(expected, visited);
		}
	}
}
