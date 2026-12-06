using System.Collections;
using System.Collections.Specialized;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Adapters;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the policies of the plain lists: the build steps that stay in their phase, and the shelf that takes models
/// and files.
/// </summary>
[STATestClass]
public sealed class SampleDragListSetTests
{
	private static DragPayload Dragging(IList<object> items, IList? origin, IDragSourcePolicy policy, TransferEffects[] allowed)
	{
		DragHub hub = new();

		SystemDragRequest request = new DragSourceCoordinator(hub, policy).StartDrag(
			source: "list",
			items: [.. items],
			itemType: items[0].GetType(),
			firstItemLabel: "first",
			keys: null,
			origin
		)!;

		Assert.IsTrue(allowed.All(effect => (request.AllowedEffects & effect) == effect));

		return hub.ReadPayload(request.DescriptorText, [], null);
	}

	private static DropRequest Drop(
		DragPayload payload,
		IList target,
		object? targetItem,
		int insertIndex,
		InputModifiers modifiers = InputModifiers.None,
		TransferEffects allowed = TransferEffects.Move | TransferEffects.Copy
	)
	{
		return new DropRequest(
			payload,
			Position: new DropPosition(TargetKey: null, DropPlacementKind.Before, Level: 0),
			modifiers,
			AllowedEffects: allowed
		)
		{
			TargetItem = targetItem,
			TargetList = target,
			InsertIndex = insertIndex,
		};
	}

	[TestMethod]
	public void AStepDroppedBesideAStepOfAnotherPhase_IsRefusedWithTheReason_AndOneInsideItsPhaseMoves()
	{
		SampleDragListSet lists = new();
		SampleStep unit = lists.Steps[2];
		DragPayload payload = Dragging(items: [unit], origin: lists.Steps, policy: new ListDragSourcePolicy(), allowed: [TransferEffects.Move]);

		DropDecision across = lists.StepDrop.Decide(Drop(payload, target: lists.Steps, targetItem: lists.Steps[4], insertIndex: 4));

		Assert.IsFalse(across.IsAccepted);
		Assert.AreEqual("A step stays in its phase, Pack.", across.Reason);

		DropDecision inside = lists.StepDrop.Decide(Drop(payload, target: lists.Steps, targetItem: lists.Steps[3], insertIndex: 4));

		Assert.AreEqual(TransferEffects.Move, inside.Effect);
	}

	[TestMethod]
	public async Task AReorderOfOneStep_RaisesOneMoveOfTheCollection()
	{
		SampleDragListSet lists = new();
		List<NotifyCollectionChangedAction> actions = [];

		lists.Steps.CollectionChanged += (_, e) => actions.Add(e.Action);

		DragPayload payload = Dragging(
			items: [lists.Steps[0]],
			origin: lists.Steps,
			policy: new ListDragSourcePolicy(),
			allowed: [TransferEffects.Move]
		);

		DropRequest request = Drop(payload, target: lists.Steps, targetItem: lists.Steps[1], insertIndex: 2);
		DropDecision decision = lists.StepDrop.Decide(request);

		TransferResult result = await lists.StepDrop.DropAsync(request, decision, CancellationToken.None);

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.AreSequenceEqual([NotifyCollectionChangedAction.Move], actions);

		Assert.AreEqual("Build", lists.Steps[0].Name);
		Assert.AreEqual("Restore", lists.Steps[1].Name);
	}

	[TestMethod]
	public async Task FilesDroppedOnTheShelf_BecomeModelsAtTheDropIndex()
	{
		SampleDragListSet lists = new();
		DragPayload payload = new DragHub().ReadPayload(descriptorText: null, filePaths: ["C:\\work\\Panther.wad", "C:\\work\\Hawk.wad"], text: null);
		DropRequest request = Drop(payload, target: lists.Shelf, targetItem: lists.Shelf[1], insertIndex: 1);

		DropDecision decision = lists.ShelfDrop.Decide(request);

		Assert.AreEqual(TransferEffects.Copy, decision.Effect);
		Assert.AreEqual("Add 2 files to the shelf", decision.Hint);

		TransferResult result = await lists.ShelfDrop.DropAsync(request, decision, CancellationToken.None);

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.AreSequenceEqual(["Lara", "Panther.wad", "Hawk.wad", "Wolf", "Bear"], [.. lists.Shelf.Select(model => model.Name)]);
	}

	[TestMethod]
	public async Task AModelOfTheReferenceList_DropsOnTheShelfAsACopy()
	{
		SampleDragListSet lists = new();
		SampleModel model = new(10, "Lara");

		DragPayload payload = Dragging(
			items: [model],
			origin: null,
			policy: new ListDragSourcePolicy(SampleAssetBins.ModelsKind, ListDropOptions.Default with { CloneItem = static item => item }),
			allowed: [TransferEffects.Copy]
		);

		DropRequest request = Drop(payload, target: lists.Shelf, targetItem: null, insertIndex: 0, allowed: TransferEffects.Copy);

		DropDecision decision = lists.ShelfDrop.Decide(request);

		Assert.AreEqual(TransferEffects.Copy, decision.Effect);

		_ = await lists.ShelfDrop.DropAsync(request, decision, CancellationToken.None);

		Assert.AreSame(model, lists.Shelf[0]);
		Assert.HasCount(4, lists.Shelf);
	}

	[TestMethod]
	public async Task AModelOfTheShelf_MovesToTheSpareList_AndCopiesWithTheCopyKey()
	{
		SampleDragListSet lists = new();
		SampleModel lara = lists.Shelf[0];

		DragPayload payload = Dragging(
			items: [lara],
			origin: lists.Shelf,
			policy: lists.ModelSource,
			allowed: [TransferEffects.Move, TransferEffects.Copy]
		);

		DropRequest copy = Drop(payload, target: lists.Spare, targetItem: null, insertIndex: 0, modifiers: InputModifiers.Primary);
		DropDecision copyDecision = lists.SpareDrop.Decide(copy);

		Assert.AreEqual(TransferEffects.Copy, copyDecision.Effect);

		_ = await lists.SpareDrop.DropAsync(copy, copyDecision, CancellationToken.None);

		Assert.HasCount(3, lists.Shelf);
		Assert.AreSame(lara, lists.Spare[0]);

		DropRequest move = Drop(payload, target: lists.Spare, targetItem: null, insertIndex: 3);
		DropDecision moveDecision = lists.SpareDrop.Decide(move);

		_ = await lists.SpareDrop.DropAsync(move, moveDecision, CancellationToken.None);

		Assert.HasCount(2, lists.Shelf);
		Assert.HasCount(4, lists.Spare);
	}
}
