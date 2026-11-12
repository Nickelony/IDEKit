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

	private static HostWindow Show(ViewTestHost host)
	{
		HostWindow window = new() { Width = 400.0, Height = 300.0, Content = host.View };

		window.Show();
		host.View.Refresh();

		return window;
	}

	// Avalonia passes the panels between the list and its rows on as peers that no client reads, so the search looks through them.
	private static TreeListRowAutomationPeer[] RowPeers(ViewTestHost host)
	{
		List<TreeListRowAutomationPeer> rows = [];

		void Collect(AutomationPeer peer)
		{
			foreach (AutomationPeer child in peer.GetChildren())
			{
				if (child is TreeListRowAutomationPeer row)
					rows.Add(row);
				else
					Collect(child);
			}
		}

		Collect(ControlAutomationPeer.CreatePeerForElement(host.View));
		return [.. rows];
	}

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
	public void EachRowOnScreen_IsATreeItemWithItsNameLevelAndExpandState()
	{
		using ViewTestHost host = new(Tree());
		using HostWindow window = Show(host);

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
