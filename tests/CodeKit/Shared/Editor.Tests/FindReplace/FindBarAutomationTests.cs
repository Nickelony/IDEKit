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
				(FindBar.ReplaceInputPartName, "Replace with", "Edit"),
				(FindBar.MatchCasePartName, "Match case", "Button"),
				(FindBar.MatchWholeWordPartName, "Match whole word", "Button"),
				(FindBar.UseRegexPartName, "Use regular expression", "Button"),
				(FindBar.PreserveCasePartName, "Preserve case", "Button"),
				(FindBar.SelectionScopePartName, "Find in selection", "Button"),
				(FindBar.ReplaceTogglePartName, "Show replace", "Button"),
				(FindBar.PreviousPartName, "Previous match", "Button"),
				(FindBar.NextPartName, "Next match", "Button"),
				(FindBar.ClosePartName, "Close", "Button"),
				(FindBar.ReplacePartName, "Replace", "Button"),
				(FindBar.ReplaceAllPartName, "Replace all", "Button"),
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

			Assert.IsFalse(SummaryPeerOf(bar).IsControlElement(), "An empty counter says nothing.");
			Assert.IsFalse(SummaryPeerOf(bar).IsContentElement(), "An empty counter says nothing.");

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
