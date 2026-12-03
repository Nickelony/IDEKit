#if AVALONIA
namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

#else
namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the built-in handler on a tree view: a drop before, after and inside a node lands in the list
/// of the right parent, the hover expands a node, the indicator takes the depth of the drop, a drop into the subtree
/// of a dragged node is refused, and nodes move between a tree and a list.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class TreeViewBehaviorTests
{
	private const double Upper = 0.1;
	private const double Middle = 0.5;
	private const double Lower = 0.9;

	[TestMethod]
	public void TheLayoutOfATree_MeasuresItsRowsOnceUntilTheNextEventStarts()
	{
		using DragAndDropTreeTestHost host = new();

		TreeItemsLayout layout = new(host.Tree);
		int rowCount = host.RowNames().Count;

		_ = layout.FindItemAt(x: 10.0, y: 10.0);

		host.Expand("b");

		Assert.IsNull(layout.GetBounds(rowCount), "The rows that the event measured stand until the next event.");

		layout.Invalidate();

		Assert.IsNotNull(layout.GetBounds(rowCount));
	}

	[TestMethod]
	public void ADropAfterANodeAtTheTopLevel_MovesTheNodeOutOfItsParent_AndSelectsIt()
	{
		using DragAndDropTreeTestHost host = new();

		Assert.IsNotNull(host.Start("a1"));

		TransferEffects effect = host.TreeAttacher.HandleDragOver(host.Over("c", Lower, indent: 4.0));

		Assert.AreEqual(TransferEffects.Move, effect);
		Assert.AreEqual(DropIndicatorKind.Line, host.TreeAttacher.State.Indicator);
		Assert.AreEqual(0, host.TreeAttacher.State.IndicatorLevel);
		Assert.IsTrue(host.IsLineShown());

		_ = host.TreeAttacher.HandleDrop(host.Over("c", Lower, indent: 4.0));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("a,b,c,a1,d", DragAndDropTreeTestHost.Names(host.Roots));
		Assert.AreEqual("a2", DragAndDropTreeTestHost.Names(host.NodeOf("a").Children));
	}

	[TestMethod]
	public void ADropBeforeANodeOfAGroup_LandsInTheListOfThatGroup()
	{
		using DragAndDropTreeTestHost host = new();

		_ = host.Start("c");

		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("a2", Upper)));

		_ = host.TreeAttacher.HandleDrop(host.Over("a2", Upper));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("a1,c,a2", DragAndDropTreeTestHost.Names(host.NodeOf("a").Children));
		Assert.AreEqual("a,b,d", DragAndDropTreeTestHost.Names(host.Roots));
	}

	[TestMethod]
	public void ADropInsideAGroup_AppendsToItsChildren_AndHighlightsTheGroup()
	{
		using DragAndDropTreeTestHost host = new();

		_ = host.Start("c");

		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("d", Middle)));
		Assert.AreEqual(DropIndicatorKind.Item, host.TreeAttacher.State.Indicator);
		Assert.IsTrue(host.TreeAttacher.Adorner!.Highlight is { } highlight && IsShown(highlight));

		_ = host.TreeAttacher.HandleDrop(host.Over("d", Middle));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("c", DragAndDropTreeTestHost.Names(host.NodeOf("d").Children));
		Assert.AreEqual("a,b,d", DragAndDropTreeTestHost.Names(host.Roots));
	}

	[TestMethod]
	public void ADropInTheLowerBandOfAnExpandedGroup_LandsAsItsFirstChild()
	{
		using DragAndDropTreeTestHost host = new();

		_ = host.Start("c");

		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("a", Lower)));
		Assert.AreEqual(1, host.TreeAttacher.State.IndicatorLevel);

		_ = host.TreeAttacher.HandleDrop(host.Over("a", Lower));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("c,a1,a2", DragAndDropTreeTestHost.Names(host.NodeOf("a").Children));
	}

	[TestMethod]
	public void ADropBelowTheLastChild_TakesTheLevelOfThePointer()
	{
		using DragAndDropTreeTestHost host = new();

		_ = host.Start("c");

		// A pointer in the column of the child lands after the child, and one in the column of its parent lands after the parent.
		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("a2", Lower, indent: 60.0)));
		Assert.AreEqual(1, host.TreeAttacher.State.IndicatorLevel);

		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("a2", Lower, indent: -10.0)));
		Assert.AreEqual(0, host.TreeAttacher.State.IndicatorLevel);

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void TheHoverOverACollapsedGroup_ExpandsItAfterTheDelay()
	{
		using DragAndDropTreeTestHost host = new();

		DragAndDropBehavior.SetOptions(host.Tree, DragOptions.Default with { AutoExpandDelay = TimeSpan.FromMilliseconds(80.0) });

		_ = host.Start("c");

		Assert.IsFalse(host.IsExpanded("b"));
		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("b", Middle)));

		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(600.0));

		Assert.IsTrue(host.IsExpanded("b"), "The pointer rested inside the group for longer than the delay.");
		Assert.AreSequenceEqual(["a", "a1", "a2", "b", "b1", "c", "d"], [.. host.RowNames()]);

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void ADropIntoTheSubtreeOfTheDraggedNode_IsRefusedWithTheReason()
	{
		using DragAndDropTreeTestHost host = new();

		_ = host.Start("a");

		Assert.AreEqual(TransferEffects.None, host.TreeAttacher.HandleDragOver(host.Over("a1", Middle)));
		Assert.AreEqual("An item cannot be dropped into itself.", host.HintOfTree());
		Assert.IsFalse(host.IsLineShown());

		Assert.AreEqual(TransferEffects.None, host.TreeAttacher.HandleDragOver(host.Over("a2", Lower, indent: 60.0)));

		// A node can move beside a node that is no descendant of it.
		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("c", Lower, indent: 4.0)));

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void ANodeMovesBetweenTheTreeAndAList_InBothDirections()
	{
		using DragAndDropTreeTestHost host = new(withList: true);

		_ = host.Start("a1");

		Assert.AreEqual(TransferEffects.Move, host.ListAttacher!.HandleDragOver(host.OverListItemAtEnd()));

		_ = host.ListAttacher.HandleDrop(host.OverListItemAtEnd());

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("a1", DragAndDropTreeTestHost.Names(host.ListItems));
		Assert.AreEqual("a2", DragAndDropTreeTestHost.Names(host.NodeOf("a").Children));

		// The item that the list holds goes back into a group of the tree.
		(double x, double y) = host.ListPoint(0);

		_ = host.ListAttacher.HandlePress(new SourceInput(x, y, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null));

		host.ListAttacher.HandleMove(
			new SourceInput(X: x + 24.0, Y: y + 24.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null)
		);

		Assert.AreEqual(TransferEffects.Move, host.TreeAttacher.HandleDragOver(host.Over("d", Middle)));

		_ = host.TreeAttacher.HandleDrop(host.Over("d", Middle));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual("a1", DragAndDropTreeTestHost.Names(host.NodeOf("d").Children));
		Assert.IsEmpty(host.ListItems!);
	}

	[TestMethod]
	public void TheKeys_MoveTheSelectedNodeAmongItsSiblings()
	{
		using DragAndDropTreeTestHost host = new();

		ItemsControlSeam.SelectRowOnly(host.Tree, host.RowOf("a2").Container, host.NodeOf("a2"));

		Assert.IsTrue(host.TreeAttacher.HandleKey(-1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("a2,a1", DragAndDropTreeTestHost.Names(host.NodeOf("a").Children));
		Assert.AreEqual("a,b,c,d", DragAndDropTreeTestHost.Names(host.Roots));

		Assert.IsTrue(host.TreeAttacher.HandleKey(-1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual("a2,a1", DragAndDropTreeTestHost.Names(host.NodeOf("a").Children), "The first child has no place to go within its parent.");
	}

	private static bool IsShown(DropHighlight highlight) =>
#if AVALONIA
		highlight.IsVisible;
#else
		highlight.Visibility == System.Windows.Visibility.Visible;
#endif // AVALONIA
}
