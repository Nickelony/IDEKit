using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Automation.Provider;

namespace Nickelony.Toolkit.TreeList.Avalonia.Tests;

/// <summary>Covers how the list reads to assistive technology: a tree whose rows are tree items with their selection and expand state.</summary>
[TestClass]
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

	private static HostWindow Show(ViewTestHost host, double height = 300.0)
	{
		HostWindow window = new() { Width = 400.0, Height = height, Content = host.View };

		window.Show();
		host.View.Refresh();

		return window;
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

		CollectionAssert.AreEqual(new[] { "src", "a.cs", "b.cs", "docs", "license" }, rows.Select(row => row.GetName()).ToArray());
		Assert.IsTrue(rows.All(row => string.IsNullOrEmpty(row.GetItemStatus())), "The level is the nesting of the peers, not a text.");

		Assert.IsTrue(rows.All(row => row.GetAutomationControlType() == AutomationControlType.TreeItem));

		CollectionAssert.AreEqual(
			new[] { ExpandCollapseState.Expanded, ExpandCollapseState.LeafNode, ExpandCollapseState.LeafNode, ExpandCollapseState.Collapsed, ExpandCollapseState.LeafNode },
			rows.Select(row => ((IExpandCollapseProvider)row).ExpandCollapseState).ToArray()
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

		CollectionAssert.AreEqual(new[] { "src", "docs", "license" }, ChildNames(list));
		CollectionAssert.AreEqual(new[] { "a.cs", "b.cs" }, ChildNames(rows[0]));
		CollectionAssert.AreEqual(new[] { "readme" }, ChildNames(rows[3]));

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

		CollectionAssert.AreEqual(new[] { "src" }, ChildNames(list));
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

		CollectionAssert.AreEqual(new[] { "docs" }, host.Controller.SelectedKeys.ToArray());
		Assert.IsTrue(docs.IsSelected);

		ISelectionItemProvider license = RowPeers(host)[2];

		license.AddToSelection();
		host.View.Refresh();

		CollectionAssert.AreEquivalent(new[] { "docs", "license" }, host.Controller.SelectedKeys.ToArray());

		license.RemoveFromSelection();
		host.View.Refresh();

		CollectionAssert.AreEqual(new[] { "docs" }, host.Controller.SelectedKeys.ToArray());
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

		ISelectionProvider selection = (ISelectionProvider)ControlAutomationPeer.CreatePeerForElement(host.View);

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

		CollectionAssert.Contains(changes, ExpandCollapsePatternIdentifiers.ExpandCollapseStateProperty);
		CollectionAssert.Contains(changes, SelectionItemPatternIdentifiers.IsSelectedProperty);
	}
}
