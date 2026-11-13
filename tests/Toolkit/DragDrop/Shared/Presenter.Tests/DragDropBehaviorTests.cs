#if AVALONIADRAGDROP
using Avalonia.Controls;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragDrop.Avalonia.Tests;

#else
using System.Windows.Controls;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragDrop.Wpf.Tests;

#endif // AVALONIADRAGDROP

/// <summary>
/// Covers the built-in handler of the attached behavior on list boxes: the press and the threshold, the place a drop lands, the effect by keys,
/// the hover that a leave ends, the scroll, the keys and the hub.
/// </summary>
[STATestClass]
#if !AVALONIADRAGDROP
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DragDropBehaviorTests
{
	private const double UpperHalf = 0.25;
	private const double LowerHalf = 0.75;

	[TestMethod]
	public void ADragInsideOneList_ReordersItsItems_AndSelectsTheMovedItem()
	{
		using DragDropListTestHost host = new();

		Assert.IsNotNull(host.Start(list: 0, index: 0));

		DragDropAttacher list = host.AttacherOf(0);

		TransferEffects effect = list.HandleDragOver(host.OverItem(0, index: 2, LowerHalf));

		Assert.AreEqual(TransferEffects.Move, effect);
		Assert.AreEqual(DropIndicatorKind.Line, list.State.Indicator);
		Assert.AreEqual(2, list.State.IndicatorIndex);
		Assert.IsTrue(list.State.IsIndicatorBelow);
		Assert.IsTrue(host.IsLineShown(0));

		Assert.AreEqual(TransferEffects.Move, list.HandleDrop(host.OverItem(0, index: 2, LowerHalf)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", new[] { "b", "c", "a", "d" }), string.Join(",", host.Items[0]));
		CollectionAssert.AreEqual(new object[] { "a" }, host.SelectedOf(0).ToArray());
		Assert.IsNull(list.Adorner, "A drop ends the hover and takes the indicator away.");
	}

	[TestMethod]
	public void ADragOfSeveralSelectedItems_MovesThemTogetherInTheOrderTheListShowsThem()
	{
		using DragDropListTestHost host = new(itemCount: 5);

		host.Select(list: 0, 3, 1);

		Assert.IsNotNull(host.Start(list: 0, index: 1));
		CollectionAssert.AreEqual(new object[] { "b", "d" }, host.Request!.Session.Items.ToArray());

		DragDropAttacher list = host.AttacherOf(0);

		_ = list.HandleDragOver(host.OverItem(0, index: 4, LowerHalf));
		_ = list.HandleDrop(host.OverItem(0, index: 4, LowerHalf));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", new[] { "a", "c", "e", "b", "d" }), string.Join(",", host.Items[0]));
		CollectionAssert.AreEqual(new object[] { "b", "d" }, host.SelectedOf(0).ToArray());
	}

	[TestMethod]
	public void ADropThatLeavesTheListAsItIs_IsRefusedWithNoIndicator()
	{
		using DragDropListTestHost host = new();

		_ = host.Start(list: 0, index: 1);

		DragDropAttacher list = host.AttacherOf(0);

		TransferEffects effect = list.HandleDragOver(host.OverItem(0, index: 1, LowerHalf));

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.IsFalse(host.IsLineShown(0));

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void APointerBelowTheLastItem_DropsAfterTheLastItem()
	{
		using DragDropListTestHost host = new(itemCount: 3, listHeight: 300.0);

		_ = host.Start(list: 0, index: 0);

		DragDropAttacher list = host.AttacherOf(0);
		ItemBounds last = host.BoundsOf(0, index: 2);

		Assert.AreEqual(TransferEffects.Move, list.HandleDragOver(host.Over(last.Left + 5.0, last.Top + last.Height + 40.0)));
		Assert.AreEqual(2, list.State.IndicatorIndex);
		Assert.IsTrue(list.State.IsIndicatorBelow);

		_ = list.HandleDrop(host.Over(last.Left + 5.0, last.Top + last.Height + 40.0));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", new[] { "b", "c", "a" }), string.Join(",", host.Items[0]));
	}

	[TestMethod]
	public void TwoListsUnderOneHub_ExchangeItemsByMove_AndByCopyWithTheCopyKey()
	{
		DragHub hub = new();
		ListDropOptions options = ListDropOptions.Default with { CloneItem = item => $"{item}2" };

		using DragDropListTestHost host = new(listCount: 2, itemCount: 3);

		DragDropBehavior.SetHub(host.Panel, hub);

		foreach (ListBox box in host.Lists)
		{
			DragDropBehavior.SetSourcePolicy(box, new ListDragSourcePolicy(options: options));
			DragDropBehavior.SetDropPolicy(box, new ListDropPolicy(options));
		}

		_ = host.Start(list: 0, index: 1);

		DragDropAttacher second = host.AttacherOf(1);

		Assert.AreEqual(TransferEffects.Copy, second.HandleDragOver(host.OverItem(list: 1, index: 0, along: UpperHalf, modifiers: InputModifiers.Control)));
		Assert.AreEqual(TransferEffects.Move, second.HandleDragOver(host.OverItem(1, index: 0, UpperHalf)));

		Assert.AreEqual(TransferEffects.Copy, second.HandleDrop(host.OverItem(list: 1, index: 0, along: UpperHalf, modifiers: InputModifiers.Control)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Copy);

		Assert.AreEqual(string.Join(",", new[] { "a", "b", "c" }), string.Join(",", host.Items[0]));
		Assert.AreEqual(string.Join(",", new[] { "b2", "a", "b", "c" }), string.Join(",", host.Items[1]));

		_ = host.Start(list: 0, index: 2);

		Assert.AreEqual(TransferEffects.Move, second.HandleDrop(host.OverItem(1, index: 3, LowerHalf)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", new[] { "a", "b" }), string.Join(",", host.Items[0]));
		Assert.AreEqual(string.Join(",", new[] { "b2", "a", "b", "c", "c" }), string.Join(",", host.Items[1]));
	}

	[TestMethod]
	public void ASourceUnderAnotherHub_IsRefusedWithTheReason_AndTheMismatchIsReportedOnce()
	{
		using DragDropListTestHost host = new(listCount: 2);

		List<Exception> faults = [];

		DragDropBehavior.SetHub(host.Lists[0], new DragHub());
		DragDropBehavior.SetHub(host.Lists[1], new DragHub());

		DragDropBehavior.SetReportFault(host.Lists[1], faults.Add);

		_ = host.Start(list: 0, index: 0);

		DragDropAttacher second = host.AttacherOf(1);

		Assert.AreEqual(TransferEffects.None, second.HandleDragOver(host.OverItem(1, index: 1, UpperHalf)));
		Assert.AreEqual(TransferEffects.None, second.HandleDragOver(host.OverItem(1, index: 1, LowerHalf)));

		Assert.AreEqual("The source belongs to another drag hub", host.HintOf(1));
		Assert.HasCount(1, faults);
		Assert.IsInstanceOfType<InvalidOperationException>(faults[0]);

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void ALeaveThatAnEnterFollowsAtOnce_EndsNoHover_AndALeaveAlone_EndsIt()
	{
		using DragDropListTestHost host = new();

		_ = host.Start(list: 0, index: 0);

		DragDropAttacher list = host.AttacherOf(0);

		_ = list.HandleDragOver(host.OverItem(0, index: 2, UpperHalf));

		list.HandleDragLeave();

		_ = list.HandleDragOver(host.OverItem(0, index: 3, UpperHalf));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsTrue(list.State.IsOver, "The leave of one item and the enter of the next arrive together.");
		Assert.IsNotNull(list.Adorner);

		list.HandleDragLeave();

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsFalse(list.State.IsOver);
		Assert.IsNull(list.Adorner);

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void APressOnASelectedItemOfASelection_WaitsForTheRelease_AndThenSelectsThatItemAlone()
	{
		using DragDropListTestHost host = new();

		host.Select(list: 0, 0, 1, 2);

		Assert.IsTrue(host.Press(list: 0, index: 1), "The control must not see the press, or it would select the one item at once.");
		Assert.HasCount(3, host.SelectedOf(0));

		host.Release(list: 0, index: 1);

		CollectionAssert.AreEqual(new object[] { "b" }, host.SelectedOf(0).ToArray());
	}

	[TestMethod]
	public void AControlPressOnASelectedItemOfASelection_WaitsForTheRelease_AndThenTogglesThatItem()
	{
		using DragDropListTestHost host = new();

		host.Select(list: 0, 0, 1, 2);

		Assert.IsTrue(host.Press(list: 0, index: 1, InputModifiers.Control));
		Assert.HasCount(3, host.SelectedOf(0));

		host.Release(list: 0, index: 1, InputModifiers.Control);

		CollectionAssert.AreEqual(new object[] { "a", "c" }, host.SelectedOf(0).ToArray());
	}

	[TestMethod]
	public void AControlDragOfASelection_CarriesTheWholeSelection()
	{
		using DragDropListTestHost host = new();

		host.Select(list: 0, 0, 1, 2);

		Assert.IsNotNull(host.Start(list: 0, index: 1, InputModifiers.Control));
		CollectionAssert.AreEqual(new object[] { "a", "b", "c" }, host.Request!.Session.Items.ToArray());

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void APressOnAnUnselectedItemOrOnASingleSelection_LeavesThePressToTheControl()
	{
		using DragDropListTestHost host = new();

		Assert.IsFalse(host.Press(list: 0, index: 3));

		host.Select(list: 0, 1);

		Assert.IsFalse(host.Press(list: 0, index: 1));
		Assert.IsFalse(host.Press(list: 0, index: 2, InputModifiers.Shift));
	}

	[TestMethod]
	public void AMoveBelowTheThreshold_StartsNoDrag()
	{
		using DragDropListTestHost host = new();

		_ = host.Press(list: 0, index: 0);

		(double x, double y) = host.Point(0, index: 0, along: 0.5);

		host.AttacherOf(0).HandleMove(new SourceInput(X: x + 1.0, Y: y + 1.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null));

		Assert.IsNull(host.Request);
	}

	[TestMethod]
	public void TheKeys_MoveTheSelectedItemsByOnePlace_ThroughThePolicyOfTheList()
	{
		using DragDropListTestHost host = new();

		host.Select(list: 0, 1);

		Assert.IsTrue(host.AttacherOf(0).HandleKey(1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", new[] { "a", "c", "b", "d" }), string.Join(",", host.Items[0]));
		CollectionAssert.AreEqual(new object[] { "b" }, host.SelectedOf(0).ToArray());

		Assert.IsTrue(host.AttacherOf(0).HandleKey(-1));
		Assert.IsTrue(host.AttacherOf(0).HandleKey(-1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", new[] { "b", "a", "c", "d" }), string.Join(",", host.Items[0]));
	}

	[TestMethod]
	public void TheKeys_AtTheEndOfTheList_TakeTheKeyAndChangeNothing()
	{
		using DragDropListTestHost host = new();

		host.Select(list: 0, 3);

		Assert.IsTrue(host.AttacherOf(0).HandleKey(1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", new[] { "a", "b", "c", "d" }), string.Join(",", host.Items[0]));
	}

	[TestMethod]
	public void TheKeys_AreRefusedByAPolicyThatRefusesTheDrop_AndTurnOffWithTheirProperty()
	{
		using DragDropListTestHost host = new();

		host.Select(list: 0, 1);

		DragDropBehavior.SetDropPolicy(host.Lists[0], new RefusingPolicy());

		Assert.IsTrue(host.AttacherOf(0).HandleKey(1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", new[] { "a", "b", "c", "d" }), string.Join(",", host.Items[0]));

		DragDropBehavior.SetDropPolicy(host.Lists[0], null);
		DragDropBehavior.SetReordersWithKeys(host.Lists[0], false);

		Assert.IsFalse(host.AttacherOf(0).HandleKey(1));
	}

	[TestMethod]
	public void ADragNearTheEdge_ScrollsTheListWhileThePointerRests()
	{
		using DragDropListTestHost host = new(itemCount: 80, listHeight: 160.0);

		_ = host.Start(list: 0, index: 0);

		DragDropAttacher list = host.AttacherOf(0);
		double bottom = host.GetHeight(0);

		_ = list.HandleDragOver(host.Over(40.0, bottom - 4.0));

		Assert.IsGreaterThan(0.0, list.State.AutoScrollStep);

		DispatcherTestHelpers.PumpFrames(TimeSpan.FromMilliseconds(500.0));

		Assert.IsGreaterThan(0.0, host.GetScrollOffset(0), "The frame timer scrolls toward the edge that the pointer is near.");

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void AnElementThatIsNoItemsControl_DragsWhatItsSourcePolicySupplies()
	{
		Border source = new() { DataContext = "payload" };

		DragDropBehavior.SetIsDragSource(source, true);
		DragDropBehavior.SetSourcePolicy(source, new ListDragSourcePolicy());

		using HostWindow window = TestHost.ShowInHostWindow(source);

		SystemDragRequest? request = null;

		DragDropAttacher attacher = DragDropBehavior.Attach(source,

		(_, _, drag) =>
		{
			request = drag;
			return Task.FromResult(TransferEffects.None);
		});

		Assert.IsFalse(attacher.HandlePress(new SourceInput(X: 4.0, Y: 4.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null)));

		attacher.HandleMove(new SourceInput(X: 30.0, Y: 30.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsNotNull(request);
		CollectionAssert.AreEqual(new object[] { "payload" }, request.Session.Items.ToArray());

		attacher.Dispose();
	}

	[TestMethod]
	public void TakingBothRolesOff_RemovesTheAttacher_AndTheHandlersWithIt()
	{
		using DragDropListTestHost host = new();

		DragDropBehavior.SetIsDragSource(host.Lists[0], false);

		Assert.IsNotNull(DragDropBehavior.GetAttacher(host.Lists[0]));

		DragDropBehavior.SetIsDropTarget(host.Lists[0], false);

		Assert.IsNull(DragDropBehavior.GetAttacher(host.Lists[0]));
	}

	private sealed class RefusingPolicy : IDropPolicy
	{
		public DropDecision Decide(DropRequest request) => DropDecision.Reject("Refused by the host.");

		public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken) =>
			Task.FromResult(TransferResult.Canceled());
	}
}
