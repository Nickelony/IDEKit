using Nickelony.CodeKit.Editor.FindReplace;
using Nickelony.CodeKit.Text;
#if AVALONIA
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using AvaloniaEdit;
using AvaloniaEdit.Document;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using ICSharpCode.AvalonEdit;
using ICSharpCode.AvalonEdit.Document;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the keyboard of the find bar through real key events: Tab in the order of the find widget and out of the bar, Enter on a button
/// and in the boxes, the focus ring after a Tab, and the steps that keep their state while a search runs.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class FindBarKeyboardTests
{
	// A text that a slow expression takes long over, with one match of the second branch of the expression.
	private const string SlowPattern = "(?:(a+)+c)|d";

	private static readonly string s_slowText = new string('a', 22) + "b d";

	// The order of the focus in the find widget when the replace row is shown: the query box and the steps, the close button, the replace box and
	// its buttons, the match switches, the list of scopes, and last the chevron.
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

	private static void Settle()
	{
		for (int round = 0; round < 6; round++)
		{
#if AVALONIA
			TestHost.PumpDispatcher(dispatcher: null, DispatcherPriority.Background);
#else
			TestHost.PumpDispatcher(Dispatcher.CurrentDispatcher, DispatcherPriority.Background);
#endif
		}
	}

	// A bar over an editor in an active window. The editor takes the focus that leaves the bar unless the test makes it unfocusable.
	private static (FindBar Bar, TextEditor Editor, HostWindow Window) Show(bool showReplace, bool editorTakesFocus = true, string text = "foo foo foo\nbar")
	{
		var editor = new TextEditor { Document = new TextDocument(text), FontSize = 12.0 };
		var bar = new FindBar(editor);

		editor.TextArea.Focusable = editorTakesFocus;

		var layout = new Grid();

		layout.Children.Add(editor);
		layout.Children.Add(bar);

		HostWindow window = TestHost.ShowInHostWindow(layout);

		TestWindowActivation.Activate(window);

		bar.Open(showReplace);
		Settle();

		return (bar, editor, window);
	}

	private static Control? FocusedPart(FindBar bar) =>
		s_focusOrder.Select(name => PartOf(bar, name)).FirstOrDefault(part => part.IsKeyboardFocusWithin);

	private static string? FocusedPartName(FindBar bar) => FocusedPart(bar) is { } part ? s_focusOrder.First(name => PartOf(bar, name) == part) : null;

	private static bool PressTab(Control focused) => TestKeyEvents.RaiseKeyDown(focused, Key.Tab);

	private static bool PressEnter(Control focused) => TestKeyEvents.RaiseKeyDown(focused, Key.Enter);

	[TestMethod]
	public void Tab_ByKey_WalksTheControlsInTheOrderOfTheFindWidgetAndEndsInTheEditor()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle();

			Assert.AreEqual(FindBar.FindInputPartName, FocusedPartName(bar));

			List<string?> visited = [];

			for (int step = 0; step < s_focusOrder.Length - 1; step++)
			{
				Assert.IsTrue(PressTab(FocusedPart(bar)!), "A Tab inside the bar is handled by the bar.");
				visited.Add(FocusedPartName(bar));
			}

			// The steps, the close button, the replace box and its buttons, the switches, the scope and the chevron, in that order.
			CollectionAssert.AreEqual(s_focusOrder.Skip(1).ToList(), visited);

			Assert.IsTrue(PressTab(FocusedPart(bar)!), "A Tab past the last control is handled too.");
			Assert.IsTrue(editor.TextArea.IsKeyboardFocusWithin, "The focus left the bar for the editor.");
			Assert.IsNull(FocusedPart(bar));
		}
	}

	[TestMethod]
	public void MoveFocus_PastEitherEndOfTheOrder_GivesTheEditorTheFocus()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			// The query box is the first stop, and the chevron is the last.
			Assert.AreEqual(FindBar.FindInputPartName, FocusedPartName(bar));
			Assert.IsTrue(bar.MoveFocus(backwards: true));
			Assert.IsTrue(editor.TextArea.IsKeyboardFocusWithin);
			Assert.IsNull(FocusedPart(bar));

			Assert.IsTrue(PartOf(bar, FindBar.ReplaceTogglePartName).Focus());
			Assert.IsTrue(bar.MoveFocus(backwards: false));
			Assert.IsTrue(editor.TextArea.IsKeyboardFocusWithin);
			Assert.IsNull(FocusedPart(bar));
		}
	}

	[TestMethod]
	public void Tab_WhenNoControlTakesTheFocus_IsLeftToTheEngine()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true, editorTakesFocus: false);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle();

			Control last = PartOf(bar, FindBar.ReplaceTogglePartName);

			Assert.IsTrue(last.Focus());

			// The editor cannot take the focus, so the Tab is not swallowed: it is neither reported as moved nor marked handled.
			Assert.IsFalse(bar.MoveFocus(backwards: false));

#if !AVALONIA
			// The preview stage is all that the test raises in WPF, and the bar leaves the key unhandled for the engine's own navigation.
			Assert.IsFalse(PressTab(last));
#endif
		}
	}

#if AVALONIA
	[TestMethod]
	public void MoveFocus_GivesTheControlTheFocusVisibleClass_SoTheFocusBorderShows()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			// The close button, the replace box and then the first switch: the steps and the replace buttons have no query to act on.
			Assert.IsTrue(bar.MoveFocus(backwards: false));
			Assert.IsTrue(bar.MoveFocus(backwards: false));
			Assert.IsTrue(bar.MoveFocus(backwards: false));

			Control matchCase = PartOf(bar, FindBar.MatchCasePartName);

			Assert.IsTrue(matchCase.IsKeyboardFocusWithin);
			Assert.IsTrue(matchCase.Classes.Contains(":focus-visible"), "A focus by Tab is a focus by the keyboard.");
		}
	}
#endif

	[TestMethod]
	public void Enter_OnAFocusedButton_IsLeftToTheButton()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle();

			// The switches stand for the buttons: pressing one changes nothing that the assertions read.
			string[] names = [FindBar.MatchCasePartName, FindBar.ReplaceTogglePartName];

			foreach (string name in names)
			{
				Control button = PartOf(bar, name);
				int selection = editor.SelectionStart;

				Assert.IsTrue(button.Focus(), name);

#if AVALONIA
				// The key tunnels and bubbles in one event, and the button takes it on the way back.
				_ = PressEnter(button);
#else
				Assert.IsFalse(PressEnter(button), $"The bar leaves Enter on {name} to the button, which presses itself.");
#endif

				Assert.AreEqual(selection, editor.SelectionStart, $"Enter on {name} steps to no match.");
			}
		}
	}

	[TestMethod]
	public void Enter_InTheQueryBox_StepsToTheNextMatch()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			Settle();

			Control box = PartOf(bar, FindBar.FindInputPartName);
			int selection = editor.SelectionStart;

			Assert.IsTrue(box.Focus());
			Assert.IsTrue(PressEnter(box));
			Assert.AreNotEqual(selection, editor.SelectionStart);
		}
	}

	[TestMethod]
	public void Enter_InTheReplaceBox_ReplacesTheCurrentMatch()
	{
		(FindBar bar, TextEditor editor, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			bar.Query = new FindQuery("foo");
			bar.ReplaceText = "X";
			Settle();

			Control box = PartOf(bar, FindBar.ReplaceInputPartName);

			Assert.IsTrue(box.Focus());
			Assert.IsTrue(PressEnter(box));
			Assert.StartsWith("X", editor.Text);
		}
	}

	[TestMethod]
	public void Steps_WhileABackgroundSearchRuns_KeepTheirStateFromTheLastCount()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false, text: s_slowText);

		using (window)
		{
			bar.Controller.MatchBudget = TimeSpan.FromMilliseconds(5);
			bar.Controller.MatchTimeout = TimeSpan.FromMinutes(1);

			bar.Query = new FindQuery("b");

			Assert.IsTrue(PartOf(bar, FindBar.NextPartName).IsEnabled, "Premise: a count of one match enables the steps.");

			bar.Query = new FindQuery(SlowPattern, UseRegex: true);

			Assert.IsTrue(bar.Controller.IsSearching, "Premise: the slow expression runs past the budget.");
			Assert.IsTrue(PartOf(bar, FindBar.NextPartName).IsEnabled, "A button that holds the focus must not lose it to a keystroke.");
			Assert.IsTrue(PartOf(bar, FindBar.NextMenuPartName).IsEnabled);

			// The counter has no count yet, and it says nothing a user needs to hear.
			Assert.AreEqual("?", bar.SummaryText);

			DispatcherTestHelpers.PumpUntil(() => !bar.Controller.IsSearching);

			Assert.IsTrue(PartOf(bar, FindBar.NextPartName).IsEnabled);
		}
	}

	[TestMethod]
	public void Counter_AnnouncesOnlyTheResultsOfTheQuery()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: false, text: s_slowText);

		using (window)
		{
			Assert.AreEqual("No results", bar.SummaryText);
			Assert.AreEqual(0, bar.SummaryAnnouncementCount, "An empty query at each open is no result to announce.");

			bar.Query = new FindQuery("b");

			Assert.AreEqual(1, bar.SummaryAnnouncementCount);

			bar.Query = new FindQuery("zzz");

			Assert.IsGreaterThan(1, bar.SummaryAnnouncementCount, "No results for a query is a result to announce.");

			int beforeTheSearch = bar.SummaryAnnouncementCount;

			bar.Controller.MatchBudget = TimeSpan.FromMilliseconds(5);
			bar.Controller.MatchTimeout = TimeSpan.FromMinutes(1);
			bar.Query = new FindQuery(SlowPattern, UseRegex: true);

			Assert.IsTrue(bar.Controller.IsSearching);
			Assert.AreEqual("?", bar.SummaryText);
			Assert.AreEqual(beforeTheSearch, bar.SummaryAnnouncementCount, "The question mark of a running search is never announced.");

			DispatcherTestHelpers.PumpUntil(() => !bar.Controller.IsSearching);

			Assert.IsGreaterThan(beforeTheSearch, bar.SummaryAnnouncementCount, "The count that ends the search is announced.");
		}
	}

	[TestMethod]
	public void Boxes_AreNamedApartFromTheButtonsThatActOnThem()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			string Name(string part) => AutomationProperties.GetName(PartOf(bar, part));

			Assert.AreEqual("Replace", Name(FindBar.ReplaceInputPartName));
			Assert.AreEqual("Replace Next (Enter)", Name(FindBar.ReplacePartName));
			Assert.AreEqual("Replace All (Ctrl+Alt+Enter)", Name(FindBar.ReplaceAllPartName));
			Assert.AreNotEqual(Name(FindBar.ReplaceInputPartName), Name(FindBar.ReplacePartName));
		}
	}

	[TestMethod]
	public void Placeholders_AreTheHelpTextOfTheBoxes()
	{
		(FindBar bar, _, HostWindow window) = Show(showReplace: true);

		using (window)
		{
			Assert.AreEqual("Find", AutomationProperties.GetHelpText(PartOf(bar, FindBar.FindInputPartName)));
			Assert.AreEqual("Replace", AutomationProperties.GetHelpText(PartOf(bar, FindBar.ReplaceInputPartName)));

			bar.Labels = FindBarLabels.Default with { FindBoxPlaceholder = "Suchen" };

			Assert.AreEqual("Suchen", AutomationProperties.GetHelpText(PartOf(bar, FindBar.FindInputPartName)));
		}
	}
}
