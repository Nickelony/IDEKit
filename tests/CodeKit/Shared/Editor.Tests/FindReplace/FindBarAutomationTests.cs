using Nickelony.CodeKit.Editor.FindReplace;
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
/// Covers what the find bar reports to assistive technology: a group with a name, a name and a role
/// for each field and button, and the match counter as live text.
/// </summary>
[STATestClass]
public sealed class FindBarAutomationTests
{
	[TestMethod]
	public void FindBar_IsAGroupNamedFindAndReplace_WhoseFieldsAndButtonsAreNamedByWhatTheyDo()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo"));

		using (TestHost.Realize(bar))
		{
			Assert.AreEqual("Group", RoleOf(bar));
			Assert.AreEqual("Find and replace", NameOf(bar));

			(string Part, string Name, string Role)[] expected =
			[
				(FindBar.FindInputPartName, "Find", "Edit"),
				(FindBar.ReplaceInputPartName, "Replace", "Edit"),
				(FindBar.MatchCasePartName, "Match Case", "Button"),
				(FindBar.MatchWholeWordPartName, "Match Whole Word", "Button"),
				(FindBar.UseRegexPartName, "Use Regular Expression", "Button"),
				(FindBar.PreserveCasePartName, "Preserve Case", "Button"),
				(FindBar.ReplaceTogglePartName, "Toggle Replace", "Button"),
				(FindBar.NextPartName, "Find Next", "Button"),
				(FindBar.ClosePartName, "Close", "Button"),
				(FindBar.ReplacePartName, "Replace Next (Enter)", "Button"),
				(FindBar.ReplaceAllPartName, "Replace All (Ctrl+Alt+Enter)", "Button"),
				(FindBar.NextMenuPartName, "Find Next options", "Button"),
				(FindBar.ClearFindPartName, "Clear", "Button"),
				(FindBar.FindHistoryPartName, "Search history", "Button"),
				(FindBar.ReplaceHistoryPartName, "Replace history", "Button"),
				(FindBar.ScopePartName, "Search scope", "ComboBox"),
			];

			foreach ((string part, string name, string role) in expected)
			{
				Control element = PartOf(bar, part);

				Assert.AreEqual(name, NameOf(element), $"The name of {part}.");
				Assert.AreEqual(role, RoleOf(element), $"The role of {part}.");
			}
		}
	}

	[TestMethod]
	public void MatchCounter_IsListedAsLiveTextNamedByItsMessageWhileItHoldsOne()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo Foo foo"));

		using (TestHost.Realize(bar))
		{
			bar.Open(showReplace: false);

			// An empty query has no result, and the counter says so.
			Assert.AreEqual("No results", SummaryPeerOf(bar).GetName());

			bar.Query = new FindQuery("foo");

			AutomationPeer peer = SummaryPeerOf(bar);

			Assert.AreEqual("1 of 3", peer.GetName());
			Assert.IsTrue(peer.IsControlElement());
			Assert.IsTrue(peer.IsContentElement());
			Assert.AreEqual(AutomationLiveSetting.Polite, AutomationProperties.GetLiveSetting(bar.SummaryPart!));

			bar.Query = new FindQuery("absent");

			Assert.AreEqual("No results", SummaryPeerOf(bar).GetName());
		}
	}

	private static AutomationPeer SummaryPeerOf(FindBar bar) =>
#if AVALONIA
		ControlAutomationPeer.CreatePeerForElement(bar.SummaryPart!);
#else
		UIElementAutomationPeer.CreatePeerForElement(bar.SummaryPart!);
#endif

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIA
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		(Control)bar.Template.FindName(name, bar);
#endif

	private static AutomationPeer PeerOf(Control element) =>
#if AVALONIA
		ControlAutomationPeer.CreatePeerForElement(element);
#else
		UIElementAutomationPeer.CreatePeerForElement(element);
#endif

	private static string NameOf(Control element) => PeerOf(element).GetName();

	private static string RoleOf(Control element) => PeerOf(element).GetAutomationControlType().ToString();
}
