using System.ComponentModel;
using System.Windows;
using System.Windows.Controls;
using AvalonDock.Layout;
using Nickelony.Testing;

namespace Nickelony.CodeKit.Documents.Views.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
public sealed class AvalonDockPanelRelationTests
{
	private static DockedPanel Panel(
		string id,
		DockedPanelSide side = DockedPanelSide.Left,
		string? anchorId = null,
		DockedPanelRelationKind relation = DockedPanelRelationKind.Below,
		double size = 250,
		double minHeight = 0
	)
	{
		return new()
		{
			Id = id,
			Title = id,
			Content = new TextBlock { Text = id },
			Side = side,
			AnchorId = anchorId,
			Relation = relation,
			Size = size,
			MinHeight = minHeight,
		};
	}

	private static LayoutAnchorable AnchorableOf(AvalonDockTestHost scene, string id) =>
		scene.Root.Descendents().OfType<LayoutAnchorable>().Single(anchorable => anchorable.ContentId == id);

	private static LayoutAnchorablePane PaneOf(AvalonDockTestHost scene, string id) =>
		Assert.IsInstanceOfType<LayoutAnchorablePane>(AnchorableOf(scene, id).Parent);

	[TestMethod]
	public async Task APanelBelowADockedPanel_StandsInTheSameColumn_UnderIt()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));

		AvalonDockTestHost.Settle();

		LayoutAnchorablePane explorer = PaneOf(scene, "explorer");
		LayoutAnchorablePane outline = PaneOf(scene, "outline");

		LayoutPanel column = Assert.IsInstanceOfType<LayoutPanel>(explorer.Parent);

		Assert.AreSame(column, outline.Parent);
		Assert.AreEqual(Orientation.Vertical, column.Orientation);
		Assert.AreSequenceEqual([explorer, outline], column.Children);
		Assert.AreSame(scene.Root.RootPanel, column.Parent);
		Assert.AreEqual(0, scene.Root.RootPanel.IndexOfChild(column), "The column keeps the place of the pane it replaced.");
		Assert.AreEqual(new GridLength(250), column.DockWidth);
	}

	[TestMethod]
	public async Task APanelAboveADockedPanel_StandsInTheSameColumn_OverIt()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Above));

		AvalonDockTestHost.Settle();

		LayoutPanel column = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "explorer").Parent);

		Assert.AreSequenceEqual([PaneOf(scene, "outline"), PaneOf(scene, "explorer")], column.Children);
	}

	[TestMethod]
	public async Task ThreePanelsBelowEachOther_ShareOneColumnInOrder()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("a"));
		scene.Presenter.AddPanel(Panel("b", anchorId: "a"));
		scene.Presenter.AddPanel(Panel("c", anchorId: "b"));

		AvalonDockTestHost.Settle();

		LayoutPanel column = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "a").Parent);

		Assert.AreSequenceEqual([PaneOf(scene, "a"), PaneOf(scene, "b"), PaneOf(scene, "c")], column.Children);
	}

	[TestMethod]
	public async Task APanelRightOrLeftOfADockedPanel_StandsInTheRowOfTheFrame()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("right", anchorId: "explorer", relation: DockedPanelRelationKind.Right));
		scene.Presenter.AddPanel(Panel("left", anchorId: "explorer", relation: DockedPanelRelationKind.Left));

		AvalonDockTestHost.Settle();

		LayoutPanel root = scene.Root.RootPanel;

		Assert.AreEqual(Orientation.Horizontal, root.Orientation);
		Assert.AreEqual(0, root.IndexOfChild(PaneOf(scene, "left")));
		Assert.AreEqual(1, root.IndexOfChild(PaneOf(scene, "explorer")));
		Assert.AreEqual(2, root.IndexOfChild(PaneOf(scene, "right")));
	}

	[TestMethod]
	public async Task APanelBelowABottomPanel_StandsInTheColumnUnderThePanelOfTheEditor()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel("errors", anchorId: "output", relation: DockedPanelRelationKind.Below));

		AvalonDockTestHost.Settle();

		LayoutPanel center = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "output").Parent);

		Assert.AreEqual(Orientation.Vertical, center.Orientation);
		Assert.AreEqual(center.IndexOfChild(PaneOf(scene, "output")) + 1, center.IndexOfChild(PaneOf(scene, "errors")));
	}

	[TestMethod]
	public async Task APanelRightOfABottomPanel_SharesTheRowOfTheBottomPane()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel("errors", anchorId: "output", relation: DockedPanelRelationKind.Right));

		AvalonDockTestHost.Settle();

		LayoutPanel row = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "output").Parent);

		Assert.AreEqual(Orientation.Horizontal, row.Orientation);
		Assert.AreSequenceEqual([PaneOf(scene, "output"), PaneOf(scene, "errors")], row.Children);
	}

	[TestMethod]
	public async Task APanelBesideAnAnchorInARowOrColumnThatRunsItsWay_KeepsItsSize()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel(id: "right", anchorId: "explorer", relation: DockedPanelRelationKind.Right, size: 111));
		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel(id: "errors", anchorId: "output", relation: DockedPanelRelationKind.Below, size: 55));

		AvalonDockTestHost.Settle();

		Assert.AreEqual(new GridLength(111), PaneOf(scene, "right").DockWidth);
		Assert.AreEqual(new GridLength(55), PaneOf(scene, "errors").DockHeight);
	}

	[TestMethod]
	public async Task ATabbedPanel_JoinsThePaneOfItsAnchor_WhateverItsOwnSide()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel(id: "errors", side: DockedPanelSide.Left, anchorId: "output", relation: DockedPanelRelationKind.TabbedWith));

		Assert.AreSame(PaneOf(scene, "output"), PaneOf(scene, "errors"));
	}

	[TestMethod]
	public async Task APanelWhoseAnchorIsAbsent_StandsOnItsSide()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel(id: "output", side: DockedPanelSide.Bottom, anchorId: "missing", relation: DockedPanelRelationKind.Below));
		AvalonDockTestHost.Settle();

		LayoutPanel center = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "output").Parent);

		Assert.AreEqual(Orientation.Vertical, center.Orientation);
	}

	[TestMethod]
	public async Task APanelBelowAnAutoHiddenPanel_HidesInAGroupOfItsOwnAfterIt()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		AnchorableOf(scene, "explorer").ToggleAutoHide();
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));
		AvalonDockTestHost.Settle();

		LayoutAnchorable explorer = AnchorableOf(scene, "explorer");
		LayoutAnchorable outline = AnchorableOf(scene, "outline");

		LayoutAnchorGroup explorerGroup = Assert.IsInstanceOfType<LayoutAnchorGroup>(explorer.Parent);
		LayoutAnchorGroup outlineGroup = Assert.IsInstanceOfType<LayoutAnchorGroup>(outline.Parent);

		Assert.IsTrue(outline.IsAutoHidden);
		Assert.AreNotSame(explorerGroup, outlineGroup);
		Assert.AreSame(explorerGroup.Parent, outlineGroup.Parent);

		LayoutAnchorSide side = Assert.IsInstanceOfType<LayoutAnchorSide>(explorerGroup.Parent);

		Assert.AreEqual(side.IndexOfChild(explorerGroup) + 1, side.IndexOfChild(outlineGroup));
	}

	[TestMethod]
	public async Task APanelAboveAnAutoHiddenPanel_HidesInAGroupOfItsOwnBeforeIt()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		AnchorableOf(scene, "explorer").ToggleAutoHide();
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Above));

		LayoutAnchorGroup explorerGroup = Assert.IsInstanceOfType<LayoutAnchorGroup>(AnchorableOf(scene, "explorer").Parent);
		LayoutAnchorGroup outlineGroup = Assert.IsInstanceOfType<LayoutAnchorGroup>(AnchorableOf(scene, "outline").Parent);

		LayoutAnchorSide side = Assert.IsInstanceOfType<LayoutAnchorSide>(explorerGroup.Parent);

		Assert.AreEqual(side.IndexOfChild(outlineGroup) + 1, side.IndexOfChild(explorerGroup));
	}

	[TestMethod]
	public async Task ATabbedPanelOfAnAutoHiddenPanel_HidesInTheGroupOfTheAnchor()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		AnchorableOf(scene, "explorer").ToggleAutoHide();
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.TabbedWith));

		LayoutAnchorable outline = AnchorableOf(scene, "outline");

		Assert.IsTrue(outline.IsAutoHidden);
		Assert.AreSame(AnchorableOf(scene, "explorer").Parent, outline.Parent);
	}

	[TestMethod]
	public async Task APanelBelowAHiddenPanel_StandsBelowThePaneThatStillHoldsItsNeighbor()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("search"));

		scene.Presenter.HidePanel("explorer");
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));
		AvalonDockTestHost.Settle();

		LayoutPanel column = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "search").Parent);

		Assert.AreSequenceEqual([PaneOf(scene, "search"), PaneOf(scene, "outline")], column.Children);
	}

	[TestMethod]
	public async Task APanelBelowAHiddenPanelThatLeftNoPane_StandsOnItsSide()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.HidePanel("explorer");
		scene.Presenter.AddPanel(Panel(id: "outline", side: DockedPanelSide.Bottom, anchorId: "explorer", relation: DockedPanelRelationKind.Below));
		AvalonDockTestHost.Settle();

		_ = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "outline").Parent);

		Assert.IsFalse(scene.Presenter.IsPanelVisible("explorer"));
		Assert.IsTrue(scene.Presenter.IsPanelVisible("outline"));
	}

	[TestMethod]
	[TestCategory(TestCategories.InteractiveWindow)]
	public async Task APanelBelowAFloatingPanel_StandsOnItsSide_AndATabbedOneJoinsTheFloatingPane()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		scene.Presenter.AddPanel(Panel("explorer"));
		AnchorableOf(scene, "explorer").Float();
		AvalonDockTestHost.Settle();

		scene.Presenter.AddPanel(Panel(id: "outline", side: DockedPanelSide.Bottom, anchorId: "explorer", relation: DockedPanelRelationKind.Below));
		scene.Presenter.AddPanel(Panel(id: "search", side: DockedPanelSide.Bottom, anchorId: "explorer", relation: DockedPanelRelationKind.TabbedWith));

		AvalonDockTestHost.Settle();

		_ = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(scene, "outline").Parent);

		Assert.AreSame(PaneOf(scene, "explorer"), PaneOf(scene, "search"));
		Assert.IsNotNull(PaneOf(scene, "search").FindParent<LayoutFloatingWindow>());
	}

	[TestMethod]
	public async Task ARelativePanel_GetsTheMinimumHeightOfItsPane()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", minHeight: 60));

		Assert.AreEqual(60, PaneOf(scene, "outline").DockMinHeight);
	}

	[TestMethod]
	public async Task ARestoredLayout_PlacesAPanelThatItLacks_BesideItsAnchor()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost(show: false);

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));

		other.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		LayoutPanel column = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(other, "explorer").Parent);

		Assert.AreSequenceEqual([PaneOf(other, "explorer"), PaneOf(other, "outline")], column.Children);
	}

	[TestMethod]
	public async Task ARestoredLayout_KeepsTheSavedPlaceOfARelativePanel()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost(show: false);

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.AddPanel(Panel("outline", DockedPanelSide.Right));

		other.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		LayoutPanel column = Assert.IsInstanceOfType<LayoutPanel>(PaneOf(other, "explorer").Parent);

		Assert.AreSequenceEqual([PaneOf(other, "explorer"), PaneOf(other, "outline")], column.Children);
	}

	[TestMethod]
	[DataRow(DockedPanelRelationKind.Below, Orientation.Horizontal)]
	[DataRow(DockedPanelRelationKind.Below, Orientation.Vertical)]
	[DataRow(DockedPanelRelationKind.Above, Orientation.Horizontal)]
	[DataRow(DockedPanelRelationKind.Above, Orientation.Vertical)]
	[DataRow(DockedPanelRelationKind.Left, Orientation.Horizontal)]
	[DataRow(DockedPanelRelationKind.Left, Orientation.Vertical)]
	[DataRow(DockedPanelRelationKind.Right, Orientation.Horizontal)]
	[DataRow(DockedPanelRelationKind.Right, Orientation.Vertical)]
	public async Task APanelBesideAnAnchorInAPaneGroup_StandsBesideIt_AndNoPanelLeavesTheLayout(
		DockedPanelRelationKind relation,
		Orientation groupOrientation
	)
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("neighbor"));

		LayoutAnchorablePaneGroup group = DockBeside(scene, anchorId: "explorer", moved: "neighbor", orientation: groupOrientation);

		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: relation));
		AvalonDockTestHost.Settle();

		LayoutAnchorablePane explorer = PaneOf(scene, "explorer");
		LayoutAnchorablePane neighbor = PaneOf(scene, "neighbor");
		LayoutAnchorablePane outline = PaneOf(scene, "outline");

		bool isVertical = relation is DockedPanelRelationKind.Below or DockedPanelRelationKind.Above;
		bool isAfter = relation is DockedPanelRelationKind.Below or DockedPanelRelationKind.Right;

		Assert.AreSame(group.Parent, scene.Root.RootPanel, "The group keeps its place in the frame.");
		Assert.IsTrue(group.Children.Contains(neighbor), "The pane that the user docked stays where it was.");

		if (isVertical == (groupOrientation == Orientation.Vertical))
		{
			Assert.AreSame(group, outline.Parent);
			Assert.AreEqual(group.IndexOfChild(explorer) + (isAfter ? 1 : -1), group.IndexOfChild(outline));

			return;
		}

		LayoutAnchorablePaneGroup nested = Assert.IsInstanceOfType<LayoutAnchorablePaneGroup>(explorer.Parent);

		Assert.AreSame(group, nested.Parent);
		Assert.AreEqual(isVertical ? Orientation.Vertical : Orientation.Horizontal, nested.Orientation);
		Assert.AreSequenceEqual(isAfter ? [explorer, outline] : [outline, explorer], nested.Children);
		Assert.IsTrue(group.Children.Contains(neighbor));
	}

	[TestMethod]
	public async Task ATabbedPanelOfAnAnchorInAPaneGroup_JoinsThePaneOfTheAnchor()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("neighbor"));

		_ = DockBeside(scene, anchorId: "explorer", moved: "neighbor", orientation: Orientation.Horizontal);

		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.TabbedWith));
		AvalonDockTestHost.Settle();

		Assert.AreSame(PaneOf(scene, "explorer"), PaneOf(scene, "outline"));
		Assert.AreNotSame(PaneOf(scene, "explorer"), PaneOf(scene, "neighbor"));
	}

	[TestMethod]
	public async Task ARestoredLayout_PlacesAPanelThatItLacks_BesideAnAnchorInAPaneGroup()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("neighbor"));

		_ = DockBeside(scene, anchorId: "explorer", moved: "neighbor", orientation: Orientation.Horizontal);

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost(show: false);

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.AddPanel(Panel("neighbor"));
		other.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));

		other.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		LayoutAnchorablePaneGroup nested = Assert.IsInstanceOfType<LayoutAnchorablePaneGroup>(PaneOf(other, "outline").Parent);

		Assert.AreSame(nested, PaneOf(other, "explorer").Parent);
		Assert.AreEqual(Orientation.Vertical, nested.Orientation);
		Assert.IsNotNull(PaneOf(other, "neighbor").Parent);
	}

	[TestMethod]
	public async Task ASidePanel_NeverJoinsThePaneOfAPanelThatStandsByItsAnchor()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel("problems", anchorId: "output", relation: DockedPanelRelationKind.Below));
		scene.Presenter.AddPanel(Panel("outline", DockedPanelSide.Left));

		AvalonDockTestHost.Settle();

		LayoutAnchorablePane outline = PaneOf(scene, "outline");

		Assert.AreNotSame(PaneOf(scene, "problems"), outline);
		Assert.AreNotSame(PaneOf(scene, "output"), outline);
		Assert.AreSame(scene.Root.RootPanel, outline.Parent);
		Assert.AreEqual(0, scene.Root.RootPanel.IndexOfChild(outline), "The panel stands on the left edge.");
	}

	[TestMethod]
	public async Task ASidePanel_StillJoinsThePaneOfAnotherPanelOnItsSide()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("outline"));

		Assert.AreSame(PaneOf(scene, "explorer"), PaneOf(scene, "outline"));
	}

	[TestMethod]
	public async Task PanelsPlacedOneByOneBesideAnAnchorInAPaneGroup_NestGroupsOfAlternatingOrientation_AndNoGroupHoldsOnePane()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("neighbor"));

		_ = DockBeside(scene, anchorId: "explorer", moved: "neighbor", orientation: Orientation.Horizontal);

		// Each panel stands beside the one that the previous placement made, so every step needs a group of the other orientation.
		scene.Presenter.AddPanel(Panel("outline", anchorId: "explorer", relation: DockedPanelRelationKind.Below));
		scene.Presenter.AddPanel(Panel("problems", anchorId: "outline", relation: DockedPanelRelationKind.Right));
		scene.Presenter.AddPanel(Panel("calls", anchorId: "problems", relation: DockedPanelRelationKind.Below));
		AvalonDockTestHost.Settle();

		LayoutAnchorablePaneGroup[] groups = [.. scene.Root.Descendents().OfType<LayoutAnchorablePaneGroup>()];

		Assert.HasCount(4, groups, "The first group and one for each of the three placements.");
		Assert.AreEqual(5, scene.Root.Descendents().OfType<LayoutAnchorablePane>().Count(), "No panel leaves the layout.");

		foreach (LayoutAnchorablePaneGroup group in groups)
		{
			Assert.IsGreaterThanOrEqualTo(2, group.ChildrenCount, "A group of one child is a level that holds nothing.");

			if (group.Parent is LayoutAnchorablePaneGroup outer)
				Assert.AreNotEqual(outer.Orientation, group.Orientation, "A group inside a group of the same orientation is one level too many.");
		}
	}

	// Makes what the drop target of AvalonDock makes when the user docks a panel beside another one: a pane group that holds the pane of the anchor and a pane
	// of the moved panel.
	private static LayoutAnchorablePaneGroup DockBeside(AvalonDockTestHost scene, string anchorId, string moved, Orientation orientation)
	{
		LayoutAnchorable movedPanel = AnchorableOf(scene, moved);
		LayoutAnchorablePane anchorPane = PaneOf(scene, anchorId);
		LayoutPanel parent = Assert.IsInstanceOfType<LayoutPanel>(anchorPane.Parent);

		_ = anchorPane.Children.Remove(movedPanel);

		var group = new LayoutAnchorablePaneGroup { Orientation = orientation, DockWidth = anchorPane.DockWidth, DockHeight = anchorPane.DockHeight };

		parent.ReplaceChild(anchorPane, group);

		group.Children.Add(anchorPane);
		group.Children.Add(new LayoutAnchorablePane(movedPanel));

		return group;
	}

	[TestMethod]
	public async Task APanelThatIsItsOwnAnchor_OrHasAnUnknownRelation_IsRefused()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		_ = Assert.Throws<ArgumentException>(() => scene.Presenter.AddPanel(Panel("explorer", anchorId: "explorer")));
		_ = Assert.ThrowsExactly<InvalidEnumArgumentException>(() => scene.Presenter.AddPanel(Panel("outline", relation: (DockedPanelRelationKind)9)));

		Assert.IsFalse(scene.Presenter.IsPanelVisible("explorer"));
		Assert.IsFalse(scene.Presenter.IsPanelVisible("outline"));
	}
}
