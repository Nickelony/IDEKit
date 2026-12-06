using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

/// <summary>
/// Covers how the list reads to assistive technology: a tree whose rows are tree items with their selection
/// and expand state.
/// </summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class TreeListAutomationTests
{
	private static FakeViewNode[] Tree()
	{
		return
		[
			new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs")),
			new FakeViewNode("docs", new FakeViewNode("readme")),
			new FakeViewNode("license"),
		];
	}

	// The peer of the list hears of new rows on the dispatcher, so the children it kept are refreshed once the dispatcher ran. The rows come
	// in the order of the list, a row before the rows that nest under it.
	private static TreeListRowAutomationPeer[] RowPeers(ViewTestHost host)
	{
		DispatcherTestHelpers.PumpUntilIdle();

		List<TreeListRowAutomationPeer> rows = [];

		void Collect(AutomationPeer parent)
		{
			foreach (TreeListRowAutomationPeer row in (parent.GetChildren() ?? []).OfType<TreeListRowAutomationPeer>())
			{
				rows.Add(row);
				Collect(row);
			}
		}

		Collect(UIElementAutomationPeer.CreatePeerForElement(host.View));
		return [.. rows];
	}

	private static string[] ChildNames(AutomationPeer peer) =>
		[.. (peer.GetChildren() ?? []).OfType<TreeListRowAutomationPeer>().Select(child => child.GetName())];

	[TestMethod]
	public void TheList_IsATreeThatNamesItself_AndOffersTheSelectionPattern()
	{
		using ViewTestHost host = new(Tree());

		AutomationPeer peer = UIElementAutomationPeer.CreatePeerForElement(host.View);

		Assert.AreEqual(AutomationControlType.Tree, peer.GetAutomationControlType());
		Assert.AreEqual("Tree list", peer.GetName());
		Assert.IsInstanceOfType<ISelectionProvider>(peer.GetPattern(PatternInterface.Selection));
		Assert.IsTrue(((ISelectionProvider)peer.GetPattern(PatternInterface.Selection)).CanSelectMultiple);
	}

	[TestMethod]
	public void EachRowOnScreen_IsATreeItemWithItsNameAndExpandState_AndStatesNoLevel()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.ToggleRow(0);
		host.View.Refresh();

		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.AreSequenceEqual(["src", "a.cs", "b.cs", "docs", "license"], [.. rows.Select(row => row.GetName())]);
		Assert.IsTrue(rows.All(row => row.GetItemStatus().Length == 0), "The level is the nesting of the peers, not a text.");

		Assert.IsTrue(rows.All(row => row.GetAutomationControlType() == AutomationControlType.TreeItem));

		Assert.AreSequenceEqual(
			[
				ExpandCollapseState.Expanded,
				ExpandCollapseState.LeafNode,
				ExpandCollapseState.LeafNode,
				ExpandCollapseState.Collapsed,
				ExpandCollapseState.LeafNode,
			],

			[.. rows.Select(row => ((IExpandCollapseProvider)row).ExpandCollapseState)]
		);
	}

	[TestMethod]
	public void ARow_NestsUnderTheNearestRowAboveItWithASmallerDepth()
	{
		using ViewTestHost host = new(Tree(), height: 220.0);

		host.Controller.ToggleRow(0);
		host.Controller.ToggleRow(3);

		host.View.Refresh();

		AutomationPeer list = UIElementAutomationPeer.CreatePeerForElement(host.View);
		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.AreSequenceEqual(["src", "docs", "license"], ChildNames(list));
		Assert.AreSequenceEqual(["a.cs", "b.cs"], ChildNames(rows[0]));
		Assert.AreSequenceEqual(["readme"], ChildNames(rows[3]));

		Assert.IsEmpty(rows[1].GetChildren() ?? []);

		Assert.AreSame(rows[0], rows[1].GetParent());
		Assert.AreSame(rows[0], rows[2].GetParent());
		Assert.AreSame(rows[3], rows[4].GetParent());
		Assert.AreSame(list, rows[0].GetParent());
	}

	[TestMethod]
	public void ARow_ReportsItsPositionAmongItsSiblings()
	{
		using ViewTestHost host = new(Tree(), height: 220.0);

		host.Controller.ToggleRow(0);
		host.Controller.ToggleRow(3);

		host.View.Refresh();

		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.AreSequenceEqual([1, 1, 2, 2, 1, 3], [.. rows.Select(row => row.GetPositionInSet())]);
		Assert.AreSequenceEqual([3, 2, 2, 3, 1, 3], [.. rows.Select(row => row.GetSizeOfSet())]);
	}

	[TestMethod]
	public void ARowOfAListThatDoesNotFit_ReportsItsPositionAmongAllItsSiblings_NotAmongThoseOnScreen()
	{
		FakeViewNode[] folders = [new("src", [.. Enumerable.Range(0, 12).Select(index => new FakeViewNode($"file{index}"))])];

		using ViewTestHost host = new(folders);

		host.Controller.ToggleRow(0);
		host.View.Refresh();

		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.IsLessThan(12, rows.Length, "The list has to hold more rows than the viewport shows.");
		Assert.IsGreaterThan(2, rows.Length);

		Assert.AreSequenceEqual(
			Enumerable.Range(0, rows.Length - 1).Select(index => index + 1),
			[.. rows.Skip(1).Select(row => row.GetPositionInSet())]
		);

		Assert.IsTrue(rows.Skip(1).All(row => row.GetSizeOfSet() == 12));
		Assert.AreEqual((1, 1), (rows[0].GetPositionInSet(), rows[0].GetSizeOfSet()));
	}

	[TestMethod]
	public void ARowOfAScrolledList_ReportsItsPositionAmongAllItsSiblings_WhoseParentIsOutOfView()
	{
		FakeViewNode[] folders = [new("src", [.. Enumerable.Range(0, 12).Select(index => new FakeViewNode($"file{index}"))])];

		using ViewTestHost host = new(folders);

		host.Controller.ToggleRow(0);
		host.View.HandleWheel(2);
		host.View.Refresh();

		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.AreEqual(6, host.View.FirstVisibleRow);
		Assert.AreEqual("file5", rows[0].GetName());
		Assert.AreEqual((6, 12), (rows[0].GetPositionInSet(), rows[0].GetSizeOfSet()));

		foreach (TreeListRowAutomationPeer row in rows)
		{
			int number = int.Parse(row.GetName()["file".Length..], System.Globalization.CultureInfo.InvariantCulture);
			Assert.AreEqual((number + 1, 12), (row.GetPositionInSet(), row.GetSizeOfSet()), row.GetName());
		}
	}

	[TestMethod]
	public void ARowWhoseParentScrolledOutOfView_StaysUnderTheList()
	{
		FakeViewNode[] folders = [new("src", [.. Enumerable.Range(0, 12).Select(index => new FakeViewNode($"file{index}"))])];

		using ViewTestHost host = new(folders);

		host.Controller.ToggleRow(0);
		host.View.HandleWheel(2);
		host.View.Refresh();

		AutomationPeer list = UIElementAutomationPeer.CreatePeerForElement(host.View);

		Assert.AreEqual(6, host.View.FirstVisibleRow);
		Assert.AreEqual("file5", ChildNames(list)[0]);
		Assert.IsFalse(ChildNames(list).Contains("src"));
		Assert.IsTrue(RowPeers(host).All(row => ReferenceEquals(row.GetParent(), list)));
	}

	[TestMethod]
	public void ScrollingTheParentIntoView_NestsTheRowsUnderItAgain()
	{
		FakeViewNode[] folders = [new("src", [.. Enumerable.Range(0, 12).Select(index => new FakeViewNode($"file{index}"))])];

		using ViewTestHost host = new(folders);

		host.Controller.ToggleRow(0);
		host.View.HandleWheel(2);
		host.View.Refresh();

		AutomationPeer list = UIElementAutomationPeer.CreatePeerForElement(host.View);

		Assert.IsFalse(ChildNames(list).Contains("src"));

		host.View.HandleWheel(-2);
		host.View.Refresh();
		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreSequenceEqual(["src"], ChildNames(list));
		Assert.IsTrue(ChildNames(RowPeers(host)[0]).Contains("file0"));
	}

	[TestMethod]
	public void AnElementThatShowsNoRow_IsNoPartOfWhatAssistiveTechnologyReads()
	{
		using ViewTestHost host = new(Tree());

		TreeListRowElement spare = new(host.View);

		Assert.IsFalse(UIElementAutomationPeer.CreatePeerForElement(spare).IsControlElement());
		Assert.AreEqual(3, RowPeers(host).Length);
	}

	[TestMethod]
	public void TheSelectionItemPattern_ReportsAndChangesTheSelection()
	{
		using ViewTestHost host = new(Tree());

		TreeListRowAutomationPeer docs = RowPeers(host)[1];
		var item = (ISelectionItemProvider)docs.GetPattern(PatternInterface.SelectionItem)!;

		Assert.IsFalse(item.IsSelected);

		item.Select();
		host.View.Refresh();

		Assert.AreSequenceEqual(["docs"], [.. host.Controller.SelectedKeys]);
		Assert.IsTrue(item.IsSelected);

		var license = (ISelectionItemProvider)RowPeers(host)[2].GetPattern(PatternInterface.SelectionItem)!;

		license.AddToSelection();
		host.View.Refresh();

		Assert.AreSequenceEqual(
			["docs", "license"],
			[.. host.Controller.SelectedKeys],
			Microsoft.VisualStudio.TestTools.UnitTesting.SequenceOrder.InAnyOrder
		);

		license.RemoveFromSelection();
		host.View.Refresh();

		Assert.AreSequenceEqual(["docs"], [.. host.Controller.SelectedKeys]);
	}

	[TestMethod]
	public void TheSelectionPattern_OfTheList_ReturnsTheSelectedRows()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Primary);

		host.View.Refresh();

		// A provider needs a window of the system to be handed out, so the test reads the peers that the selection pattern hands out.
		var peer = (TreeListViewAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(host.View);

		Assert.AreSequenceEqual(["src", "license"], [.. peer.GetSelectedPeers().Select(selected => selected.GetName())]);
	}

	[TestMethod]
	public void TheExpandCollapsePattern_ExpandsAndCollapsesTheRow_AndALeafOffersNone()
	{
		using ViewTestHost host = new(Tree());

		TreeListRowAutomationPeer src = RowPeers(host)[0];
		var expander = (IExpandCollapseProvider)src.GetPattern(PatternInterface.ExpandCollapse)!;

		expander.Expand();
		host.View.Refresh();

		Assert.AreEqual(5, host.Controller.RowCount);
		Assert.AreEqual(ExpandCollapseState.Expanded, expander.ExpandCollapseState);

		expander.Collapse();
		host.View.Refresh();

		Assert.AreEqual(3, host.Controller.RowCount);
		Assert.AreEqual(ExpandCollapseState.Collapsed, expander.ExpandCollapseState);

		Assert.IsNull(RowPeers(host)[2].GetPattern(PatternInterface.ExpandCollapse));
	}

	[TestMethod]
	public void ARowTheControllerSelects_ReadsAsSelectedThroughItsPeer()
	{
		using ViewTestHost host = new(Tree());

		TreeListRowAutomationPeer license = RowPeers(host)[2];

		host.Controller.SelectRow(2, InputModifiers.None);
		host.View.Refresh();

		Assert.IsTrue(((ISelectionItemProvider)license).IsSelected);
	}

	[TestMethod]
	public void TheCurrentRow_HasTheKeyboardFocus_OnlyWhileTheListHasIt()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SelectRow(1, InputModifiers.None);
		host.View.Refresh();

		TreeListRowAutomationPeer docs = RowPeers(host)[1];

		Assert.IsFalse(docs.HasKeyboardFocus(), "The list has no keyboard focus in a window that nobody activated.");
		Assert.IsTrue(docs.IsKeyboardFocusable());
	}

	[TestMethod]
	public void TheActionsOfARowPeer_InsideAHold_ActOnTheItemOfTheRow_NotOnTheLiveRowAtItsIndex()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		// The peer of the drawn C has the drawn index 4, where the live list holds the loading row of B.
		// The peers are read without pumping the dispatcher, because a layout pass of the pump draws the list again from the live rows.
		TreeListRowAutomationPeer peer = (UIElementAutomationPeer.CreatePeerForElement(host.View).GetChildren() ?? [])
			.OfType<TreeListRowAutomationPeer>()
			.Single(row => row.GetName() == "C");

		((ISelectionItemProvider)peer.GetPattern(PatternInterface.SelectionItem)!).Select();

		Assert.AreSequenceEqual(["C"], [.. host.Controller.SelectedKeys]);
	}
}
