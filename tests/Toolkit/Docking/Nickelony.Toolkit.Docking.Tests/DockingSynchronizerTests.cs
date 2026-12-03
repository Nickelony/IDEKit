using Microsoft.Extensions.Logging;
using Nickelony.Toolkit.EditorGroups;
using Nickelony.Toolkit.Windowing;

namespace Nickelony.Toolkit.Docking.Tests;

[TestClass]
public sealed class DockingSynchronizerTests
{
	[TestMethod]
	public void ALayoutThatChanges_IsShownInTheLibrary_WithTheViewsOfItsTabs()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		EditorTab beside = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "a2", documentUri: DockingTestHost.Uri("a2"));

		Assert.AreEqual("cols([a *b] [*a2])", scene.Target.Show());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.AreSame(beside.Group, scene.Map.GroupOf(scene.Map.KeyOf(beside.Group!)));
		Assert.AreEqual("b", scene.DocumentOf(b).Title);
	}

	[TestMethod]
	public void AChangeOfTheLayoutThatTheLibraryAlreadyShows_RealizesNothing()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		int realized = scene.Target.RealizeCount;

		scene.Layout.SetTag(a, "a");
		scene.Layout.Activate(a);

		Assert.AreEqual(realized, scene.Target.RealizeCount);
	}

	[TestMethod]
	public void ADropOnAnEdge_GivesTheTabAGroupOfItsOwnAndKeepsTheTab()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b", isPinned: true);

		EditorGroup first = a.Group!;

		scene.Target.DropOnEdge(scene.DocumentOf(b), scene.PaneOf(first), EditorSplitDirection.Right);
		scene.Settle();

		Assert.HasCount(2, scene.Layout.Groups);
		Assert.AreSame(b, scene.Layout.Groups[1].ActiveTab);
		Assert.AreSame(first, a.Group);
		Assert.IsTrue(b.IsPinned);
		Assert.AreEqual("b", b.Tag);
		Assert.AreEqual(EditorSplitOrientation.Columns, Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root).Orientation);
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void ADropIntoAPaneThatShowsTheDocument_MergesTheTabs_AndTheLibraryIsRepaired()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab a2 = scene.Layout.Split(a, EditorSplitDirection.Right, tag: "a2");

		scene.Closed.Clear();
		scene.Target.MoveDocument(scene.DocumentOf(a2), scene.PaneOf(a.Group!), 1);
		scene.Settle();

		Assert.AreSame(a2, Assert.ContainsSingle(scene.Closed).Tab);
		Assert.IsFalse(scene.Closed[0].IsLastTabOfDocument);
		Assert.IsFalse(a2.IsOpen);
		Assert.AreSame(a.Group, Assert.ContainsSingle(scene.Layout.Groups));
		Assert.AreEqual("[*a]", scene.Target.Show(), "The library shows no second tab of the document.");
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void AReorderAcrossThePinBorder_IsRepairedInTheLibraryAndChangesNothingInTheLayout()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a", isPinned: true);
		EditorTab b = scene.Open("b");
		EditorTab c = scene.Open("c");

		scene.Target.MoveDocument(scene.DocumentOf(b), scene.PaneOf(a.Group!), 0);
		scene.Settle();

		Assert.AreEqual("a b c", string.Join(' ', a.Group!.Tabs.Select(tab => tab.Tag)));
		Assert.IsTrue(a.IsPinned);
		Assert.AreEqual("[a *b c]", scene.Target.Show(), "The library shows the pinned tab first again.");
		Assert.AreSame(b, scene.Layout.ActiveTab, "The tab the library selected is the shown one.");
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public void AReorderThatTheRulesAllow_ChangesTheStripOfTheLayout()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab c = scene.Open("c");

		scene.Target.MoveDocument(scene.DocumentOf(c), scene.PaneOf(a.Group!), 0);
		scene.Settle();

		Assert.AreEqual("c a b", string.Join(' ', a.Group!.Tabs.Select(tab => tab.Tag)));
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void AWindowOfSeveralPanesDroppedOnAnEdge_InsertsItsWholeSubtree()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		EditorArea area = scene.Layout.Float(b);
		EditorTab c = scene.Layout.Split(tab: b, direction: EditorSplitDirection.Right, tag: "c", documentUri: DockingTestHost.Uri("c"));

		Assert.AreEqual("[*a] | window cols([*b] [*c])", scene.Target.Show());

		FakeDockingTarget.Window window = Assert.ContainsSingle(scene.Target.Floating);

		scene.Target.DockWindowOnEdge(window, scene.PaneOf(a.Group!), EditorSplitDirection.Right);
		scene.Settle();

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root);

		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.AreSequenceEqual([a.Group, b.Group, c.Group], root.Children, "The subtree joins the columns of the main area.");
		Assert.AreSame(scene.Layout.MainArea, b.Group!.Area);
		Assert.AreEqual("cols([*a] [*b] [*c])", scene.Target.Show(), "The library shows the normalized split.");
		Assert.IsNotNull(area);
	}

	[TestMethod]
	public void ATabTornOutOfItsStrip_FloatsIntoANewAreaAndKeepsItsState()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b", isPinned: true);
		EditorTab c = scene.Open("c");

		var bounds = new WindowBounds(X: 30, Y: 40, Width: 500, Height: 400);

		FakeDockingTarget.Window window = scene.Target.FloatDocument(scene.DocumentOf(b), bounds);

		scene.Settle();

		EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);

		Assert.AreSame(area, scene.Map.AreaOf(window));
		Assert.AreEqual(bounds, area.Bounds);
		Assert.AreSame(area, b.Group!.Area);
		Assert.IsTrue(b.IsPinned);
		Assert.AreEqual("b", b.Tag);
		Assert.AreEqual("a c", string.Join(' ', a.Group!.Tabs.Select(tab => tab.Tag)));
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsTrue(c.IsOpen);
	}

	[TestMethod]
	public void ATornOffTabThatWasAloneInItsGroup_KeepsTheIdentityOfTheGroup()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		EditorGroup group = b.Group!;
		string id = group.Id;

		_ = scene.Target.FloatDocument(scene.DocumentOf(b));

		scene.Settle();

		Assert.AreSame(group, b.Group);
		Assert.AreEqual(id, group.Id);
		Assert.IsTrue(group.Area.IsFloating);
		Assert.AreSame(a.Group, scene.Layout.MainArea.Root);
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.AreSame(scene.Target.Floating[0], scene.Map.KeyOf(group.Area));
	}

	[TestMethod]
	public void ATabAloneInItsGroupThatDropsOnAnEdge_WhileTheLibraryKeepsTheEmptiedPane_KeepsItsGroup()
	{
		using var scene = new DockingTestHost();

		scene.Target.KeepsEmptyPanes = true;

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		EditorGroup first = a.Group!;

		scene.Target.DropOnEdge(scene.DocumentOf(a), scene.PaneOf(b.Group!), EditorSplitDirection.Right);
		scene.Settle();

		Assert.AreSame(first, a.Group);
		Assert.HasCount(2, scene.Layout.Groups);
		Assert.AreEqual("cols([*b] [*a])", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show(), "The library lost the emptied pane.");
	}

	[TestMethod]
	public void ATabAloneInItsGroupThatFloats_WhileTheLibraryKeepsTheEmptiedPane_FloatsItsGroup()
	{
		using var scene = new DockingTestHost();

		scene.Target.KeepsEmptyPanes = true;

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		EditorGroup first = a.Group!;
		var bounds = new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200);

		_ = scene.Target.FloatDocument(scene.DocumentOf(a), bounds);

		scene.Settle();

		EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);

		Assert.AreSame(first, a.Group);
		Assert.AreSame(first, area.Root);
		Assert.AreEqual(bounds, area.Bounds);
		Assert.AreSame(b.Group, scene.Layout.MainArea.Root);
		Assert.AreEqual("[*b] | window [*a]", scene.Target.Show());
	}

	[TestMethod]
	public void TheOnlyPaneOfTheMainAreaThatMovesIntoAWindow_LeavesTheMainAreaWithAnEmptyGroup()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorGroup first = a.Group!;

		_ = scene.Target.FloatPane(scene.PaneOf(first));

		scene.Settle();

		EditorArea area = Assert.ContainsSingle(scene.Layout.FloatingAreas);

		Assert.AreSame(first, area.Root);
		Assert.AreSame(first, a.Group);
		Assert.AreEqual("[] | window [*a]", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsEmpty(scene.Layout.MainArea.Groups.Single().Tabs);
	}

	[TestMethod]
	public void AReconcileThatFails_IsLoggedAndTheLayoutIsShownOverTheLibrary()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		_ = scene.Target.AllPanes().Single().Documents.Remove(scene.DocumentOf(b));

		scene.Target.FailsToDescribe = true;
		scene.Synchronizer.RequestReconcile();

		int realized = scene.Target.RealizeCount;

		scene.Settle();

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Error));
		Assert.AreEqual(realized + 1, scene.Target.RealizeCount);
		Assert.AreEqual("[a *b]", scene.Target.Show(), "The library shows the tab it lost.");
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void ARealizeThatFailsOnAChangeOfTheLayout_IsLoggedAndTheNextTurnRepairsTheLibrary()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		_ = scene.Open("a");

		scene.Target.FailsToRealize = true;

		EditorTab b = scene.Open("b");

		Assert.IsTrue(logger.HasEntryAtLeast(LogLevel.Error));
		Assert.IsTrue(b.IsOpen);
		Assert.AreEqual(1, scene.Dispatcher.QueuedCount, "The failed realize asks for a reconcile.");
		Assert.HasCount(1, scene.Target.AllPanes().Single().Documents);

		scene.Target.FailsToRealize = false;
		scene.Settle();

		Assert.IsTrue(b.IsOpen);
		Assert.HasCount(2, scene.Target.AllPanes().Single().Documents);
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void AFloatedPaneThatIsDockedBack_KeepsTheStateOfItsTab_AndTheAreaLeaves()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a", isPinned: true);
		EditorTab b = scene.Open("b", isPreview: true);

		_ = scene.Layout.Float(b);

		Assert.AreEqual("[*a] | window [*b]", scene.Target.Show());

		scene.Target.MoveDocument(scene.DocumentOf(b), scene.PaneOf(a.Group!), 1);
		scene.Settle();

		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.AreSame(a.Group, b.Group);
		Assert.IsTrue(b.IsPreview, "The tab is still the preview tab of its group.");
		Assert.IsTrue(a.IsPinned);
		Assert.AreEqual("b", b.Tag);
		Assert.AreEqual("[a *b]", scene.Target.Show());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void ASplitterDrag_ChangesTheSharesOfTheSplit()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");

		scene.Layout.Split(a, EditorSplitDirection.Right, tag: "b");

		FakeDockingTarget.Split split = Assert.IsInstanceOfType<FakeDockingTarget.Split>(scene.Target.Main.Root);

		scene.Target.ResizeSplit(split, 3, 1);
		scene.Settle();

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root);

		Assert.AreEqual(0.75, root.Shares[0], 1e-9);
		Assert.AreEqual(0.25, root.Shares[1], 1e-9);
	}

	[TestMethod]
	public void AProportionThatIsNotANumber_ReadsAsAnEqualShare()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");

		scene.Layout.Split(a, EditorSplitDirection.Right, tag: "b");
		scene.Layout.SetShares(Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root), [3, 1]);

		FakeDockingTarget.Split split = Assert.IsInstanceOfType<FakeDockingTarget.Split>(scene.Target.Main.Root);

		scene.Target.ResizeSplit(split, double.NaN, double.NaN);
		scene.Settle();

		EditorSplit root = Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root);

		Assert.AreEqual(0.5, root.Shares[0], 1e-9);
		Assert.AreEqual(0.5, root.Shares[1], 1e-9);
	}

	[TestMethod]
	public void AWindowThatMoves_ChangesTheBoundsOfItsArea()
	{
		using var scene = new DockingTestHost();

		scene.Open("a");

		EditorTab b = scene.Open("b");
		EditorArea area = scene.Layout.Float(b, new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4));
		int changed = 0;

		scene.Layout.Changed += (_, _) => changed++;
		scene.Target.SetBounds(Assert.ContainsSingle(scene.Target.Floating), new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200));
		scene.Settle();

		Assert.AreEqual(new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200), area.Bounds);
		Assert.AreEqual(1, changed);
	}

	[TestMethod]
	public void TheSelectedDocumentAndTheFocusedPane_BecomeTheActiveTabAndGroup()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");
		EditorTab other = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "other", documentUri: DockingTestHost.Uri("other"));

		Assert.AreSame(other.Group, scene.Layout.ActiveGroup);

		scene.Target.Select(scene.DocumentOf(a));
		scene.Settle();

		Assert.AreSame(a.Group, scene.Layout.ActiveGroup);
		Assert.AreSame(a, scene.Layout.ActiveTab);
		Assert.IsTrue(b.IsOpen);

		scene.Target.Focus(scene.PaneOf(other.Group!));
		scene.Settle();

		Assert.AreSame(other.Group, scene.Layout.ActiveGroup);
	}

	[TestMethod]
	public void ADocumentThatTheLibrarySelectsInAPaneWithoutTheFocus_KeepsTheOrderOfUseOfTheGroups()
	{
		using var scene = new DockingTestHost();

		EditorTab a1 = scene.Open("a1");
		EditorTab a2 = scene.Open("a2");
		EditorTab b = scene.Layout.Split(tab: a1, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));
		EditorTab c = scene.Layout.Split(tab: b, direction: EditorSplitDirection.Right, tag: "c", documentUri: DockingTestHost.Uri("c"));

		EditorGroup second = b.Group!;

		scene.Target.SelectInBackground(scene.DocumentOf(a1));
		scene.Settle();

		Assert.AreSame(a1, a1.Group!.ActiveTab);
		Assert.AreSame(c.Group, scene.Layout.ActiveGroup, "The pane that keeps the focus stays the active group.");

		scene.Layout.Remove(c);

		Assert.AreSame(
			second,
			scene.Layout.ActiveGroup,
			"The group used before the closed one is still the second group, not the one the library selected in."
		);

		Assert.IsTrue(a2.IsOpen);
	}

	[TestMethod]
	public void TheFocusMovingToAPanel_RealizesNothingAndKeepsTheActiveGroup()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		scene.Settle();

		int realized = scene.Target.RealizeCount;

		scene.Target.FocusPanel();
		scene.Settle();
		scene.Target.FocusPanel();
		scene.Settle();

		Assert.AreEqual(realized, scene.Target.RealizeCount, "The editor area is not rebuilt because a panel has the focus.");
		Assert.AreSame(b.Group, scene.Layout.ActiveGroup);
		Assert.AreSame(b, scene.Layout.ActiveTab);
	}

	[TestMethod]
	public void AnotherGroupMadeActiveWhileAPanelHasTheFocus_MovesTheFocusOfTheLibraryToThatGroup()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		scene.Target.Focus(scene.PaneOf(b.Group!));
		scene.Settle();
		scene.Target.FocusPanel();
		scene.Settle();

		Assert.IsNull(scene.Target.Focused);

		int realized = scene.Target.RealizeCount;

		scene.Layout.Activate(a);

		Assert.AreEqual(realized + 1, scene.Target.RealizeCount, "The change of the active group reaches the library.");
		Assert.AreSame(scene.PaneOf(a.Group!), scene.Target.Focused);
		Assert.AreSame(a.Group, scene.Layout.ActiveGroup);
		Assert.IsTrue(b.IsOpen);
	}

	[TestMethod]
	public void ANewGroupThatBecomesActive_TakesTheFocusOfTheLibraryAtOnce()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		Assert.AreSame(b.Group, scene.Layout.ActiveGroup);
		Assert.AreSame(scene.PaneOf(b.Group!), scene.Target.Focused);
	}

	[TestMethod]
	public void ActivatingTheTabOfTheGroupThatLastHadTheFocus_WhileAPanelHasTheFocus_RealizesNothing()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		scene.Target.Focus(scene.PaneOf(b.Group!));
		scene.Settle();
		scene.Target.FocusPanel();
		scene.Settle();

		int realized = scene.Target.RealizeCount;

		scene.Layout.Activate(b);

		Assert.AreEqual(realized, scene.Target.RealizeCount);
		Assert.IsNull(scene.Target.Focused, "The panel keeps the focus.");
	}

	[TestMethod]
	public void ARestoreThatDropsMissingDocuments_ShowsOnlyWhatRemainsInTheLibrary()
	{
		var source = new EditorLayout();

		EditorTab a = source.Open(DockingTestHost.Uri("a"), tag: "a");
		EditorTab b = source.Open(DockingTestHost.Uri("b"), tag: "b");
		EditorTab c = source.Split(tab: a, direction: EditorSplitDirection.Right, tag: "c", documentUri: DockingTestHost.Uri("c"));

		_ = source.Float(b, new WindowBounds(X: 7, Y: 8, Width: 9, Height: 10));

		EditorLayoutState state = source.Capture();

		using var scene = new DockingTestHost();

		scene.Layout.Restore(
			state,

			(tab, _) =>
				tab.DocumentUri == DockingTestHost.Uri("b").ToString()
					? EditorTabRestoreDecision.Drop
					: EditorTabRestoreDecision.Keep(tab.DocumentUri[(tab.DocumentUri.IndexOf(':') + 1)..])
		);

		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.AreEqual("cols([*a] [*c])", scene.Target.Show());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsNull(scene.Target.FindDocument("b"));
		Assert.IsNotNull(c);

		scene.Layout.Restore(state, (tab, _) => EditorTabRestoreDecision.Keep(tab.DocumentUri[(tab.DocumentUri.IndexOf(':') + 1)..]));

		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.HasCount(1, scene.Target.Floating);
		Assert.AreEqual(new WindowBounds(X: 7, Y: 8, Width: 9, Height: 10), scene.Target.Floating[0].Bounds);
	}

	[TestMethod]
	public void AHold_DelaysTheReconcileUntilItIsReleased()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		IDisposable hold = scene.Synchronizer.DeferReconcile();

		scene.Target.DropOnEdge(scene.DocumentOf(b), scene.PaneOf(a.Group!), EditorSplitDirection.Down);

		Assert.AreEqual(0, scene.Dispatcher.QueuedCount, "A held reconcile posts nothing.");

		scene.Settle();

		Assert.HasCount(1, scene.Layout.Groups);

		hold.Dispose();
		hold.Dispose();

		Assert.AreEqual(1, scene.Dispatcher.QueuedCount);

		scene.Settle();

		Assert.HasCount(2, scene.Layout.Groups);
		Assert.AreEqual(EditorSplitOrientation.Rows, Assert.IsInstanceOfType<EditorSplit>(scene.Layout.MainArea.Root).Orientation);
	}

	[TestMethod]
	public void SeveralRequestsOfOneTurn_ShareOneReconcile()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Target.DropOnEdge(scene.DocumentOf(b), scene.PaneOf(a.Group!), EditorSplitDirection.Right);
		scene.Target.Focus(scene.PaneOf(a.Group!));

		Assert.AreEqual(1, scene.Dispatcher.QueuedCount);

		scene.Settle();

		Assert.AreEqual(0, scene.Dispatcher.QueuedCount);
	}

	[TestMethod]
	public void TheEditsThatARealizeMakes_AreNotReadAsProposals()
	{
		using var scene = new DockingTestHost();

		scene.Target.RaisesChangedWhileRealizing = true;

		scene.Open("a");
		scene.Open("b");

		Assert.AreEqual(0, scene.Dispatcher.QueuedCount);
		Assert.AreEqual("[a *b]", scene.Target.Show());
	}

	[TestMethod]
	public void AChangeOfTheLayoutWhileAReconcileIsPending_ReachesTheLibraryThroughThatReconcile()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		scene.Target.DropOnEdge(scene.DocumentOf(b), scene.PaneOf(a.Group!), EditorSplitDirection.Right);

		EditorTab c = scene.Layout.Open(DockingTestHost.Uri("c"), tag: "c", group: a.Group);

		Assert.IsNull(scene.Map.KeyOf(c), "The library is not touched while its own edit waits to be read.");

		scene.Settle();

		Assert.AreSame(b, scene.Layout.Groups[1].ActiveTab);
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsNotNull(scene.Map.KeyOf(c));
		Assert.AreEqual("cols([*a c] [*b])", scene.Target.Show(), "The tab the library selected stays the shown one.");
	}

	[TestMethod]
	public void AGroupThatTheLayoutGainsWhileAReconcileIsPending_SurvivesThatReconcileAtItsPlace()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		scene.Settle();
		scene.Closed.Clear();

		scene.Target.Focus(scene.PaneOf(a.Group!));

		EditorTab beside = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "a2");

		Assert.IsNull(scene.Map.KeyOf(beside.Group!), "The library is not touched while its own edit waits to be read.");

		scene.Settle();

		Assert.IsEmpty(scene.Closed, "The tab of the new group did not merge into the group that shows its document.");
		Assert.IsTrue(beside.IsOpen);
		Assert.IsTrue(b.IsOpen);
		Assert.AreEqual("cols([*a] [*a2] [*b])", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void AWindowThatTheLayoutGainsForANewTabWhileAReconcileIsPending_SurvivesThatReconcile()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");

		scene.Target.Focus(scene.PaneOf(a.Group!));

		EditorTab c = scene.Layout.Open(DockingTestHost.Uri("c"), tag: "c");
		EditorArea area = scene.Layout.Float(c, new WindowBounds(X: 5, Y: 6, Width: 300, Height: 200));

		scene.Settle();

		Assert.AreSame(area, Assert.ContainsSingle(scene.Layout.FloatingAreas));
		Assert.AreSame(area, c.Group!.Area);
		Assert.AreEqual(new WindowBounds(X: 5, Y: 6, Width: 300, Height: 200), area.Bounds);
		Assert.AreEqual("[*a] | window [*c]", scene.Target.Show());
	}

	[TestMethod]
	public void AGroupThatTheLayoutGainsInAWindowWhileAReconcileIsPending_SurvivesThatReconcile()
	{
		using var scene = new DockingTestHost();

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		_ = scene.Layout.Float(b);

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(b.Group!));

		EditorTab beside = scene.Layout.Split(tab: b, direction: EditorSplitDirection.Down, tag: "b2");

		scene.Settle();

		Assert.IsTrue(beside.IsOpen);
		Assert.AreEqual("[*a] | window rows([*b] [*b2])", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void AShownGroupThatTheHostMovesOutOfAWindowWhileAReconcileIsPending_StaysWhereTheHostPutIt()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		_ = scene.Layout.Float(b);

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(a.Group!));

		scene.Layout.MoveGroup(b.Group!, a.Group!, EditorSplitDirection.Right);

		string moved = scene.ShowLayout();

		scene.Settle();

		Assert.AreEqual("cols([*a] [*b])", moved);
		Assert.AreEqual(moved, scene.ShowLayout());
		Assert.AreEqual(moved, scene.Target.Show());
		Assert.IsEmpty(scene.Layout.FloatingAreas);
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void AShownGroupThatTheHostMovesWithinTheMainAreaWhileAReconcileIsPending_StaysWhereTheHostPutIt()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));
		EditorTab c = scene.Layout.Split(tab: b, direction: EditorSplitDirection.Right, tag: "c", documentUri: DockingTestHost.Uri("c"));

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(a.Group!));

		scene.Layout.MoveGroup(c.Group!, a.Group!, EditorSplitDirection.Left);

		string moved = scene.ShowLayout();

		scene.Settle();

		Assert.AreEqual("cols([*c] [*a] [*b])", moved);
		Assert.AreEqual(moved, scene.ShowLayout());
		Assert.AreEqual(moved, scene.Target.Show());
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void AShownGroupThatTheHostFloatsWhileAReconcileIsPending_FloatsWithoutAFault()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(a.Group!));

		var bounds = new WindowBounds(X: 10, Y: 20, Width: 300, Height: 200);
		EditorArea area = scene.Layout.Float(b.Group!, bounds);

		scene.Settle();

		Assert.AreSame(area, Assert.ContainsSingle(scene.Layout.FloatingAreas));
		Assert.AreSame(b.Group, area.Root);
		Assert.AreEqual(bounds, area.Bounds);
		Assert.AreEqual("[*a] | window [*b]", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void ATabThatTheHostFloatsWhileAReconcileIsPending_StaysFloatedWhenTheLibraryShowedItInItsOldPane()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		_ = scene.Open("a");

		EditorTab b = scene.Open("b");

		scene.Settle();

		// A library event that changed nothing is pending when the host floats the tab, so the reconcile that runs next reads a library that still
		// shows the tab in its pane.
		scene.Synchronizer.RequestReconcile();
		_ = scene.Layout.Float(b);

		scene.Settle();

		_ = Assert.ContainsSingle(scene.Layout.FloatingAreas);
		Assert.AreEqual("[*a] | window [*b]", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void AStripOrderThatTheHostGivesWhileAReconcileIsPending_IsNotUndoneByTheLibraryThatStillShowsTheOldOrder()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");

		_ = scene.Open("b");

		EditorTab c = scene.Open("c");

		scene.Settle();

		scene.Synchronizer.RequestReconcile();
		scene.Layout.Move(c, a.Group!, 0);

		scene.Settle();

		Assert.AreEqual("[c a b]", scene.ShowLayout().Replace("*", string.Empty, StringComparison.Ordinal));
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void TheOnlyTabOfAShownGroupThatTheHostFloatsWhileAReconcileIsPending_FloatsWithoutAFault()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		EditorGroup second = b.Group!;

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(a.Group!));

		_ = scene.Layout.Float(b);

		scene.Settle();

		Assert.AreSame(second, b.Group, "The group keeps its identity when its only tab floats.");
		Assert.AreEqual("[*a] | window [*b]", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void TheOnlyGroupOfTheMainAreaThatTheHostFloatsWhileAReconcileIsPending_LeavesAnEmptyGroupBehindWithoutAFault()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorGroup first = a.Group!;

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(first));

		_ = scene.Layout.Float(first);

		scene.Settle();

		Assert.AreSame(first, a.Group);
		Assert.AreEqual("[] | window [*a]", scene.ShowLayout());
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void AShownGroupThatTheHostMergesWhileAReconcileIsPending_StaysMerged()
	{
		using var logger = new RecordingLogger();
		using var scene = new DockingTestHost(logger);

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		scene.Settle();
		scene.Target.Focus(scene.PaneOf(a.Group!));

		scene.Layout.MoveGroup(b.Group!, a.Group!, direction: null);
		scene.Settle();

		EditorGroup merged = Assert.ContainsSingle(scene.Layout.Groups);

		Assert.AreSame(merged, a.Group);
		Assert.AreSame(merged, b.Group);
		Assert.IsTrue(a.IsOpen);
		Assert.IsTrue(b.IsOpen);
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
		Assert.IsFalse(logger.HasEntryAtLeast(LogLevel.Error), string.Join(Environment.NewLine, logger.Logs));
	}

	[TestMethod]
	public void AChangeOfTheLayoutDuringAHold_ReachesTheLibraryWhenTheHoldEnds()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");

		IDisposable hold = scene.Synchronizer.DeferReconcile();

		_ = scene.Layout.Split(tab: a, direction: EditorSplitDirection.Right, tag: "b", documentUri: DockingTestHost.Uri("b"));

		Assert.AreEqual(0, scene.Dispatcher.QueuedCount);
		Assert.AreEqual("[*a]", scene.Target.Show(), "A hold keeps the library as it is.");

		hold.Dispose();

		Assert.AreEqual(1, scene.Dispatcher.QueuedCount);

		scene.Settle();

		Assert.AreEqual("cols([*a] [*b])", scene.Target.Show());
	}

	[TestMethod]
	public void ALibraryThatShowsNothing_IsRealizedFromTheLayoutAndNeverReadAsAnEmptyLayout()
	{
		var layout = new EditorLayout();

		EditorTab a = layout.Open(DockingTestHost.Uri("a"), tag: "a");
		EditorTab b = layout.Open(DockingTestHost.Uri("b"), tag: "b");

		_ = layout.Float(b, new WindowBounds(X: 1, Y: 2, Width: 3, Height: 4));

		var target = new FakeDockingTarget();
		var dispatcher = new FakeQueuedDispatcher();

		using var synchronizer = new DockingSynchronizer(layout, target, dispatcher);

		synchronizer.Reconcile();

		Assert.HasCount(1, layout.FloatingAreas);
		Assert.AreEqual("[*a] | window [*b]", target.Show());
		Assert.IsTrue(a.IsOpen);
	}

	[TestMethod]
	public void ATabTheLibraryLost_IsShownAgain()
	{
		using var scene = new DockingTestHost();

		EditorTab a = scene.Open("a");
		EditorTab b = scene.Open("b");

		FakeDockingTarget.Pane pane = scene.PaneOf(a.Group!);

		_ = pane.Documents.Remove(scene.DocumentOf(b));

		scene.Target.Focus(pane);
		scene.Settle();

		Assert.IsTrue(b.IsOpen);
		Assert.AreEqual(2, scene.Target.AllPanes().Single().Documents.Count);
		Assert.AreEqual(scene.ShowLayout(), scene.Target.Show());
	}

	[TestMethod]
	public void ADisposedSynchronizer_FollowsNothing()
	{
		var scene = new DockingTestHost();

		scene.Open("a");

		int realized = scene.Target.RealizeCount;

		scene.Dispose();
		scene.Open("b");
		scene.Synchronizer.RequestReconcile();
		scene.Synchronizer.Reconcile();
		scene.Synchronizer.ApplyLayout();

		Assert.AreEqual(realized, scene.Target.RealizeCount);
		Assert.AreEqual(0, scene.Dispatcher.QueuedCount);
	}

	[TestMethod]
	public void NullArguments_Throw()
	{
		using var scene = new DockingTestHost();

		Assert.ThrowsExactly<ArgumentNullException>(() => new DockingSynchronizer(null!, scene.Target, scene.Dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DockingSynchronizer(scene.Layout, null!, scene.Dispatcher));
		Assert.ThrowsExactly<ArgumentNullException>(() => new DockingSynchronizer(scene.Layout, scene.Target, null!));
	}
}
