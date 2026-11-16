using System.IO;
using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.DragAndDrop.Adapters;
using Nickelony.Toolkit.TreeList;

#if AVALONIA
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>
/// Covers the two asset lists, which hold items of different types and exchange them through one drag hub.
/// </summary>
[STATestClass]
public sealed class SampleAssetBinsTests
{
	private const TransferEffects MoveOrCopy = TransferEffects.Move | TransferEffects.Copy;

	// Copies the first two models into the slots, which then hold "Existing slot", "Lara" and "Wolf" under the ids 10, 11 and 12.
	private static async Task CopyTwoModelsAsync(SampleWorkbench workbench)
	{
		SampleAssetBins bins = workbench.Assets;

		bins.Models.SelectRow(0, InputModifiers.None);
		bins.Models.SelectRow(1, InputModifiers.Shift);

		bins.ModelsDrag.HandlePress(1, InputModifiers.None);

		SystemDragRequest request = bins.ModelsDrag.StartDrag()!;
		DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);
		DropResult drop = bins.SlotsDrag.HandleDrop(payload, hit: DropHit.None, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

		bins.ModelsDrag.HandleDragFinished(drop.Effect);
		_ = await drop.Completion;
	}

	// Drags the slots at these rows within the slot list and drops them where the pointer is, as the user does with the mouse.
	private static async Task<TransferResult> DragSlotsAsync(SampleWorkbench workbench, int[] rows, DropHit target)
	{
		SampleAssetBins bins = workbench.Assets;

		bins.Slots.SelectRow(rows[0], InputModifiers.None);

		foreach (int row in rows.Skip(1))
			bins.Slots.SelectRow(row, InputModifiers.Control);

		bins.SlotsDrag.HandlePress(rows[^1], InputModifiers.None);

		SystemDragRequest request = bins.SlotsDrag.StartDrag()!;
		DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);
		DropResult drop = bins.SlotsDrag.HandleDrop(payload, hit: target, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

		bins.SlotsDrag.HandleDragFinished(drop.Effect);
		return await drop.Completion;
	}

	[TestMethod]
	public async Task DroppingModelsOnTheSlots_CopiesThemUnderFreeIds_AndSelectsTheNewKeys()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleAssetBins bins = workbench.Assets;

				// The first two models carry ids 10 and 11, and the slots hold 10 already.
				bins.Models.SelectRow(0, InputModifiers.None);
				bins.Models.SelectRow(1, InputModifiers.Shift);

				bins.ModelsDrag.HandlePress(1, InputModifiers.None);

				SystemDragRequest request = bins.ModelsDrag.StartDrag()!;
				DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				TransferEffects effect = bins.SlotsDrag.HandleDragOver(
					payload,
					hit: DropHit.None,
					modifiers: InputModifiers.None,
					allowedEffects: MoveOrCopy,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				DropResult drop = bins.SlotsDrag.HandleDrop(payload, hit: DropHit.None, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

				bins.ModelsDrag.HandleDragFinished(drop.Effect);
				TransferResult result = await drop.Completion;

				Assert.AreEqual(TransferEffects.Copy, request.AllowedEffects);
				Assert.AreEqual(TransferEffects.Copy, effect);
				Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

				Assert.AreSequenceEqual([11, 12], [.. result.NewKeys]);
				Assert.AreSequenceEqual([11, 12], [.. bins.Slots.SelectedKeys]);
				Assert.AreSequenceEqual(["Existing slot", "Lara", "Wolf"], [.. bins.SlotItems.Select(slot => slot.Label)]);

				Assert.AreEqual(2, bins.Models.SelectedCount);
			}
		);
	}

	[TestMethod]
	public async Task DroppingAModelOnTheUpperHalfOfASlot_InsertsItBeforeThatSlot()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleAssetBins bins = workbench.Assets;

				bins.Models.SelectRow(2, InputModifiers.None);
				bins.ModelsDrag.HandlePress(2, InputModifiers.None);

				SystemDragRequest request = bins.ModelsDrag.StartDrag()!;
				DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);
				DropHit aboveFirstSlot = new(ItemIndex: 0, Fraction: 0.1, Offset: 20.0, SegmentIndex: -1);

				DropResult drop = bins.SlotsDrag.HandleDrop(payload, hit: aboveFirstSlot, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

				bins.ModelsDrag.HandleDragFinished(drop.Effect);
				_ = await drop.Completion;

				Assert.AreSequenceEqual(["Bear", "Existing slot"], [.. bins.SlotItems.Select(slot => slot.Label)]);
			}
		);
	}

	[TestMethod]
	public async Task DraggingASlotWithinTheSlots_ReordersThemAndSelectsTheMovedOnes()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleAssetBins bins = workbench.Assets;

				await CopyTwoModelsAsync(workbench);

				Assert.AreSequenceEqual(["Existing slot", "Lara", "Wolf"], [.. bins.SlotItems.Select(slot => slot.Label)]);

				// Wolf goes above the first slot, and then the first two slots go below the last one.
				TransferResult first = await DragSlotsAsync(
					workbench,
					rows: [2],
					target: new DropHit(ItemIndex: 0, Fraction: 0.1, Offset: 20.0, SegmentIndex: -1)
				);

				Assert.AreEqual(TransferOutcome.Completed, first.Outcome);
				Assert.AreEqual(TransferEffects.Move, first.Effect);

				Assert.AreSequenceEqual(["Wolf", "Existing slot", "Lara"], [.. bins.SlotItems.Select(slot => slot.Label)]);
				Assert.AreSequenceEqual([12], [.. bins.Slots.SelectedKeys]);

				TransferResult second = await DragSlotsAsync(
					workbench,
					rows: [0, 1],
					target: new DropHit(ItemIndex: 2, Fraction: 0.9, Offset: 20.0, SegmentIndex: -1)
				);

				Assert.AreEqual(TransferOutcome.Completed, second.Outcome);

				Assert.AreSequenceEqual(["Lara", "Wolf", "Existing slot"], [.. bins.SlotItems.Select(slot => slot.Label)]);
				Assert.AreSequenceEqual([12, 10], [.. bins.Slots.SelectedKeys]);
			}
		);
	}

	[TestMethod]
	public async Task DraggingASlotToWhereItIs_IsRefusedAsNothingToDo()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleAssetBins bins = workbench.Assets;

				await CopyTwoModelsAsync(workbench);

				bins.Slots.SelectRow(1, InputModifiers.None);
				bins.SlotsDrag.HandlePress(1, InputModifiers.None);

				SystemDragRequest request = bins.SlotsDrag.StartDrag()!;
				DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				// The lower half of the slot above the dragged one, and the upper half of the slot below it, both land where the slot is.
				TransferEffects belowTheSlotAbove = bins.SlotsDrag.HandleDragOver(
					payload,
					hit: new DropHit(ItemIndex: 0, Fraction: 0.9, Offset: 20.0, SegmentIndex: -1),
					modifiers: InputModifiers.None,
					allowedEffects: MoveOrCopy,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				TransferEffects aboveTheSlotBelow = bins.SlotsDrag.HandleDragOver(
					payload,
					hit: new DropHit(ItemIndex: 2, Fraction: 0.1, Offset: 20.0, SegmentIndex: -1),
					modifiers: InputModifiers.None,
					allowedEffects: MoveOrCopy,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				bins.SlotsDrag.HandleDragFinished(TransferEffects.None);
				_ = await request.Session.Completion;

				Assert.AreEqual(TransferEffects.None, belowTheSlotAbove);
				Assert.AreEqual(TransferEffects.None, aboveTheSlotBelow);
			}
		);
	}

	[TestMethod]
	public async Task TheReferenceList_OffersACopyOnly_SoAMoveOnlyTargetRefusesIt()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleAssetBins bins = workbench.Assets;

				bins.Models.SelectRow(0, InputModifiers.None);
				bins.ModelsDrag.HandlePress(0, InputModifiers.None);

				SystemDragRequest request = bins.ModelsDrag.StartDrag()!;
				DragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				TransferEffects effect = bins.SlotsDrag.HandleDragOver(
					payload,
					hit: DropHit.None,
					modifiers: InputModifiers.None,
					allowedEffects: TransferEffects.Move,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				bins.ModelsDrag.HandleDragFinished(TransferEffects.None);
				_ = await request.Session.Completion;

				Assert.AreEqual(TransferEffects.None, effect);
			}
		);
	}

	[TestMethod]
	public async Task AModelDraggedOverTheExplorer_IsRefused_AndFilesDraggedOverTheSlotsAreRefused()
	{
		using var directory = new TemporaryDirectory("sample-");

		await SampleTestHost.RunWorkbenchAsync(
			directory,

			async workbench =>
			{
				SampleAssetBins bins = workbench.Assets;

				bins.Models.SelectRow(0, InputModifiers.None);
				bins.ModelsDrag.HandlePress(0, InputModifiers.None);

				SystemDragRequest request = bins.ModelsDrag.StartDrag()!;
				DragPayload models = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				TransferEffects overExplorer = workbench.Explorer.Coordinator.HandleDragOver(
					payload: models,
					hit: DropHit.None,
					modifiers: InputModifiers.None,
					allowedEffects: MoveOrCopy,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				bins.ModelsDrag.HandleDragFinished(TransferEffects.None);
				_ = await request.Session.Completion;

				DragPayload files = workbench.DragHub.ReadPayload(null, [Path.Combine(directory.Path, "README.md")], null);

				TransferEffects overSlots = bins.SlotsDrag.HandleDragOver(
					payload: files,
					hit: DropHit.None,
					modifiers: InputModifiers.None,
					allowedEffects: MoveOrCopy,
					pointerY: 100.0,
					viewportHeight: 400.0
				);

				Assert.AreEqual(TransferEffects.None, overExplorer);
				Assert.AreEqual(TransferEffects.None, overSlots);
			}
		);
	}
}
