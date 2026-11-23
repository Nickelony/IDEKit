using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Nickelony.CodeKit.Editor.Avalonia.FindReplace;
using Nickelony.CodeKit.Editor.FindReplace;

namespace Nickelony.CodeKit.Editor.Avalonia.Tests;

/// <summary>
/// Covers the order in which the counter of the find bar tells assistive technology what it says: Avalonia announces a live region from the
/// change of the name of its peer, so the live setting that a name carries must be the setting of the state that the name belongs to.
/// </summary>
[STATestClass]
public sealed class FindBarLiveRegionTests
{
	[TestMethod]
	public void Counter_EachNameIsAnnouncedByItsOwnState_ResultsOfTheQueryOnly()
	{
		var bar = new FindBar(TestHost.CreateEditor("foo Foo foo"));

		using (TestHost.Realize(bar))
		{
			AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(bar.SummaryPart!);
			List<(string Name, AutomationLiveSetting Setting)> changes = [];

			peer.PropertyChanged += (_, args) =>
			{
				if (args.Property == AutomationElementIdentifiers.NameProperty)
					changes.Add((peer.GetName(), AutomationProperties.GetLiveSetting(bar.SummaryPart!)));
			};

			bar.Open(showReplace: false);

			// The empty query of an open has no result to announce.
			Assert.AreEqual(("No results", AutomationLiveSetting.Off), changes.LastOrDefault(), "The empty query.");

			bar.Query = new FindQuery("foo");

			Assert.AreEqual(("1 of 3", AutomationLiveSetting.Polite), changes[^1], "A result after a search is announced.");

			// A name that stands for no result is never announced, even when the name before it was.
			foreach ((string name, AutomationLiveSetting setting) in changes)
			{
				if (name.StartsWith('?'))
					Assert.AreEqual(AutomationLiveSetting.Off, setting, $"The unknown position '{name}'.");
			}

			bar.Query = new FindQuery("absent");

			Assert.AreEqual(("No results", AutomationLiveSetting.Polite), changes[^1], "No results for a query is announced.");

			bar.Query = new FindQuery("foo");
			changes.Clear();
			bar.Query = new FindQuery(string.Empty);

			Assert.IsNotEmpty(changes);
			Assert.AreEqual(("No results", AutomationLiveSetting.Off), changes[^1], "No results for an empty query is not announced.");
		}
	}
}
