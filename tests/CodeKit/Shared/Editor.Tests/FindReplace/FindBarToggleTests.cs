using System.Reflection;
using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIA
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using ButtonBase = Avalonia.Controls.Button;
using Key = Avalonia.Input.Key;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the switches of the find bar through the UI Automation Toggle pattern, a click and the Alt shortcuts:
/// each acts once on the checked state.
/// </summary>
[STATestClass]
public sealed class FindBarToggleTests
{
	[TestMethod]
	[DataRow(FindBar.MatchCasePartName, "foo Foo foo", "foo", "1 of 3", "1 of 2")]
	[DataRow(FindBar.MatchWholeWordPartName, "foo foobar foo", "foo", "1 of 3", "1 of 2")]
	[DataRow(FindBar.UseRegexPartName, "a.c abc", "a.c", "1 of 1", "1 of 2")]
	public void Toggle_OnAQuerySwitch_RefreshesTheCounter(string part, string text, string find, string before, string after)
	{
		var bar = new FindBar(TestHost.CreateEditor(text));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery(find);

			Assert.AreEqual(before, bar.SummaryText);

			ToggleButton toggle = PartOf(bar, part);

			ToggleOf(toggle).Toggle();

			Assert.IsTrue(toggle.IsChecked == true, "The switch is on.");
			Assert.AreEqual(after, bar.SummaryText, "The counter follows the switch.");
		}
	}

	[TestMethod]
	public void Toggle_OnTheReplaceSwitch_ShowsTheReplaceRow()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			ToggleButton toggle = PartOf(bar, FindBar.ReplaceTogglePartName);

			ToggleOf(toggle).Toggle();

			Assert.IsTrue(toggle.IsChecked == true, "The switch is on.");
			Assert.IsTrue(bar.IsReplaceVisible, "The replace row follows the switch.");
		}
	}

	[TestMethod]
	public void Choose_TheSelectionEntryOfTheScopeList_LimitsTheSearchToTheSelectionAndRaisesInputChangedOnce()
	{
		var editor = TestHost.CreateEditor("a a\na a");
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("a");

			// The selection spans two lines, which is what offers the scope.
			editor.Select(0, 5);

			ComboBox combo = ScopeOf(bar);
			var selection = (FindScopeItem)combo.Items.Cast<object>().Single(item => ((FindScopeItem)item).Kind == FindScopeKind.Selection);
			int raised = 0;

			bar.InputChanged += (_, _) => raised++;
			combo.SelectedItem = selection;

			Assert.AreEqual(1, raised, "One choice raises one event.");
			Assert.IsTrue(bar.LimitsToSelection);
			Assert.HasCount(3, bar.Controller.Matches, "The scope follows the choice.");
		}
	}

	[TestMethod]
	public void Switch_OffersNoInvokePattern()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
			Assert.IsNull(InvokeOf(PartOf(bar, FindBar.MatchCasePartName)), "Toggle is the only automation path of a switch.");
	}

	[TestMethod]
	public void ToggleAndClick_OnASwitch_EachRaiseInputChangedOnce()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo Foo foo"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");

			int raised = 0;

			bar.InputChanged += (_, _) => raised++;

			ToggleButton toggle = PartOf(bar, FindBar.MatchCasePartName);

			ToggleOf(toggle).Toggle();

			Assert.AreEqual(1, raised, "One toggle raises one event.");
			Assert.AreEqual("1 of 2", bar.SummaryText);

			Click(toggle);

			Assert.IsFalse(toggle.IsChecked == true, "The click turns the switch off.");
			Assert.AreEqual(2, raised, "One click raises one event.");
			Assert.AreEqual("1 of 3", bar.SummaryText);
		}
	}

	[TestMethod]
	public void Query_AssignedToTheBar_RaisesNoInputChanged()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo Foo foo"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			int raised = 0;

			bar.InputChanged += (_, _) => raised++;
			bar.Query = new FindQuery("foo", MatchCase: true);

			Assert.AreEqual(0, raised, "An assigned query raises no event.");
			Assert.AreEqual("1 of 2", bar.SummaryText);
		}
	}

	[TestMethod]
	public void LimitsToSelection_AssignedToTheBar_LimitsTheSearchAndRaisesNoInputChanged()
	{
		var editor = TestHost.CreateEditor("a a a a");
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("a");
			editor.Select(0, 3);

			int raised = 0;

			bar.InputChanged += (_, _) => raised++;
			bar.LimitsToSelection = true;

			Assert.AreEqual(0, raised, "An assigned scope raises no event.");
			Assert.HasCount(2, bar.Controller.Matches);
			ComboBox combo = ScopeOf(bar);

			Assert.AreEqual(FindScopeKind.Selection, ((FindScopeItem)combo.SelectedItem!).Kind, "The scope list follows the scope.");
		}
	}

	[TestMethod]
	public void AltShortcuts_OnTheSwitches_ActOnceAndRaiseInputChangedOnce()
	{
		var editor = TestHost.CreateEditor("foo Foo foo");
		var bar = new FindBar(editor);

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);
			bar.Query = new FindQuery("foo");

			int raised = 0;

			bar.InputChanged += (_, _) => raised++;

			Assert.IsTrue(PressAlt(bar, Key.C));
			Assert.AreEqual(1, raised, "Alt+C raises one event.");
			Assert.IsTrue(PartOf(bar, FindBar.MatchCasePartName).IsChecked == true);
			Assert.AreEqual("1 of 2", bar.SummaryText);

			editor.Select(0, 7);

			Assert.IsTrue(PressAlt(bar, Key.L));
			Assert.AreEqual(2, raised, "Alt+L raises one event.");
			Assert.IsTrue(bar.LimitsToSelection);
			Assert.HasCount(1, bar.Controller.Matches);

			Assert.IsTrue(PressAlt(bar, Key.L));
			Assert.AreEqual(3, raised, "Alt+L again raises one event.");
			Assert.IsFalse(bar.LimitsToSelection);
			Assert.HasCount(2, bar.Controller.Matches);
		}
	}

	private static bool PressAlt(FindBar bar, Key key)
	{
		MethodInfo handleKey = typeof(FindBar).GetMethod("HandleKey", BindingFlags.Instance | BindingFlags.NonPublic)!;
		Type sourceKind = typeof(FindBar).GetNestedType("KeySourceKind", BindingFlags.NonPublic)!;

		return (bool)handleKey.Invoke(bar, [key, false, false, true, Enum.Parse(sourceKind, "FindBox")])!;
	}

	private static void Click(ToggleButton toggle) =>
		typeof(ButtonBase).GetMethod("OnClick", BindingFlags.Instance | BindingFlags.NonPublic)!.Invoke(toggle, null);

	private static ToggleButton PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<ToggleButton>().Single(element => element.Name == name);
#else
		(ToggleButton)bar.Template.FindName(name, bar);
#endif

	private static ComboBox ScopeOf(FindBar bar) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<ComboBox>().Single(element => element.Name == FindBar.ScopePartName);
#else
		(ComboBox)bar.Template.FindName(FindBar.ScopePartName, bar);
#endif

	private static IToggleProvider ToggleOf(Control element) =>
#if AVALONIA
		PeerOf(element).GetProvider<IToggleProvider>()!;
#else
		(IToggleProvider)PeerOf(element).GetPattern(PatternInterface.Toggle)!;
#endif

	private static IInvokeProvider? InvokeOf(Control element) =>
#if AVALONIA
		PeerOf(element).GetProvider<IInvokeProvider>();
#else
		(IInvokeProvider?)PeerOf(element).GetPattern(PatternInterface.Invoke);
#endif

	private static AutomationPeer PeerOf(Control element) =>
#if AVALONIA
		ControlAutomationPeer.CreatePeerForElement(element);
#else
		UIElementAutomationPeer.CreatePeerForElement(element);
#endif
}
