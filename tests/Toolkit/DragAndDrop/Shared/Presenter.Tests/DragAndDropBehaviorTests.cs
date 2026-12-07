#if AVALONIA
using Avalonia.Controls;
using TestHost = Nickelony.Testing.AvaloniaToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Avalonia.Tests;

#else
using System.Windows.Controls;
using TestHost = Nickelony.Testing.WpfToolkitTestHost;

namespace Nickelony.Toolkit.DragAndDrop.Wpf.Tests;

#endif // AVALONIA

/// <summary>
/// Covers the built-in handler of the attached behavior on list boxes: the press and the threshold,
/// the place a drop lands, the effect by keys, the hover that a leave ends, the scroll, the keys and the hub.
/// </summary>
[STATestClass]
#if !AVALONIA
[TestCategory(TestCategories.InteractiveWindow)]
#endif
public sealed class DragAndDropBehaviorTests
{
	private const double UpperHalf = 0.25;
	private const double LowerHalf = 0.75;

	[TestMethod]
	public void ADragInsideOneList_ReordersItsItems_AndSelectsTheMovedItem()
	{
		using DragAndDropListTestHost host = new();

		Assert.IsNotNull(host.Start(list: 0, index: 0));

		DragAndDropAttacher list = host.AttacherOf(0);

		TransferEffects effect = list.HandleDragOver(host.OverItem(0, index: 2, LowerHalf));

		Assert.AreEqual(TransferEffects.Move, effect);
		Assert.AreEqual(DropIndicatorKind.Line, list.State.Indicator);
		Assert.AreEqual(2, list.State.IndicatorIndex);
		Assert.IsTrue(list.State.IsIndicatorBelow);
		Assert.IsTrue(host.IsLineShown(0));

		Assert.AreEqual(TransferEffects.Move, list.HandleDrop(host.OverItem(0, index: 2, LowerHalf)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", ["b", "c", "a", "d"]), string.Join(",", host.Items[0]));
		Assert.AreSequenceEqual(["a"], [.. host.SelectedOf(0)]);
		Assert.IsNull(list.Adorner, "A drop ends the hover and takes the indicator away.");
	}

	[TestMethod]
	public void ADragOfSeveralSelectedItems_MovesThemTogetherInTheOrderTheListShowsThem()
	{
		using DragAndDropListTestHost host = new(itemCount: 5);

		host.Select(list: 0, 3, 1);

		Assert.IsNotNull(host.Start(list: 0, index: 1));
		Assert.AreSequenceEqual(["b", "d"], [.. host.Request!.Session.Items]);

		DragAndDropAttacher list = host.AttacherOf(0);

		_ = list.HandleDragOver(host.OverItem(0, index: 4, LowerHalf));
		_ = list.HandleDrop(host.OverItem(0, index: 4, LowerHalf));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", ["a", "c", "e", "b", "d"]), string.Join(",", host.Items[0]));
		Assert.AreSequenceEqual(["b", "d"], [.. host.SelectedOf(0)]);
	}

	[TestMethod]
	public void ADropThatLeavesTheListAsItIs_IsRefusedWithNoIndicator()
	{
		using DragAndDropListTestHost host = new();

		_ = host.Start(list: 0, index: 1);

		DragAndDropAttacher list = host.AttacherOf(0);

		TransferEffects effect = list.HandleDragOver(host.OverItem(0, index: 1, LowerHalf));

		Assert.AreEqual(TransferEffects.None, effect);
		Assert.IsFalse(host.IsLineShown(0));

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void APointerBelowTheLastItem_DropsAfterTheLastItem()
	{
		using DragAndDropListTestHost host = new(itemCount: 3, listHeight: 300.0);

		_ = host.Start(list: 0, index: 0);

		DragAndDropAttacher list = host.AttacherOf(0);
		ItemBounds last = host.BoundsOf(0, index: 2);

		Assert.AreEqual(TransferEffects.Move, list.HandleDragOver(host.Over(last.Left + 5.0, last.Top + last.Height + 40.0)));
		Assert.AreEqual(2, list.State.IndicatorIndex);
		Assert.IsTrue(list.State.IsIndicatorBelow);

		_ = list.HandleDrop(host.Over(last.Left + 5.0, last.Top + last.Height + 40.0));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", ["b", "c", "a"]), string.Join(",", host.Items[0]));
	}

	[TestMethod]
	public void TwoListsUnderOneHub_ExchangeItemsByMove_AndByCopyWithTheCopyKey()
	{
		DragHub hub = new();
		ListDropOptions options = ListDropOptions.Default with { CloneItem = item => $"{item}2" };

		using DragAndDropListTestHost host = new(listCount: 2, itemCount: 3);

		DragAndDropBehavior.SetHub(host.Panel, hub);

		foreach (ListBox box in host.Lists)
		{
			DragAndDropBehavior.SetSourcePolicy(box, new ListDragSourcePolicy(options: options));
			DragAndDropBehavior.SetDropPolicy(box, new ListDropPolicy(options));
		}

		_ = host.Start(list: 0, index: 1);

		DragAndDropAttacher second = host.AttacherOf(1);

		Assert.AreEqual(
			TransferEffects.Copy,
			second.HandleDragOver(host.OverItem(list: 1, index: 0, along: UpperHalf, modifiers: InputModifiers.Primary))
		);

		Assert.AreEqual(TransferEffects.Move, second.HandleDragOver(host.OverItem(1, index: 0, UpperHalf)));

		Assert.AreEqual(
			TransferEffects.Copy,
			second.HandleDrop(host.OverItem(list: 1, index: 0, along: UpperHalf, modifiers: InputModifiers.Primary))
		);

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Copy);

		Assert.AreEqual(string.Join(",", ["a", "b", "c"]), string.Join(",", host.Items[0]));
		Assert.AreEqual(string.Join(",", ["b2", "a", "b", "c"]), string.Join(",", host.Items[1]));

		_ = host.Start(list: 0, index: 2);

		Assert.AreEqual(TransferEffects.Move, second.HandleDrop(host.OverItem(1, index: 3, LowerHalf)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", ["a", "b"]), string.Join(",", host.Items[0]));
		Assert.AreEqual(string.Join(",", ["b2", "a", "b", "c", "c"]), string.Join(",", host.Items[1]));
	}

	[TestMethod]
	public void ASourceUnderAnotherHub_IsRefusedWithTheReason_AndTheMismatchIsReportedOnce()
	{
		using DragAndDropListTestHost host = new(listCount: 2);

		List<Exception> faults = [];

		DragAndDropBehavior.SetHub(host.Lists[0], new DragHub());
		DragAndDropBehavior.SetHub(host.Lists[1], new DragHub());

		DragAndDropBehavior.SetReportFault(host.Lists[1], faults.Add);

		_ = host.Start(list: 0, index: 0);

		DragAndDropAttacher second = host.AttacherOf(1);

		Assert.AreEqual(TransferEffects.None, second.HandleDragOver(host.OverItem(1, index: 1, UpperHalf)));
		Assert.AreEqual(TransferEffects.None, second.HandleDragOver(host.OverItem(1, index: 1, LowerHalf)));

		Assert.AreEqual("The source belongs to another drag hub", host.HintOf(1));
		Assert.HasCount(1, faults);
		Assert.IsInstanceOfType<InvalidOperationException>(faults[0]);

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void TheReasonOfAMismatchedHub_IsTheTextOfTheOptions()
	{
		using DragAndDropListTestHost host = new(listCount: 2);

		DragAndDropBehavior.SetHub(host.Lists[0], new DragHub());
		DragAndDropBehavior.SetHub(host.Lists[1], new DragHub());

		DragAndDropBehavior.SetOptions(host.Lists[1], DragOptions.Default with { OtherHubText = "Anderer Hub" });

		_ = host.Start(list: 0, index: 0);

		Assert.AreEqual(TransferEffects.None, host.AttacherOf(1).HandleDragOver(host.OverItem(1, index: 1, UpperHalf)));
		Assert.AreEqual("Anderer Hub", host.HintOf(1));

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void TheHintOfAList_SitsBelowThePreviewOfTheDrag_WhateverListStartedIt()
	{
		using DragAndDropListTestHost host = new(listCount: 2);

		DragAndDropBehavior.SetHub(host.Lists[0], new DragHub());
		DragAndDropBehavior.SetHub(host.Lists[1], new DragHub());

		_ = host.Start(list: 0, index: 0);

		DropInput over = host.OverItem(1, index: 1, UpperHalf);

		Assert.AreEqual(TransferEffects.None, host.AttacherOf(1).HandleDragOver(over));

		double previewHeight = DragPreviewPresenter.ShownHeight;

		Assert.IsGreaterThan(0.0, previewHeight, "The drag from the first list shows a preview.");
		Assert.AreEqual(over.Y + 18.0 + previewHeight, host.AttacherOf(1).Adorner!.HintTop, "The hint of the second list lies below that preview.");

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void AHintOfAList_ThatDoesNotFitBelowThePreview_LiesAboveThePointer()
	{
		using DragAndDropListTestHost host = new(listCount: 2, listHeight: 70.0);

		DragAndDropBehavior.SetHub(host.Lists[0], new DragHub());
		DragAndDropBehavior.SetHub(host.Lists[1], new DragHub());

		_ = host.Start(list: 0, index: 0);

		DropInput over = host.OverItem(1, index: 1, UpperHalf);

		Assert.AreEqual(TransferEffects.None, host.AttacherOf(1).HandleDragOver(over));

		DropAdorner adorner = host.AttacherOf(1).Adorner!;
		double hintHeight = adorner.Hint.DesiredSize.Height;

		Assert.IsGreaterThan(0.0, hintHeight);
		Assert.IsGreaterThanOrEqualTo(0.0, adorner.HintTop);
		Assert.IsLessThanOrEqualTo(over.Y, adorner.HintTop + hintHeight, "The hint lies above the pointer, clear of the preview.");

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void ALeaveThatAnEnterFollowsAtOnce_EndsNoHover_AndALeaveAlone_EndsIt()
	{
		using DragAndDropListTestHost host = new();

		_ = host.Start(list: 0, index: 0);

		DragAndDropAttacher list = host.AttacherOf(0);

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
		using DragAndDropListTestHost host = new();

		host.Select(list: 0, 0, 1, 2);

		Assert.IsTrue(host.Press(list: 0, index: 1), "The control must not see the press, or it would select the one item at once.");
		Assert.HasCount(3, host.SelectedOf(0));

		host.Release(list: 0, index: 1);

		Assert.AreSequenceEqual(["b"], [.. host.SelectedOf(0)]);
	}

	[TestMethod]
	public void APrimaryPressOnASelectedItemOfASelection_WaitsForTheRelease_AndThenTogglesThatItem()
	{
		using DragAndDropListTestHost host = new();

		host.Select(list: 0, 0, 1, 2);

		Assert.IsTrue(host.Press(list: 0, index: 1, InputModifiers.Primary));
		Assert.HasCount(3, host.SelectedOf(0));

		host.Release(list: 0, index: 1, InputModifiers.Primary);

		Assert.AreSequenceEqual(["a", "c"], [.. host.SelectedOf(0)]);
	}

	[TestMethod]
	public void APrimaryDragOfASelection_CarriesTheWholeSelection()
	{
		using DragAndDropListTestHost host = new();

		host.Select(list: 0, 0, 1, 2);

		Assert.IsNotNull(host.Start(list: 0, index: 1, InputModifiers.Primary));
		Assert.AreSequenceEqual(["a", "b", "c"], [.. host.Request!.Session.Items]);

		host.EndDrag(TransferEffects.None);
	}

	[TestMethod]
	public void APressOnAnUnselectedItemOrOnASingleSelection_LeavesThePressToTheControl()
	{
		using DragAndDropListTestHost host = new();

		Assert.IsFalse(host.Press(list: 0, index: 3));

		host.Select(list: 0, 1);

		Assert.IsFalse(host.Press(list: 0, index: 1));
		Assert.IsFalse(host.Press(list: 0, index: 2, InputModifiers.Shift));
	}

	[TestMethod]
	public void AMoveBelowTheThreshold_StartsNoDrag()
	{
		using DragAndDropListTestHost host = new();

		_ = host.Press(list: 0, index: 0);

		(double x, double y) = host.Point(0, index: 0, along: 0.5);

		host.AttacherOf(0)
			.HandleMove(new SourceInput(X: x + 1.0, Y: y + 1.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null));

		Assert.IsNull(host.Request);
	}

	[TestMethod]
	public void TheKeys_MoveTheSelectedItemsByOnePlace_ThroughThePolicyOfTheList()
	{
		using DragAndDropListTestHost host = new();

		host.Select(list: 0, 1);

		Assert.IsTrue(host.AttacherOf(0).HandleKey(1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", ["a", "c", "b", "d"]), string.Join(",", host.Items[0]));
		Assert.AreSequenceEqual(["b"], [.. host.SelectedOf(0)]);

		Assert.IsTrue(host.AttacherOf(0).HandleKey(-1));
		Assert.IsTrue(host.AttacherOf(0).HandleKey(-1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", ["b", "a", "c", "d"]), string.Join(",", host.Items[0]));
	}

	[TestMethod]
	public void ADragOfOneOfTwoEqualItems_MovesTheItemThatWasPressed()
	{
		using DragAndDropListTestHost host = new(name: NameWithTwoEqualItems);

		object first = host.Items[0][0];
		object second = host.Items[0][3];

		Assert.AreNotSame(first, second);
		Assert.IsNotNull(host.Start(list: 0, index: 3));

		DragAndDropAttacher list = host.AttacherOf(0);

		Assert.AreEqual(TransferEffects.Move, list.HandleDragOver(host.OverItem(0, index: 2, UpperHalf)));
		Assert.AreEqual(TransferEffects.Move, list.HandleDrop(host.OverItem(0, index: 2, UpperHalf)));

		DispatcherTestHelpers.PumpUntilIdle();
		host.EndDrag(TransferEffects.Move);

		Assert.AreEqual(string.Join(",", ["a", "b", "a", "c"]), string.Join(",", host.Items[0]));
		Assert.AreSame(first, host.Items[0][0]);
		Assert.AreSame(second, host.Items[0][2]);
#if AVALONIA
		Assert.AreSame(second, host.SelectedOf(0).Single());
#endif // AVALONIA
	}

#if AVALONIA
	// The selection of WPF holds every item that equals a selected one, so only the selection model of Avalonia can pick one of two equal items.
	[TestMethod]
	public void TheKeys_MoveTheSelectedOneOfTwoEqualItems()
	{
		using DragAndDropListTestHost host = new(name: NameWithTwoEqualItems);

		object first = host.Items[0][0];
		object second = host.Items[0][3];

		ItemsControlSeam.SelectOnly(host.Lists[0], 3);

		Assert.IsTrue(host.AttacherOf(0).HandleKey(-1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", ["a", "b", "a", "c"]), string.Join(",", host.Items[0]));
		Assert.AreSame(first, host.Items[0][0]);
		Assert.AreSame(second, host.Items[0][2]);
	}
#endif // AVALONIA

	// Two items that are equal and are not the same instance, as two records with the same values are.
	private static string NameWithTwoEqualItems(int item)
	{
		return item switch
		{
			0 or 3 => new string('a', 1),
			1 => "b",
			_ => "c",
		};
	}

	[TestMethod]
	public void TheKeys_AtTheEndOfTheList_TakeTheKeyAndChangeNothing()
	{
		using DragAndDropListTestHost host = new();

		host.Select(list: 0, 3);

		Assert.IsTrue(host.AttacherOf(0).HandleKey(1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", ["a", "b", "c", "d"]), string.Join(",", host.Items[0]));
	}

	[TestMethod]
	public void TheKeys_AreRefusedByAPolicyThatRefusesTheDrop_AndTurnOffWithTheirProperty()
	{
		using DragAndDropListTestHost host = new();

		host.Select(list: 0, 1);

		DragAndDropBehavior.SetDropPolicy(host.Lists[0], new RefusingPolicy());

		Assert.IsTrue(host.AttacherOf(0).HandleKey(1));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.AreEqual(string.Join(",", ["a", "b", "c", "d"]), string.Join(",", host.Items[0]));

		DragAndDropBehavior.SetDropPolicy(host.Lists[0], null);
		DragAndDropBehavior.SetReorderWithKeys(host.Lists[0], false);

		Assert.IsFalse(host.AttacherOf(0).HandleKey(1));
	}

	[TestMethod]
	public void ADragNearTheEdge_ScrollsTheListWhileThePointerRests()
	{
		using DragAndDropListTestHost host = new(itemCount: 80, listHeight: 160.0);

		_ = host.Start(list: 0, index: 0);

		DragAndDropAttacher list = host.AttacherOf(0);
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

		DragAndDropBehavior.SetIsDragSource(source, true);
		DragAndDropBehavior.SetSourcePolicy(source, new ListDragSourcePolicy());

		using HostWindow window = TestHost.ShowInHostWindow(source);

		SystemDragRequest? request = null;

		DragAndDropAttacher attacher = DragAndDropBehavior.Attach(
			source,

			(_, _, drag) =>
			{
				request = drag;
				return Task.FromResult(TransferEffects.None);
			}
		);

		Assert.IsFalse(
			attacher.HandlePress(new SourceInput(X: 4.0, Y: 4.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null))
		);

		attacher.HandleMove(new SourceInput(X: 30.0, Y: 30.0, Modifiers: InputModifiers.None, IsPrimaryDown: true, Source: null, Event: null));

		DispatcherTestHelpers.PumpUntilIdle();

		Assert.IsNotNull(request);
		Assert.AreSequenceEqual(["payload"], [.. request.Session.Items]);

		attacher.Dispose();
	}

	[TestMethod]
	public void TakingBothRolesOff_RemovesTheAttacher_AndTheHandlersWithIt()
	{
		using DragAndDropListTestHost host = new();

		DragAndDropBehavior.SetIsDragSource(host.Lists[0], false);

		Assert.IsNotNull(DragAndDropBehavior.GetAttacher(host.Lists[0]));

		DragAndDropBehavior.SetIsDropTarget(host.Lists[0], false);

		Assert.IsNull(DragAndDropBehavior.GetAttacher(host.Lists[0]));
	}

	private sealed class RefusingPolicy : IDropPolicy
	{
		public DropDecision Decide(DropRequest request) => DropDecision.Reject("Refused by the host.");

		public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken) =>
			Task.FromResult(TransferResult.Canceled());
	}
}
