using System.Windows.Controls;
using AvalonDock.Controls;
using AvalonDock.Layout;
using Nickelony.Testing;
using Nickelony.Toolkit.EditorGroups;

namespace Nickelony.Toolkit.Docking.AvalonDock.Wpf.Tests;

[STATestClass]
[TestCategory(TestCategories.InteractiveWindow)]
public sealed class AvalonDockPanelLayoutTests
{
	private static DockedPanel Panel(string id, DockedPanelSide side = DockedPanelSide.Left, double minWidth = 0, double minHeight = 0)
	{
		return new()
		{
			Id = id,
			Title = id,
			Content = new TextBlock { Text = id },
			Side = side,
			MinWidth = minWidth,
			MinHeight = minHeight,
		};
	}

	private static LayoutAnchorable AnchorableOf(AvalonDockTestHost scene, string id) =>
		scene.Root.Descendents().OfType<LayoutAnchorable>().Single(anchorable => anchorable.ContentId == id);

	// Names the children of a panel in order: the id of the panel that a pane holds first, the empty text for the editor area,
	// and the name of the type for anything else.
	private static string[] FrameOf(LayoutPanel panel)
	{
		return
		[
			.. panel.Children.Select(child =>
				child switch
				{
					LayoutAnchorablePane pane => ((LayoutAnchorable)pane.Children[0]).ContentId,
					LayoutDocumentPaneGroup => string.Empty,
					LayoutPanel nested when nested.Descendents().OfType<LayoutDocumentPaneGroup>().Any() => string.Empty,
					_ => child.GetType().Name,
				}
			),
		];
	}

	[TestMethod]
	public async Task APanel_StandsOnItsSide_AndKeepsItsContent()
	{
		await using var scene = new AvalonDockTestHost();

		DockedPanel explorer = Panel("explorer");
		DockedPanel output = Panel("output", DockedPanelSide.Bottom);

		scene.Presenter.AddPanel(explorer);
		scene.Presenter.AddPanel(output);

		AvalonDockTestHost.Settle();

		LayoutAnchorable left = AnchorableOf(scene, "explorer");
		LayoutAnchorable bottom = AnchorableOf(scene, "output");

		Assert.AreSame(explorer.Content, left.Content);
		Assert.IsInstanceOfType<LayoutAnchorablePane>(left.Parent);
		Assert.AreSame(scene.Root.RootPanel, left.Parent!.Parent);
		Assert.AreEqual(0, scene.Root.RootPanel.IndexOfChild(left.Parent));
		Assert.IsFalse(left.CanDockAsTabbedDocument);

		LayoutPanel center = Assert.IsInstanceOfType<LayoutPanel>(bottom.Parent!.Parent);

		Assert.AreEqual(Orientation.Vertical, center.Orientation);
	}

	[TestMethod]
	public async Task ByDefault_TheBottomPaneStandsUnderTheEditorColumnOnly()
	{
		Assert.IsFalse(EditorAvalonDockPresenterOptions.Default.SpanBottomFullWidth);

		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel("inspector", DockedPanelSide.Right));

		Assert.AreEqual(Orientation.Horizontal, scene.Root.RootPanel.Orientation);
		Assert.AreSequenceEqual(["explorer", "", "inspector"], FrameOf(scene.Root.RootPanel));

		LayoutPanel center = Assert.IsInstanceOfType<LayoutPanel>(scene.Root.RootPanel.Children[1]);

		Assert.AreEqual(Orientation.Vertical, center.Orientation);
		Assert.AreSequenceEqual(["", "output"], FrameOf(center));
	}

	[TestMethod]
	public async Task WithSpanBottomFullWidth_TheBottomPaneStandsUnderTheLeftEditorAndRightPanes()
	{
		await using var scene = new AvalonDockTestHost(show: false, options: new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true });

		DockedPanel output = Panel("output", DockedPanelSide.Bottom);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(output);
		scene.Presenter.AddPanel(Panel("inspector", DockedPanelSide.Right));

		LayoutPanel root = scene.Root.RootPanel;

		Assert.AreEqual(Orientation.Vertical, root.Orientation);
		Assert.AreEqual(2, root.ChildrenCount);

		LayoutPanel row = Assert.IsInstanceOfType<LayoutPanel>(root.Children[0]);

		Assert.AreEqual(Orientation.Horizontal, row.Orientation);
		Assert.AreSequenceEqual(["explorer", "", "inspector"], FrameOf(row));
		Assert.AreSequenceEqual(["", "output"], FrameOf(root));
		Assert.AreSame(output.Content, AnchorableOf(scene, "output").Content);
		Assert.AreSame(row, scene.Root.Descendents().OfType<LayoutDocumentPaneGroup>().Single().Parent);
	}

	[TestMethod]
	public async Task WithSpanBottomFullWidth_AFrameWithNoBottomPanelIsTheOrdinaryRow()
	{
		await using var scene = new AvalonDockTestHost(show: false, options: new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true });

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("inspector", DockedPanelSide.Right));

		Assert.AreEqual(Orientation.Horizontal, scene.Root.RootPanel.Orientation);
		Assert.AreSequenceEqual(["explorer", "", "inspector"], FrameOf(scene.Root.RootPanel));
	}

	[TestMethod]
	public async Task WithSpanBottomFullWidth_APanelAddedLaterStillStandsInTheRowOrUnderIt()
	{
		await using var scene = new AvalonDockTestHost(show: false, options: new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true });

		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("inspector", DockedPanelSide.Right));
		scene.Presenter.AddPanel(Panel("problems", DockedPanelSide.Bottom));

		LayoutPanel root = scene.Root.RootPanel;
		LayoutPanel row = Assert.IsInstanceOfType<LayoutPanel>(root.Children[0]);

		Assert.AreEqual(Orientation.Vertical, root.Orientation);
		Assert.AreSequenceEqual(["explorer", "", "inspector"], FrameOf(row));
		Assert.AreSame(AnchorableOf(scene, "output").Parent, AnchorableOf(scene, "problems").Parent, "A second bottom panel is a tab of the bottom pane.");
		Assert.AreEqual(2, root.ChildrenCount);
	}

	[TestMethod]
	public async Task AFullWidthFrame_SurvivesARestore_AndKeepsTakingPanelsThatTheTextLacks()
	{
		var fullWidth = new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true };

		await using var scene = new AvalonDockTestHost(show: false, options: fullWidth);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));

		string state = scene.Presenter.CapturePanels();

		// The presenter that loads the text has the default frame, and it still has to keep the frame of the text.
		await using var other = new AvalonDockTestHost(show: false);

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		other.Presenter.AddPanel(Panel("inspector", DockedPanelSide.Right));
		other.Presenter.RestorePanels(state);

		LayoutPanel root = other.Root.RootPanel;
		LayoutPanel row = Assert.IsInstanceOfType<LayoutPanel>(root.Children[0]);

		Assert.AreEqual(Orientation.Vertical, root.Orientation);
		Assert.AreSequenceEqual(["explorer", "", "inspector"], FrameOf(row));
		Assert.AreSequenceEqual(["", "output"], FrameOf(root));
	}

	[TestMethod]
	public async Task ARestoredEditorColumnFrame_TakesABottomPanelThatTheTextLacks_InTheColumn_EvenWithTheFullWidthOption()
	{
		await using var scene = new AvalonDockTestHost(show: false);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost(
			show: false,
			options: new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true }
		);

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));
		other.Presenter.RestorePanels(state);
		other.Presenter.HidePanel("output");

		// The hidden panel leaves no pane to join, so the next bottom panel needs a place of its own.
		other.Presenter.AddPanel(Panel("log", DockedPanelSide.Bottom));

		LayoutPanel root = other.Root.RootPanel;
		LayoutPanel host = Assert.IsInstanceOfType<LayoutPanel>(AnchorableOf(other, "log").Parent!.Parent);

		Assert.AreEqual(Orientation.Horizontal, root.Orientation, "The restored frame is the row, not the full-width column.");
		Assert.AreEqual(Orientation.Vertical, host.Orientation);
		Assert.AreNotSame(root, host, "The panel stands in the column of the editor area.");
	}

	[TestMethod]
	public async Task AHiddenBottomPanel_ComesBackInTheFullWidthFrame()
	{
		await using var scene = new AvalonDockTestHost(show: false, options: new EditorAvalonDockPresenterOptions { SpanBottomFullWidth = true });

		DockedPanel output = Panel("output", DockedPanelSide.Bottom);

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(output);
		scene.Presenter.HidePanel("output");

		Assert.IsFalse(scene.Presenter.IsPanelVisible("output"));

		scene.Presenter.ShowPanel("output");

		LayoutAnchorable shown = AnchorableOf(scene, "output");

		Assert.IsTrue(scene.Presenter.IsPanelVisible("output"));
		Assert.AreSame(output.Content, shown.Content);
		Assert.AreSame(scene.Root.RootPanel, shown.Parent!.Parent, "The bottom pane is a child of the frame, under the row.");
	}

	[TestMethod]
	public async Task TwoPanelsOnOneSide_ShareAPaneAsTabs()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("outline"));

		Assert.AreSame(AnchorableOf(scene, "explorer").Parent, AnchorableOf(scene, "outline").Parent);
	}

	[TestMethod]
	public async Task AHiddenPanel_LeavesTheFrame_AndComesBackWithTheSameContent()
	{
		await using var scene = new AvalonDockTestHost();

		DockedPanel explorer = Panel("explorer");

		scene.Presenter.AddPanel(explorer);
		scene.Presenter.HidePanel("explorer");

		Assert.IsFalse(scene.Presenter.IsPanelVisible("explorer"));

		scene.Presenter.ShowPanel("explorer");

		Assert.IsTrue(scene.Presenter.IsPanelVisible("explorer"));
		Assert.AreSame(explorer.Content, AnchorableOf(scene, "explorer").Content);
	}

	[TestMethod]
	public async Task APanelWithTheIdOfAnotherPanel_IsRefused()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.AddPanel(Panel("explorer"));

		_ = Assert.Throws<ArgumentException>(() => scene.Presenter.AddPanel(Panel("explorer")));
	}

	[TestMethod]
	public async Task AnIdThatNamesNoPanel_ChangesNothing()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.ShowPanel("missing");
		scene.Presenter.HidePanel("missing");

		Assert.IsFalse(scene.Presenter.IsPanelVisible("missing"));
	}

	[TestMethod]
	public async Task CapturePanels_ThenRestorePanels_PutsEachPanelBackWhereItStood()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));

		scene.Presenter.HidePanel("output");

		string state = scene.Presenter.CapturePanels();

		scene.Presenter.ShowPanel("output");
		scene.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		Assert.IsFalse(scene.Presenter.IsPanelVisible("output"));
		Assert.IsTrue(scene.Presenter.IsPanelVisible("explorer"));
		Assert.IsInstanceOfType<TextBlock>(AnchorableOf(scene, "explorer").Content);
	}

	[TestMethod]
	public async Task ARestoredLayout_DropsAPanelThatTheApplicationDoesNotOffer()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.AddPanel(Panel("explorer"));
		scene.Presenter.AddPanel(Panel("legacy"));

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost();

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		_ = Assert.ContainsSingle(other.Root.Descendents().OfType<LayoutAnchorable>());
		Assert.IsFalse(other.Presenter.IsPanelVisible("legacy"));
	}

	[TestMethod]
	public async Task ARestoredLayout_AddsAPanelThatItLacks_OnItsOwnSide()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.AddPanel(Panel("explorer"));

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost();

		other.Presenter.AddPanel(Panel("explorer"));
		other.Presenter.AddPanel(Panel("output", DockedPanelSide.Bottom));

		other.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		Assert.IsTrue(other.Presenter.IsPanelVisible("output"));
		Assert.IsInstanceOfType<LayoutPanel>(AnchorableOf(other, "output").Parent!.Parent);
	}

	[TestMethod]
	public async Task ARestoredLayout_GetsTheMinimumSizesOfItsPanelsAgain()
	{
		await using var scene = new AvalonDockTestHost();

		scene.Presenter.AddPanel(Panel("explorer"));

		string state = scene.Presenter.CapturePanels();

		await using var other = new AvalonDockTestHost();

		other.Presenter.AddPanel(Panel("explorer", minWidth: 120, minHeight: 40));
		other.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		LayoutAnchorablePane pane = Assert.IsInstanceOfType<LayoutAnchorablePane>(AnchorableOf(other, "explorer").Parent);

		Assert.AreEqual(120, pane.DockMinWidth);
		Assert.AreEqual(40, pane.DockMinHeight);
	}

	[TestMethod]
	public async Task ARestoredLayout_NeverBringsTabsOfTheEditorArea()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		scene.Presenter.AddPanel(Panel("explorer"));
		AvalonDockTestHost.Settle();

		string state = scene.Presenter.CapturePanels();

		Assert.Contains("ContentId", state);

		scene.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		Assert.AreEqual("[a b]", scene.ShowGroups());
		Assert.HasCount(2, scene.Documents);
		Assert.IsTrue(b.IsOpen);
		Assert.AreSame(scene.PaneOf("a"), scene.PaneOf("b"));
	}

	[TestMethod]
	public async Task ARestoredLayout_ShowsAFloatingAreaOfTheLayoutAgainInANewWindow()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		scene.Presenter.AddPanel(Panel("explorer"));
		_ = scene.Layout.Float(b);
		AvalonDockTestHost.Settle();

		string state = scene.Presenter.CapturePanels();

		scene.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		_ = Assert.ContainsSingle(scene.Layout.FloatingAreas);
		Assert.AreEqual("[a] [b]", scene.ShowGroups());

		LayoutDocumentFloatingWindow window = Assert.ContainsSingle(scene.Windows);

		Assert.AreSame(scene.DocumentOf("b"), window.Descendents().OfType<LayoutDocument>().Single());
		Assert.IsTrue(Assert.ContainsSingle(scene.Manager.FloatingWindows).IsVisible);
	}

	[TestMethod]
	public async Task ARestoredLayout_HandsAFloatingPanelWindowToTheHostOnce()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		scene.Presenter.AddPanel(Panel("explorer"));
		AnchorableOf(scene, "explorer").Float();
		AvalonDockTestHost.Settle();

		_ = Assert.ContainsSingle(scene.Attached);

		string state = scene.Presenter.CapturePanels();

		scene.Presenter.RestorePanels(state);
		AvalonDockTestHost.Settle();

		var restored = Assert.ContainsSingle(scene.Manager.FloatingWindows.OfType<LayoutAnchorableFloatingWindowControl>());

		Assert.HasCount(2, scene.Attached, "The window that the restore brings back is handed to the host too, once.");
		Assert.AreSame(restored, scene.Attached[1]);
	}

	[TestMethod]
	[DataRow("not xml")]
	[DataRow("")]
	[DataRow("<NotALayout />")]
	[DataRow("<LayoutRoot><RootPanel><LayoutAnchorablePane><LayoutAnchorable ContentId=\"explorer\" CanClose=\"maybe\" /></LayoutAnchorablePane></RootPanel></LayoutRoot>")]
	public async Task AStateThatAvalonDockCannotRead_ThrowsArgumentException_AndLeavesTheLayoutAsItWas(string text)
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		scene.Presenter.AddPanel(Panel("explorer"));

		string before = scene.Presenter.CapturePanels();
		LayoutAnchorable explorer = AnchorableOf(scene, "explorer");

		ArgumentException exception = Assert.ThrowsExactly<ArgumentException>(() => scene.Presenter.RestorePanels(text));

		AvalonDockTestHost.Settle();

		Assert.IsNotNull(exception.InnerException, "The failure of the serializer is kept.");
		Assert.AreEqual("[a]", scene.ShowGroups());
		Assert.IsTrue(scene.Presenter.IsPanelVisible("explorer"));
		Assert.AreSame(explorer, AnchorableOf(scene, "explorer"), "The layout of the manager is the one it had.");
		Assert.AreEqual(before, scene.Presenter.CapturePanels());
	}

	[TestMethod]
	public async Task ARestoredPanel_KeepsTheTitleOfTheApplication_WhateverTheTextHolds()
	{
		await using var scene = new AvalonDockTestHost();

		_ = scene.Open("a");

		scene.Presenter.AddPanel(Panel("explorer"));

		string state = scene.Presenter.CapturePanels();

		Assert.Contains("Title=\"explorer\"", state, "The text holds the title of the panel, which the test replaces.");

		// AvalonDock itself gives a restored panel the title of the panel that the layout holds now, so the live title differs from the application's.
		AnchorableOf(scene, "explorer").Title = "stale";

		scene.Presenter.RestorePanels(state.Replace("Title=\"explorer\"", "Title=\"Title of another language\"", StringComparison.Ordinal));
		AvalonDockTestHost.Settle();

		Assert.AreEqual("explorer", AnchorableOf(scene, "explorer").Title);
	}
}
