using Nickelony.CodeKit.Editor.FindReplace;
#if AVALONIAEDIT
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

#else
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using Nickelony.CodeKit.Editor.Wpf.FindReplace;

namespace Nickelony.CodeKit.Editor.Wpf.Tests;

#endif // AVALONIAEDIT

/// <summary>Covers what the find bar reports to assistive technology: a group with a name, and a name and a role for each field and button.</summary>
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

	private static Control PartOf(FindBar bar, string name) =>
#if AVALONIAEDIT
		bar.GetVisualDescendants().OfType<Control>().Single(element => element.Name == name);
#else
		(Control)bar.Template.FindName(name, bar);
#endif

	private static AutomationPeer PeerOf(Control element) =>
#if AVALONIAEDIT
		ControlAutomationPeer.CreatePeerForElement(element);
#else
		UIElementAutomationPeer.CreatePeerForElement(element);
#endif

	private static string NameOf(Control element) => PeerOf(element).GetName();

	private static string RoleOf(Control element) => PeerOf(element).GetAutomationControlType().ToString();
}
