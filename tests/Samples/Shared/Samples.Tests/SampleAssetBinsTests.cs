using System.IO;
using Nickelony.Toolkit.TreeList;

#if AVALONIAEDIT
namespace Nickelony.Samples.Avalonia.Tests;

#else
namespace Nickelony.Samples.Wpf.Tests;

#endif

/// <summary>Covers the two asset lists, which hold items of different types and exchange them through one drag hub.</summary>
[STATestClass]
public sealed class SampleAssetBinsTests
{
	private const TransferEffects MoveOrCopy = TransferEffects.Move | TransferEffects.Copy;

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

				TreeListDragRequest request = bins.ModelsDrag.StartDrag()!;
				TreeListDragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				TransferEffects effect = bins.SlotsDrag.HandleDragOver(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy, pointerY: 100.0, viewportHeight: 400.0);
				TreeListDropResult drop = bins.SlotsDrag.HandleDrop(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

				bins.ModelsDrag.HandleDragFinished(drop.Effect);
				TransferResult result = await drop.Completion;

				Assert.AreEqual(TransferEffects.Copy, request.AllowedEffects);
				Assert.AreEqual(TransferEffects.Copy, effect);
				Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

				CollectionAssert.AreEqual(new object[] { 11, 12 }, result.NewKeys.ToArray());
				CollectionAssert.AreEqual(new[] { 11, 12 }, bins.Slots.SelectedKeys.ToArray());
				CollectionAssert.AreEqual(new[] { "Existing slot", "Lara", "Wolf" }, bins.SlotItems.Select(slot => slot.Label).ToArray());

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

				TreeListDragRequest request = bins.ModelsDrag.StartDrag()!;
				TreeListDragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);
				TreeListHit aboveFirstSlot = new(RowIndex: 0, YFraction: 0.1, XOffset: 20.0, SegmentIndex: -1);

				TreeListDropResult drop = bins.SlotsDrag.HandleDrop(payload, hit: aboveFirstSlot, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy);

				bins.ModelsDrag.HandleDragFinished(drop.Effect);
				_ = await drop.Completion;

				CollectionAssert.AreEqual(new[] { "Bear", "Existing slot" }, bins.SlotItems.Select(slot => slot.Label).ToArray());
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

				TreeListDragRequest request = bins.ModelsDrag.StartDrag()!;
				TreeListDragPayload payload = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				TransferEffects effect = bins.SlotsDrag.HandleDragOver(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move, pointerY: 100.0, viewportHeight: 400.0);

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

				TreeListDragRequest request = bins.ModelsDrag.StartDrag()!;
				TreeListDragPayload models = workbench.DragHub.ReadPayload(request.DescriptorText, [], null);

				TransferEffects overExplorer = workbench.Explorer.Coordinator.HandleDragOver(payload: models, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy, pointerY: 100.0, viewportHeight: 400.0);

				bins.ModelsDrag.HandleDragFinished(TransferEffects.None);
				_ = await request.Session.Completion;

				TreeListDragPayload files = workbench.DragHub.ReadPayload(null, [Path.Combine(directory.Path, "README.md")], null);
				TransferEffects overSlots = bins.SlotsDrag.HandleDragOver(payload: files, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: MoveOrCopy, pointerY: 100.0, viewportHeight: 400.0);

				Assert.AreEqual(TransferEffects.None, overExplorer);
				Assert.AreEqual(TransferEffects.None, overSlots);
			}
		);
	}
}
