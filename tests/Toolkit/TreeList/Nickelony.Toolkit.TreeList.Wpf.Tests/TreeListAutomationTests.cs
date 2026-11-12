using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Wpf.Tests;

/// <summary>Covers how the list reads to assistive technology: a tree whose rows are tree items with their selection and expand state.</summary>
[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class TreeListAutomationTests
{
	private static FakeViewNode[] Tree()
	{
		return [
			new FakeViewNode("src", new FakeViewNode("a.cs"), new FakeViewNode("b.cs")),
			new FakeViewNode("docs", new FakeViewNode("readme")),
			new FakeViewNode("license"),
		];
	}

	// The peer of the list hears of new rows on the dispatcher, so the children it kept are refreshed once the dispatcher ran.
	private static TreeListRowAutomationPeer[] RowPeers(ViewTestHost host)
	{
		DispatcherTestHelpers.PumpUntilIdle();
		return [.. UIElementAutomationPeer.CreatePeerForElement(host.View).GetChildren().OfType<TreeListRowAutomationPeer>()];
	}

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
	public void EachRowOnScreen_IsATreeItemWithItsNameLevelAndExpandState()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.ToggleRow(0);
		host.View.Refresh();

		TreeListRowAutomationPeer[] rows = RowPeers(host);

		CollectionAssert.AreEqual(new[] { "src", "a.cs", "b.cs", "docs", "license" }, rows.Select(row => row.GetName()).ToArray());
		CollectionAssert.AreEqual(new[] { "Level 1", "Level 2", "Level 2", "Level 1", "Level 1" }, rows.Select(row => row.GetItemStatus()).ToArray());

		Assert.IsTrue(rows.All(row => row.GetAutomationControlType() == AutomationControlType.TreeItem));

		CollectionAssert.AreEqual(
			new[] { ExpandCollapseState.Expanded, ExpandCollapseState.LeafNode, ExpandCollapseState.LeafNode, ExpandCollapseState.Collapsed, ExpandCollapseState.LeafNode },
			rows.Select(row => ((IExpandCollapseProvider)row).ExpandCollapseState).ToArray()
		);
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
		ISelectionItemProvider item = (ISelectionItemProvider)docs.GetPattern(PatternInterface.SelectionItem)!;

		Assert.IsFalse(item.IsSelected);

		item.Select();
		host.View.Refresh();

		CollectionAssert.AreEqual(new[] { "docs" }, host.Controller.SelectedKeys.ToArray());
		Assert.IsTrue(item.IsSelected);

		ISelectionItemProvider license = (ISelectionItemProvider)RowPeers(host)[2].GetPattern(PatternInterface.SelectionItem)!;

		license.AddToSelection();
		host.View.Refresh();

		CollectionAssert.AreEquivalent(new[] { "docs", "license" }, host.Controller.SelectedKeys.ToArray());

		license.RemoveFromSelection();
		host.View.Refresh();

		CollectionAssert.AreEqual(new[] { "docs" }, host.Controller.SelectedKeys.ToArray());
	}

	[TestMethod]
	public void TheSelectionPattern_OfTheList_ReturnsTheSelectedRows()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Control);

		host.View.Refresh();

		// A provider needs a window of the system to be handed out, so the test reads the peers that the selection pattern hands out.
		TreeListViewAutomationPeer peer = (TreeListViewAutomationPeer)UIElementAutomationPeer.CreatePeerForElement(host.View);

		CollectionAssert.AreEqual(new[] { "src", "license" }, peer.GetSelectedPeers().Select(selected => selected.GetName()).ToArray());
	}

	[TestMethod]
	public void TheExpandCollapsePattern_ExpandsAndCollapsesTheRow_AndALeafOffersNone()
	{
		using ViewTestHost host = new(Tree());

		TreeListRowAutomationPeer src = RowPeers(host)[0];
		IExpandCollapseProvider expander = (IExpandCollapseProvider)src.GetPattern(PatternInterface.ExpandCollapse)!;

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
	public void TheFocusedRow_HasTheKeyboardFocus_OnlyWhileTheListHasIt()
	{
		using ViewTestHost host = new(Tree());

		host.Controller.SelectRow(1, InputModifiers.None);
		host.View.Refresh();

		TreeListRowAutomationPeer docs = RowPeers(host)[1];

		Assert.IsFalse(docs.HasKeyboardFocus(), "The list has no keyboard focus in a window that nobody activated.");
		Assert.IsTrue(docs.IsKeyboardFocusable());
	}
}
