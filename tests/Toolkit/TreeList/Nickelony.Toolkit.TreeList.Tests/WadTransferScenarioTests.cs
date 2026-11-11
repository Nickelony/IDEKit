namespace Nickelony.Toolkit.TreeList.Tests;

/// <summary>
/// Moves objects between two trees with different item types, as a level editor copies the objects of a wad into another wad: the target decides
/// the effect and does the work, remaps ids that collide, and returns the new keys to select, and the read-only source offers a copy only.
/// </summary>
[TestClass]
public sealed class WadTransferScenarioTests
{
	private readonly TreeListDragHub _hub = new();
	private readonly List<WadObject> _objects = [new(10, "Lara"), new(11, "Wolf"), new(12, "Bear")];
	private readonly List<Slot> _slots = [new(10, "Existing", false)];

	private (TreeListController<WadObject, int> Controller, TreeListDragCoordinator<WadObject, int> Coordinator, ObjectSourcePolicy Policy) CreateSourceTree()
	{
		DelegateTreeListSource<WadObject, int> source = new(item => item.Id, () => _objects);

		TreeListController<WadObject, int> controller = new(
			source,
			new TreeListControllerHooks<WadObject> { DescribeItem = item => new TreeListItemDescriptor(item.Name) }
		);

		ObjectSourcePolicy policy = new();
		return (controller, new TreeListDragCoordinator<WadObject, int>(controller, _hub, policy), policy);
	}

	private (TreeListController<Slot, int> Controller, TreeListDragCoordinator<Slot, int> Coordinator, SlotDropPolicy Policy) CreateTargetTree()
	{
		DelegateTreeListSource<Slot, int> source = new(slot => slot.Id, () => _slots);

		TreeListController<Slot, int> controller = new(
			source,
			new TreeListControllerHooks<Slot> { DescribeItem = slot => new TreeListItemDescriptor(slot.Label) }
		);

		SlotDropPolicy policy = new(_slots, source);
		return (controller, new TreeListDragCoordinator<Slot, int>(controller, _hub, dropPolicy: policy), policy);
	}

	[TestMethod]
	public async Task DroppingObjectsOnAnotherTree_CopiesThemWithRemappedIdsAndSelectsTheNewKeys()
	{
		(TreeListController<WadObject, int> sourceTree, TreeListDragCoordinator<WadObject, int> sourceDrag, ObjectSourcePolicy sourcePolicy) = CreateSourceTree();
		(TreeListController<Slot, int> targetTree, TreeListDragCoordinator<Slot, int> targetDrag, SlotDropPolicy targetPolicy) = CreateTargetTree();

		using TreeListController<WadObject, int> sourceDisposable = sourceTree;
		using TreeListController<Slot, int> targetDisposable = targetTree;

		sourceTree.SelectRow(0, InputModifiers.None);
		sourceTree.SelectRow(1, InputModifiers.Shift);

		sourceDrag.HandlePress(1, InputModifiers.None);

		TreeListDragRequest request = sourceDrag.StartDrag()!;
		TreeListDragPayload payload = _hub.ReadPayload(request.DescriptorText, [], null);

		TransferEffects effect = targetDrag.HandleDragOver(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move | TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);
		TreeListDropResult drop = targetDrag.HandleDrop(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move | TransferEffects.Copy);

		sourceDrag.HandleDragFinished(drop.Effect);
		TransferResult result = await drop.Completion;

		Assert.AreEqual(TransferEffects.Copy, effect);
		Assert.AreEqual(TransferEffects.Copy, drop.Effect);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);

		CollectionAssert.AreEqual(new[] { "Existing", "Lara", "Wolf" }, targetTree.GetRows(0, 10).Select(row => row.Descriptor.Label).ToArray());
		CollectionAssert.AreEqual(new object[] { 11, 12 }, result.NewKeys.ToArray());
		CollectionAssert.AreEqual(new[] { 11, 12 }, targetTree.SelectedKeys.ToArray());

		Assert.HasCount(3, _objects);
		Assert.AreEqual(2, sourceTree.SelectedCount);
		Assert.AreEqual("wad", targetPolicy.LastSourceKind);
		Assert.HasCount(1, sourcePolicy.Completed);
		Assert.AreEqual(TransferOutcome.Completed, sourcePolicy.Completed[0].Outcome);
	}

	[TestMethod]
	public void TheReadOnlySource_OffersACopyOnly()
	{
		(TreeListController<WadObject, int> sourceTree, TreeListDragCoordinator<WadObject, int> sourceDrag, _) = CreateSourceTree();

		(TreeListController<Slot, int> targetTree, TreeListDragCoordinator<Slot, int> targetDrag, SlotDropPolicy targetPolicy) = CreateTargetTree();

		using TreeListController<WadObject, int> sourceDisposable = sourceTree;
		using TreeListController<Slot, int> targetDisposable = targetTree;

		targetPolicy.PreferredEffect = TransferEffects.Move;
		sourceTree.SelectRow(0, InputModifiers.None);
		sourceDrag.HandlePress(0, InputModifiers.None);

		TreeListDragRequest request = sourceDrag.StartDrag()!;
		TreeListDragPayload payload = _hub.ReadPayload(request.DescriptorText, [], null);

		TransferEffects effect = targetDrag.HandleDragOver(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Move | TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);

		Assert.AreEqual(TransferEffects.Copy, request.AllowedEffects);
		Assert.AreEqual(TransferEffects.None, effect);
	}

	[TestMethod]
	public void ADragFromAnUnrelatedTree_IsRefusedByThePolicyOfTheTarget()
	{
		(TreeListController<Slot, int> targetTree, TreeListDragCoordinator<Slot, int> targetDrag, _) = CreateTargetTree();
		using TreeListController<Slot, int> targetDisposable = targetTree;
		TreeListDragPayload files = _hub.ReadPayload(null, ["C:\\a.wad"], null);

		TransferEffects effect = targetDrag.HandleDragOver(payload: files, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);

		Assert.AreEqual(TransferEffects.None, effect);
	}

	[TestMethod]
	public async Task DroppingOnATreeOfAnotherHub_SeesAnExternalPayloadAndNoSession()
	{
		(TreeListController<WadObject, int> sourceTree, TreeListDragCoordinator<WadObject, int> sourceDrag, _) = CreateSourceTree();
		(TreeListController<Slot, int> targetTree, TreeListDragCoordinator<Slot, int> targetDrag, _) = CreateTargetTree();

		using TreeListController<WadObject, int> sourceDisposable = sourceTree;
		using TreeListController<Slot, int> targetDisposable = targetTree;

		sourceTree.SelectRow(0, InputModifiers.None);
		sourceDrag.HandlePress(0, InputModifiers.None);

		TreeListDragRequest request = sourceDrag.StartDrag()!;
		TreeListDragPayload payload = new TreeListDragHub().ReadPayload(request.DescriptorText, [], null);

		TransferEffects effect = targetDrag.HandleDragOver(payload, hit: TreeListHit.None, modifiers: InputModifiers.None, allowedEffects: TransferEffects.Copy, pointerY: 100.0, viewportHeight: 400.0);
		sourceDrag.HandleDragFinished(TransferEffects.None);
		await request.Session.Completion;

		Assert.IsTrue(payload.IsExternal);
		Assert.IsNotNull(payload.ForeignDescriptor);
		Assert.AreEqual("wad", payload.ForeignDescriptor.SourceKind);
		Assert.AreEqual(TransferEffects.None, effect);
	}

	private sealed record WadObject(int Id, string Name);

	private sealed record Slot(int Id, string Label, bool IsEmpty);

	private sealed class ObjectSourcePolicy : ITreeListDragSourcePolicy<WadObject, int>
	{
		public List<TransferResult> Completed { get; } = [];

		public string SourceKind => "wad";

		public TransferEffects GetAllowedEffects(IReadOnlyList<WadObject> items) => TransferEffects.Copy;

		public string? GetDragLabel(IReadOnlyList<WadObject> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<WadObject> items) => [];

		public void HandleDragCompleted(TreeListDragSession session, TransferResult result) => Completed.Add(result);
	}

	private sealed class SlotDropPolicy(List<Slot> slots, DelegateTreeListSource<Slot, int> source) : ITreeListDropPolicy<Slot, int>
	{
		public string? LastSourceKind { get; private set; }

		public TransferEffects PreferredEffect { get; set; } = TransferEffects.Copy;

		public DropDecision Decide(DropOffer<Slot, int> offer)
		{
			if (offer.Payload.Session is not { SourceKind: "wad" } || !offer.Payload.TryGetItems(out IReadOnlyList<WadObject> _))
				return DropDecision.Reject("Only wad objects can be dropped here.");

			LastSourceKind = offer.Payload.Session.SourceKind;
			return DropDecision.Accept(PreferredEffect);
		}

		public Task<TransferResult> DropAsync(DropOffer<Slot, int> offer, DropDecision decision, CancellationToken cancellationToken)
		{
			_ = offer.Payload.TryGetItems(out IReadOnlyList<WadObject> objects);
			List<object> newKeys = [];

			foreach (WadObject wadObject in objects)
			{
				int id = wadObject.Id;

				while (slots.Exists(slot => slot.Id == id))
					id++;

				slots.Add(new Slot(id, wadObject.Name, false));
				newKeys.Add(id);
			}

			source.RaiseChanged(new ItemsChangedEventArgs<int>());
			return Task.FromResult(TransferResult.Completed(TransferEffects.Copy, newKeys));
		}
	}
}
