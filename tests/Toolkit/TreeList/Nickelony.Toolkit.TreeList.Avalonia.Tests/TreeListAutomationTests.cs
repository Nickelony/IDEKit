using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

/// <summary>
/// Covers how the list reads to assistive technology: a tree whose rows are tree items with their selection
/// and expand state.
/// </summary>
[TestClass]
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

	private static HostWindow Show(ViewTestHost host, double height = 300.0)
	{
		host.Resize(width: 400.0, height);
		return host.Window;
	}

	// The rows come in the order of the list, a row before the rows that nest under it.
	private static TreeListRowAutomationPeer[] RowPeers(ViewTestHost host)
	{
		List<TreeListRowAutomationPeer> rows = [];

		void Collect(AutomationPeer parent)
		{
			foreach (TreeListRowAutomationPeer row in parent.GetChildren().OfType<TreeListRowAutomationPeer>())
			{
				rows.Add(row);
				Collect(row);
			}
		}

		Collect(ControlAutomationPeer.CreatePeerForElement(host.View));
		return [.. rows];
	}

	private static string[] ChildNames(AutomationPeer peer) =>
		[.. peer.GetChildren().OfType<TreeListRowAutomationPeer>().Select(child => child.GetName())];

	[TestMethod]
	public void TheList_IsATreeThatNamesItself_AndOffersTheSelectionPattern()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		AutomationPeer peer = ControlAutomationPeer.CreatePeerForElement(host.View);

		Assert.AreEqual(AutomationControlType.Tree, peer.GetAutomationControlType());
		Assert.AreEqual("Tree list", peer.GetName());
		Assert.IsInstanceOfType<ISelectionProvider>(peer);
		Assert.IsTrue(((ISelectionProvider)peer).CanSelectMultiple);
	}

	[TestMethod]
	public void EachRowOnScreen_IsATreeItemWithItsNameAndExpandState_AndStatesNoLevel()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		host.Controller.ToggleRow(0);
		host.View.Refresh();

		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.AreSequenceEqual(["src", "a.cs", "b.cs", "docs", "license"], [.. rows.Select(row => row.GetName())]);
		Assert.IsTrue(rows.All(row => string.IsNullOrEmpty(row.GetItemStatus())), "The level is the nesting of the peers, not a text.");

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
		using HostWindow window = Show(host);

		host.Controller.ToggleRow(0);
		host.Controller.ToggleRow(3);

		host.View.Refresh();

		AutomationPeer list = ControlAutomationPeer.CreatePeerForElement(host.View);
		TreeListRowAutomationPeer[] rows = RowPeers(host);

		Assert.AreSequenceEqual(["src", "docs", "license"], ChildNames(list));
		Assert.AreSequenceEqual(["a.cs", "b.cs"], ChildNames(rows[0]));
		Assert.AreSequenceEqual(["readme"], ChildNames(rows[3]));

		Assert.IsEmpty(rows[1].GetChildren());

		Assert.AreSame(rows[0], rows[1].GetParent());
		Assert.AreSame(rows[0], rows[2].GetParent());
		Assert.AreSame(rows[3], rows[4].GetParent());
		Assert.AreSame(list, rows[0].GetParent());
	}

	[TestMethod]
	public void ARowWhoseParentScrolledOutOfView_StaysUnderTheList()
	{
		FakeViewNode[] folders = [new("src", [.. Enumerable.Range(0, 12).Select(index => new FakeViewNode($"file{index}"))])];

		using ViewTestHost host = new(folders);
		using HostWindow window = Show(host, height: 110.0);

		host.Controller.ToggleRow(0);
		host.View.HandleWheel(2);
		host.View.Refresh();

		AutomationPeer list = ControlAutomationPeer.CreatePeerForElement(host.View);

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
		using HostWindow window = Show(host, height: 110.0);

		host.Controller.ToggleRow(0);
		host.View.HandleWheel(2);
		host.View.Refresh();

		AutomationPeer list = ControlAutomationPeer.CreatePeerForElement(host.View);

		Assert.IsFalse(ChildNames(list).Contains("src"));

		host.View.HandleWheel(-2);
		host.View.Refresh();

		Assert.AreSequenceEqual(["src"], ChildNames(list));
		Assert.IsTrue(ChildNames(RowPeers(host)[0]).Contains("file0"));
	}

	[TestMethod]
	public void AnElementThatShowsNoRow_IsNoPartOfWhatAssistiveTechnologyReads()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		TreeListRowElement spare = new(host.View);

		Assert.IsFalse(ControlAutomationPeer.CreatePeerForElement(spare).IsControlElement());
		Assert.AreEqual(3, RowPeers(host).Length);
	}

	[TestMethod]
	public void TheSelectionItemPattern_ReportsAndChangesTheSelection()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		ISelectionItemProvider docs = RowPeers(host)[1];

		Assert.IsFalse(docs.IsSelected);

		docs.Select();
		host.View.Refresh();

		Assert.AreSequenceEqual(["docs"], [.. host.Controller.SelectedKeys]);
		Assert.IsTrue(docs.IsSelected);

		ISelectionItemProvider license = RowPeers(host)[2];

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
		Assert.AreSame((object)ControlAutomationPeer.CreatePeerForElement(host.View), docs.SelectionContainer);
	}

	[TestMethod]
	public void TheSelectionPattern_OfTheList_ReturnsTheSelectedRows()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		host.Controller.SelectRow(0, InputModifiers.None);
		host.Controller.SelectRow(2, InputModifiers.Control);

		host.View.Refresh();

		var selection = (ISelectionProvider)ControlAutomationPeer.CreatePeerForElement(host.View);

		Assert.HasCount(2, selection.GetSelection());
	}

	[TestMethod]
	public void TheExpandCollapsePattern_ExpandsAndCollapsesTheRow()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		IExpandCollapseProvider src = RowPeers(host)[0];

		src.Expand();
		host.View.Refresh();

		Assert.AreEqual(5, host.Controller.RowCount);
		Assert.AreEqual(ExpandCollapseState.Expanded, src.ExpandCollapseState);

		src.Collapse();
		host.View.Refresh();

		Assert.AreEqual(3, host.Controller.RowCount);
		Assert.AreEqual(ExpandCollapseState.Collapsed, src.ExpandCollapseState);
	}

	[TestMethod]
	public void ANewRow_RaisesTheChangeOfTheNameAndTheExpandStateOfItsElement()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

		TreeListRowAutomationPeer first = RowPeers(host)[0];
		List<AutomationProperty> changes = [];

		first.PropertyChanged += (_, e) => changes.Add(e.Property);

		host.Controller.ToggleRow(0);
		host.View.Refresh();
		host.Controller.SelectRow(0, InputModifiers.None);
		host.View.Refresh();

		Assert.Contains(ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty, changes);
		Assert.Contains(SelectionItemPatternIdentifiers.IsSelectedProperty, changes);
	}

	// The next peer a client reaches from a peer: the sibling after it among the children of its parent, as the Windows provider of Avalonia navigates.
	private static AutomationPeer? NextSibling(AutomationPeer peer)
	{
		IReadOnlyList<AutomationPeer> siblings = peer.GetParent()?.GetChildren() ?? [];
		int index = -1;

		for (int position = 0; position < siblings.Count; position++)
		{
			if (ReferenceEquals(siblings[position], peer))
				index = position;
		}

		return index >= 0 && index + 1 < siblings.Count ? siblings[index + 1] : null;
	}

	// Walks the peers the way a client does, from the first child along the sibling links, and returns the peers it reached in order.
	private static List<AutomationPeer> WalkLikeAClient(AutomationPeer list)
	{
		List<AutomationPeer> visited = [];

		void Walk(AutomationPeer peer)
		{
			Assert.IsLessThan(200, visited.Count, "The walk does not end.");

			visited.Add(peer);

			IReadOnlyList<AutomationPeer> children = peer.GetChildren();

			foreach (AutomationPeer child in children)
				Assert.AreSame(peer, child.GetParent(), $"The parent of '{child.GetName()}' ({child.GetClassName()}) is not the peer that lists it.");

			AutomationPeer? sibling = children.Count > 0 ? children[0] : null;

			while (sibling is not null)
			{
				Walk(sibling);
				sibling = NextSibling(sibling);
			}
		}

		Walk(list);

		Assert.AreEqual(visited.Count, visited.Distinct().Count(), "A peer is reached twice.");
		return visited;
	}

	[TestMethod]
	public void WalkingTheTree_WithTheFilterOpenShowingRowsAndAScrollBar_ReachesEveryPeerOnceAndEnds()
	{
		FakeViewNode[] files = [.. Enumerable.Range(0, 30).Select(index => new FakeViewNode($"file{index}"))];

		using ViewTestHost host = new(files, height: 110.0);
		using HostWindow window = Show(host, height: 110.0);

		host.Controller.SetFilterText("file");
		host.UpdateLayout();
		host.View.Refresh();

		List<AutomationPeer> visited = WalkLikeAClient(ControlAutomationPeer.CreatePeerForElement(host.View));

		Assert.IsTrue(visited.Any(peer => peer.GetName() == "Filter"), "The open filter box is no part of the list.");

		Assert.IsTrue(
			visited.Any(peer => peer.GetAutomationControlType() == AutomationControlType.ScrollBar),
			"The scroll bar is no part of the list."
		);

		Assert.IsTrue(visited.Count(peer => peer is TreeListRowAutomationPeer) > 3);
	}

	[TestMethod]
	public void TheFilterBox_JoinsAndLeavesTheChildrenOfTheList_WithoutAChangeOfTheRows()
	{
		using ViewTestHost host = new(Tree(), height: 220.0);
		using HostWindow window = Show(host, height: 220.0);

		AutomationPeer list = ControlAutomationPeer.CreatePeerForElement(host.View);

		Assert.IsFalse(list.GetChildren().Any(child => child.GetName() == "Filter"));

		host.Controller.BeginFilter();
		host.UpdateLayout();
		host.View.Refresh();

		Assert.AreEqual(3, host.Controller.RowCount);
		Assert.IsTrue(list.GetChildren().Any(child => child.GetName() == "Filter"));

		host.Controller.ClearFilter();
		host.UpdateLayout();
		host.View.Refresh();

		Assert.IsFalse(list.GetChildren().Any(child => child.GetName() == "Filter"));
	}

	[TestMethod]
	public void WalkingTheTree_WithTheRenameBoxOpen_ReachesEveryPeerOnceAndEnds()
	{
		using ViewTestHost host = new(Tree(), height: 220.0);
		using HostWindow window = Show(host, height: 220.0);

		host.Press(0);
		host.Release(0);

		Assert.IsTrue(host.View.HandleKey(new TreeListKeyInput(TreeListKeyKind.Rename, Text: null, InputModifiers.None)));

		host.UpdateLayout();
		host.View.Refresh();

		List<AutomationPeer> visited = WalkLikeAClient(ControlAutomationPeer.CreatePeerForElement(host.View));

		Assert.IsTrue(visited.OfType<TreeListRowAutomationPeer>().Count() >= 3);

		Assert.IsTrue(
			visited.Any(peer => peer.GetAutomationControlType() == AutomationControlType.Edit),
			"The open rename box is no part of the list."
		);
	}

	[TestMethod]
	public void TheActionsOfARowPeer_InsideAHold_ActOnTheItemOfTheRow_NotOnTheLiveRowAtItsIndex()
	{
		var source = new GatedViewSource();
		using ViewTestHost host = GatedViewSource.CreateHeldHost(source);

		// The peer of the drawn C has the drawn index 4, where the live list holds the loading row of B.
		ISelectionItemProvider peer = RowPeers(host).Single(row => row.GetName() == "C");

		peer.Select();

		Assert.AreSequenceEqual(["C"], [.. host.Controller.SelectedKeys]);
	}
}
