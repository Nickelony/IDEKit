using Nickelony.Toolkit.DragAndDrop;
using Nickelony.Toolkit.TreeList;

namespace Nickelony.Samples;

/// <summary>
/// Two lists of different item types that exchange items by drag and drop.
/// </summary>
/// <remarks>
/// As a level editor copies the objects of a reference file into the file being edited, the target decides the effect, copies
/// the items under free ids, and returns the new keys to select.
/// The reference list is read-only, so it offers a copy and nothing else. The list being edited
/// also reorders its own slots by drag, with the index fix-up of <see cref="DropIndexOperations"/>. Both lists share
/// one <see cref="DragHub"/> with the explorer, and the explorer rejects a model and a slot, as the bins reject a file.
/// </remarks>
internal sealed class SampleAssetBins : IDisposable
{
	internal const string ModelsKind = "models";
	internal const string SlotsKind = "slots";

	private readonly List<SampleModel> _models = [new(10, "Lara"), new(11, "Wolf"), new(12, "Bear"), new(13, "Crow")];
	private readonly List<SampleSlot> _slots = [new(10, "Existing slot")];
	private readonly DelegateTreeListSource<SampleSlot, int> _slotSource;

	/// <param name="hub">Holds the drag that starts in one list for the other.</param>
	/// <param name="report">Receives the outcome of each copy out of the reference list.</param>
	/// <param name="reportFault">Receives the fault of a callback that a list contains.</param>
	internal SampleAssetBins(DragHub hub, Action<string> report, Action<Exception> reportFault)
	{
		var modelSource = new DelegateTreeListSource<SampleModel, int>(model => model.Id, () => _models);
		_slotSource = new DelegateTreeListSource<SampleSlot, int>(slot => slot.Id, () => _slots);

		Models = new TreeListController<SampleModel, int>(
			modelSource,

			new TreeListControllerHooks<SampleModel>
			{
				DescribeItem = model => new TreeListItemDescriptor($"{model.Name} ({model.Id})") { IsReadOnly = true },
			},

			reportFault: reportFault
		);

		Slots = new TreeListController<SampleSlot, int>(
			_slotSource,
			new TreeListControllerHooks<SampleSlot> { DescribeItem = slot => new TreeListItemDescriptor($"{slot.Label} ({slot.Id})") },
			reportFault: reportFault
		);

		ModelsDrag = new TreeListDragCoordinator<SampleModel, int>(
			controller: Models,
			hub,
			sourcePolicy: new ModelSourcePolicy(report),
			reportFault: reportFault
		);

		// The slots keep the order the user gives them, so a drop lands between two rows; the files of the explorer are sorted by name instead.
		SlotsDrag = new TreeListDragCoordinator<SampleSlot, int>(
			controller: Slots,
			hub,
			sourcePolicy: new SlotSourcePolicy(report),
			dropPolicy: new SlotDropPolicy(_slots, _slotSource),

			options: TreeListDragCoordinatorOptions.Default with
			{
				ZonePolicy = DropZonePolicy.Reorderable,
			},

			reportFault: reportFault
		);
	}

	/// <summary>The reference list, whose items can be copied out and never changed.</summary>
	internal TreeListController<SampleModel, int> Models { get; }

	internal TreeListDragCoordinator<SampleModel, int> ModelsDrag { get; }

	/// <summary>The list being edited, which takes copies of models.</summary>
	internal TreeListController<SampleSlot, int> Slots { get; }

	internal TreeListDragCoordinator<SampleSlot, int> SlotsDrag { get; }

	/// <summary>The slots of the edited list in their order.</summary>
	internal IReadOnlyList<SampleSlot> SlotItems => _slots;

	public void Dispose()
	{
		ModelsDrag.Dispose();
		SlotsDrag.Dispose();
		Models.Dispose();
		Slots.Dispose();
	}

	private sealed class ModelSourcePolicy(Action<string> report) : IDragSourcePolicy
	{
		public string SourceKind => ModelsKind;

		public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

		public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => TransferEffects.Copy;

		public string? GetDragLabel(IReadOnlyList<object> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => [];

		public void OnDragCompleted(DragSession session, TransferResult result)
		{
			// A drop on another application is a reported outcome that carries no keys, so only a completed drop counts.
			if (result.Outcome == TransferOutcome.Completed)
				report($"Copied {result.NewKeys.Count} {(result.NewKeys.Count == 1 ? "model" : "models")} into the slots");
		}
	}

	private sealed class SlotSourcePolicy(Action<string> report) : IDragSourcePolicy
	{
		public string SourceKind => SlotsKind;

		public IReadOnlyList<object> GetItems(DragSourceRequest request) => request.Items;

		public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => TransferEffects.Move;

		public string? GetDragLabel(IReadOnlyList<object> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => [];

		public void OnDragCompleted(DragSession session, TransferResult result)
		{
			// A drop on another application is a reported outcome that carries no keys, so only a completed drop counts.
			if (result.Outcome == TransferOutcome.Completed)
				report($"Moved {result.NewKeys.Count} {(result.NewKeys.Count == 1 ? "slot" : "slots")}");
		}
	}

	private sealed class SlotDropPolicy(List<SampleSlot> slots, DelegateTreeListSource<SampleSlot, int> source) : IDropPolicy
	{
		public DropDecision Decide(DropRequest request)
		{
			if (request.IsFromTarget && request.Payload.Session is { SourceKind: SlotsKind } moving)
			{
				return DropIndexOperations.IsNoOp(GetInsertIndex(request.Position), GetIndexes(moving))
					? DropDecision.Reject("The slots stay where they are.")
					: DropDecision.Accept(TransferEffects.Move);
			}

			return request.Payload.Session is { SourceKind: ModelsKind } && request.Payload.TryGetItems(out IReadOnlyList<SampleModel> _)
				? DropDecision.Accept(TransferEffects.Copy)
				: DropDecision.Reject("Only reference models can be dropped here.");
		}

		public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken)
		{
			return request.IsFromTarget && request.Payload.Session is { SourceKind: SlotsKind } moving
				? Task.FromResult(Reorder(moving, GetInsertIndex(request.Position)))
				: Task.FromResult(Copy(request));
		}

		// The drop lands where the pointer was: before or after the slot it was over, or at the end.
		private int GetInsertIndex(DropPosition position)
		{
			if (position.TargetKey is int targetId && slots.FindIndex(slot => slot.Id == targetId) is >= 0 and var target)
				return position.Placement == DropPlacementKind.Before ? target : target + 1;

			return slots.Count;
		}

		private int[] GetIndexes(DragSession moving) =>
			[.. moving.Keys.OfType<int>().Select(id => slots.FindIndex(slot => slot.Id == id)).Where(index => index >= 0).Order()];

		private TransferResult Reorder(DragSession moving, int insertIndex)
		{
			int[] indexes = GetIndexes(moving);

			if (DropIndexOperations.IsNoOp(insertIndex, indexes))
				return TransferResult.Canceled();

			SampleSlot[] moved = [.. indexes.Select(index => slots[index])];
			int at = DropIndexOperations.GetInsertionIndex(insertIndex, indexes);

			foreach (int index in indexes.Reverse())
				slots.RemoveAt(index);

			slots.InsertRange(at, moved);
			source.RaiseItemsChanged(new ItemsChangedEventArgs<int>());

			return TransferResult.Completed(TransferEffects.Move, [.. moved.Select(slot => (object)slot.Id)]);
		}

		private TransferResult Copy(DropRequest request)
		{
			_ = request.Payload.TryGetItems(out IReadOnlyList<SampleModel> models);
			List<object> newKeys = [];

			int index = GetInsertIndex(request.Position);

			foreach (SampleModel model in models)
			{
				int id = model.Id;

				// A model whose id is taken gets the next free one, so the copy never replaces a slot.
				while (slots.Exists(slot => slot.Id == id))
					id++;

				slots.Insert(index++, new SampleSlot(id, model.Name));
				newKeys.Add(id);
			}

			source.RaiseItemsChanged(new ItemsChangedEventArgs<int>());

			return TransferResult.Completed(TransferEffects.Copy, newKeys);
		}
	}
}

/// <summary>An item of the read-only reference list.</summary>
/// <param name="Id">The key of the model in its list.</param>
/// <param name="Name">The name the list shows.</param>
internal sealed record SampleModel(int Id, string Name)
{
	/// <summary>The name of the model, which a list shows and a drag preview carries.</summary>
	public override string ToString() => Name;
}

/// <summary>An item of the list being edited.</summary>
/// <param name="Id">
/// The key of the slot in its list, which a copied model keeps unless the list holds it already.
/// </param>
/// <param name="Label">The name the list shows.</param>
internal sealed record SampleSlot(int Id, string Label);
