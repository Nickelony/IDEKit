using System.Collections;
using System.Collections.ObjectModel;

namespace Nickelony.Toolkit.DragAndDrop.Tests;

[TestClass]
public sealed class ListDropPolicyTests
{
	private const TransferEffects Both = TransferEffects.Move | TransferEffects.Copy;

	private static DragPayload Dragging(IList? origin, ListDropOptions? options = null, params object[] items)
	{
		DragHub hub = new();
		DragSourceCoordinator source = new(hub, new ListDragSourcePolicy("things", options));
		SystemDragRequest request = source.StartDrag(source: "list", items, itemType: typeof(string), firstItemLabel: "first", keys: null, origin)!;

		return hub.ReadPayload(request.DescriptorText, [], null);
	}

	private static DropRequest Drop(
		DragPayload payload,
		IList? target,
		int insertIndex,
		InputModifiers modifiers = InputModifiers.None,
		TransferEffects allowed = Both,
		DragOptions? dragOptions = null
	)
	{
		return new(payload, Position: new DropPosition(TargetKey: null, DropPlacementKind.Before, Level: 0), modifiers, AllowedEffects: allowed)
		{
			TargetList = target,
			InsertIndex = insertIndex,
			Options = dragOptions ?? DragOptions.Default,
		};
	}

	private static async Task<TransferResult> RunAsync(IDropPolicy policy, DropRequest request)
	{
		DropDecision decision = policy.Decide(request);

		Assert.IsTrue(decision.IsAccepted, "The policy refused the drop.");
		return await policy.DropAsync(request, decision, CancellationToken.None);
	}

	[TestMethod]
	public async Task AReorderInsideOneList_MovesOneItemToTheInsertionPoint()
	{
		List<string> list = ["a", "b", "c", "d"];
		ListDropPolicy policy = new();

		TransferResult result = await RunAsync(policy, Drop(Dragging(list, items: "a"), list, insertIndex: 3));

		Assert.AreSequenceEqual(["b", "c", "a", "d"], list);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
		Assert.AreSequenceEqual(["a"], result.NewKeys.ToArray());
	}

	[TestMethod]
	public async Task AReorderInsideOneList_MovesSeveralItemsTogetherInTheirOrder()
	{
		List<string> list = ["a", "b", "c", "d", "e"];
		ListDropPolicy policy = new();

		TransferResult result = await RunAsync(policy, Drop(Dragging(list, items: ["a", "c"]), list, insertIndex: 4));

		Assert.AreSequenceEqual(["b", "d", "a", "c", "e"], list);
		Assert.AreSequenceEqual(["a", "c"], result.NewKeys.ToArray());
	}

	[TestMethod]
	public async Task AReorderToAnEarlierPlace_InsertsBeforeTheItemsThatStayBehind()
	{
		List<string> list = ["a", "b", "c", "d"];

		_ = await RunAsync(new ListDropPolicy(), Drop(Dragging(list, items: "d"), list, insertIndex: 1));

		Assert.AreSequenceEqual(["a", "d", "b", "c"], list);
	}

	[TestMethod]
	[DataRow(0)]
	[DataRow(1)]
	public void ADropThatLeavesTheListAsItIs_IsRefused(int insertIndex)
	{
		List<string> list = ["a", "b", "c"];

		DropDecision decision = new ListDropPolicy().Decide(Drop(Dragging(list, items: "a"), list, insertIndex));

		Assert.IsFalse(decision.IsAccepted);
	}

	[TestMethod]
	public void AReorderInsideOneList_OffersAMoveOnly()
	{
		List<string> list = ["a", "b", "c"];
		ListDropOptions options = ListDropOptions.Default with { CloneItem = item => item };

		DropDecision decision = new ListDropPolicy(options).Decide(
			Drop(payload: Dragging(list, options, items: "a"), target: list, insertIndex: 3, modifiers: InputModifiers.Primary)
		);

		Assert.AreEqual(TransferEffects.Move, decision.Effect);
	}

	[TestMethod]
	public async Task AMoveBetweenListsOfTheSameType_InsertsTheItemsAndRemovesThemFromTheOrigin()
	{
		List<string> origin = ["a", "b", "c"];
		List<string> target = ["x", "y"];

		TransferResult result = await RunAsync(new ListDropPolicy(), Drop(Dragging(origin, items: ["a", "c"]), target, insertIndex: 1));

		Assert.AreSequenceEqual(["x", "a", "c", "y"], target);
		Assert.AreSequenceEqual(["b"], origin);

		Assert.AreEqual(TransferEffects.Move, result.Effect);
	}

	[TestMethod]
	public async Task ACopyBetweenLists_InsertsAClonePerItemAndLeavesTheOrigin()
	{
		List<string> origin = ["a", "b"];
		List<string> target = ["x"];

		ListDropOptions options = ListDropOptions.Default with { CloneItem = item => item + "'" };

		DropRequest request = Drop(payload: Dragging(origin, options, items: ["a", "b"]), target, insertIndex: 1, modifiers: InputModifiers.Primary);
		TransferResult result = await RunAsync(new ListDropPolicy(options), request);

		Assert.AreSequenceEqual(["x", "a'", "b'"], target);
		Assert.AreSequenceEqual(["a", "b"], origin);

		Assert.AreEqual(TransferEffects.Copy, result.Effect);
		Assert.AreSequenceEqual(["a'", "b'"], result.NewKeys.ToArray());
	}

	[TestMethod]
	public void TheCopyKeys_AreThoseOfTheOptionsOnTheRequest()
	{
		List<string> origin = ["a"];
		List<string> target = [];

		ListDropOptions options = ListDropOptions.Default with { CloneItem = item => item + "'" };
		DragOptions shiftCopies = DragOptions.Default with { CopyModifiers = InputModifiers.Shift };

		DragPayload payload = Dragging(origin, options, items: "a");
		var policy = new ListDropPolicy(options);

		Assert.AreEqual(TransferEffects.Copy, policy.Decide(Drop(payload, target, insertIndex: 0, modifiers: InputModifiers.Shift, dragOptions: shiftCopies)).Effect);
		Assert.AreEqual(TransferEffects.Move, policy.Decide(Drop(payload, target, insertIndex: 0, modifiers: InputModifiers.Shift)).Effect, "The default keys copy with the primary modifier.");
	}

	[TestMethod]
	public void ACopyOfItemsThatDoNotClone_IsNotOffered()
	{
		List<string> origin = ["a"];
		List<string> target = [];

		DropDecision decision = new ListDropPolicy().Decide(
			Drop(payload: Dragging(origin, items: "a"), target, insertIndex: 0, modifiers: InputModifiers.Primary)
		);

		Assert.AreEqual(TransferEffects.Move, decision.Effect);
	}

	[TestMethod]
	public void ADropOnAListOfAnotherRuntimeType_IsRefused()
	{
		List<string> origin = ["a"];
		ObservableCollection<string> target = [];

		Assert.IsFalse(new ListDropPolicy().Decide(Drop(Dragging(origin, items: "a"), target, insertIndex: 0)).IsAccepted);
	}

	[TestMethod]
	public void ADropOfASourceWithoutAListOrFromOutsideTheHub_IsRefused()
	{
		List<string> target = [];
		ListDropPolicy policy = new();

		Assert.IsFalse(policy.Decide(Drop(Dragging(origin: null, items: "a"), target, insertIndex: 0)).IsAccepted);
		Assert.IsFalse(policy.Decide(Drop(new DragHub().ReadPayload(null, ["C:\\a.txt"], null), target, insertIndex: 0)).IsAccepted);
	}

	[TestMethod]
	public void ADropOnATargetWithoutAList_IsRefused()
	{
		List<string> origin = ["a"];
		Assert.IsFalse(new ListDropPolicy().Decide(Drop(Dragging(origin, items: "a"), target: null, insertIndex: 0)).IsAccepted);
	}

	[TestMethod]
	public async Task ATypedPolicy_ExchangesItemsBetweenListsOfDifferentTypes()
	{
		List<string> origin = ["a", "b"];
		ObservableCollection<string> target = ["x"];

		TransferResult result = await RunAsync(new ListDropPolicy<string>(), Drop(Dragging(origin, items: "b"), target, insertIndex: 0));

		Assert.AreSequenceEqual(["b", "x"], target);
		Assert.AreSequenceEqual(["a"], origin);

		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
	}

	[TestMethod]
	public void ATypedPolicy_RefusesItemsOfAnotherType()
	{
		List<object> origin = [1];
		List<string> target = [];

		Assert.IsFalse(new ListDropPolicy<string>().Decide(Drop(Dragging(origin, items: 1), target, insertIndex: 0)).IsAccepted);
	}

	[TestMethod]
	public async Task ATypedPolicy_InsertsTheItemsOfASourceThatNamesNoList_WithoutRemovingAnything()
	{
		List<string> target = ["x"];

		TransferResult result = await RunAsync(new ListDropPolicy<string>(), Drop(Dragging(origin: null, items: "a"), target, insertIndex: 1));

		Assert.AreSequenceEqual(["x", "a"], target);
		Assert.AreEqual(TransferEffects.Move, result.Effect);
	}

	[TestMethod]
	public async Task TheHooks_ChangeTheListsInsteadOfTheCallsOfTheList()
	{
		List<string> calls = [];
		List<string> list = ["a", "b", "c"];

		ListDropOptions options = ListDropOptions.Default with
		{
			Insert = (target, index, item) =>
			{
				calls.Add($"insert {item} at {index}");
				target.Insert(index, item);
			},

			Remove = (target, index) =>
			{
				calls.Add($"remove at {index}");
				target.RemoveAt(index);
			},
		};

		_ = await RunAsync(new ListDropPolicy(options), Drop(Dragging(list, options, items: ["a", "b"]), list, insertIndex: 3));

		Assert.AreSequenceEqual(["remove at 1", "remove at 0", "insert a at 1", "insert b at 2"], calls);
		Assert.AreSequenceEqual(["c", "a", "b"], list);
	}

	[TestMethod]
	public async Task TheMoveHook_ReordersOneItemInOneCall()
	{
		ObservableCollection<string> list = ["a", "b", "c"];
		int changes = 0;
		List<(int From, int To)> moves = [];

		list.CollectionChanged += (_, _) => changes++;

		ListDropOptions options = ListDropOptions.Default with
		{
			Move = (target, from, to) =>
			{
				moves.Add((from, to));
				((ObservableCollection<string>)target).Move(from, to);
			},
		};

		_ = await RunAsync(new ListDropPolicy(options), Drop(Dragging(list, options, items: "a"), list, insertIndex: 3));

		Assert.AreSequenceEqual(["b", "c", "a"], list);
		Assert.AreSequenceEqual([(0, 2)], moves);

		Assert.AreEqual(1, changes);
	}

	[TestMethod]
	public void TheHooks_RejectNull()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = ListDropOptions.Default with { Insert = null! });
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = ListDropOptions.Default with { Remove = null! });
	}

	[TestMethod]
	public void ADropInsideANode_AsksTheTargetToExpand_AndADropBesideItDoesNot()
	{
		List<string> list = ["a", "b", "c"];
		List<string> other = ["x"];

		DragPayload payload = Dragging(list, items: "a");

		DropRequest inside = Drop(payload, other, insertIndex: 1) with
		{
			Position = new DropPosition(TargetKey: 0, DropPlacementKind.Inside, Level: 1),
		};

		DropRequest beside = Drop(payload, other, insertIndex: 1);

		Assert.IsTrue(new ListDropPolicy<string>().Decide(inside).ExpandTarget);
		Assert.IsFalse(new ListDropPolicy<string>().Decide(beside).ExpandTarget);
	}

	[TestMethod]
	public async Task MoveAsync_MovesItemsByADelta()
	{
		List<string> list = ["a", "b", "c", "d"];
		ListDropPolicy policy = new();

		TransferResult down = await policy.MoveAsync(list, ["b"], delta: 1);

		Assert.AreSequenceEqual(["a", "c", "b", "d"], list);
		Assert.AreEqual(TransferOutcome.Completed, down.Outcome);

		TransferResult up = await policy.MoveAsync(list, ["c", "b"], delta: -1);

		Assert.AreSequenceEqual(["c", "b", "a", "d"], list);
		Assert.AreEqual(TransferOutcome.Completed, up.Outcome);
	}

	[TestMethod]
	public async Task MoveAsync_AtBothEndsOfTheList_ChangesNothing()
	{
		List<string> list = ["a", "b", "c"];
		ListDropPolicy policy = new();

		TransferResult up = await policy.MoveAsync(list, ["a"], delta: -1);
		TransferResult down = await policy.MoveAsync(list, ["c"], delta: 1);

		Assert.AreEqual(TransferOutcome.Canceled, up.Outcome);
		Assert.AreEqual(TransferOutcome.Canceled, down.Outcome);

		Assert.AreSequenceEqual(["a", "b", "c"], list);
	}

	[TestMethod]
	public async Task MoveAsync_OfAnItemTheListLacksOrByNoPlaces_ChangesNothing()
	{
		List<string> list = ["a", "b"];
		ListDropPolicy policy = new();

		Assert.AreEqual(TransferOutcome.Canceled, (await policy.MoveAsync(list, ["zzz"], delta: 1)).Outcome);
		Assert.AreEqual(TransferOutcome.Canceled, (await policy.MoveAsync(list, ["a"], delta: 0)).Outcome);

		Assert.AreSequenceEqual(["a", "b"], list);
	}

	[TestMethod]
	public async Task MoveAsync_OfATypedPolicy_RunsThroughTheSameDecision()
	{
		ObservableCollection<string> list = ["a", "b", "c"];

		TransferResult result = await new ListDropPolicy<string>().MoveAsync(list, ["a"], delta: 2);

		Assert.AreSequenceEqual(["b", "c", "a"], list);
		Assert.AreEqual(TransferOutcome.Completed, result.Outcome);
	}

	[TestMethod]
	public void CreateMove_NamesTheNeighborByItsIndex_AsIfTheItemsWereDroppedBesideIt()
	{
		List<string> list = ["a", "b", "c", "d"];

		DropRequest down = DropRequest.CreateMove(list, ["b"], delta: 1)!;

		Assert.AreEqual(DropPlacementKind.After, down.Position.Placement);
		Assert.AreEqual(2, down.Position.TargetKey);
		Assert.AreEqual("c", down.TargetItem);
		Assert.AreEqual(3, down.InsertIndex);
		Assert.AreSame(list, down.TargetList);
		Assert.AreSame(list, down.Payload.Session!.Origin);
		Assert.IsTrue(down.IsFromTarget);

		DropRequest up = DropRequest.CreateMove(list, ["c", "d"], delta: -1)!;

		Assert.AreEqual(DropPlacementKind.Before, up.Position.Placement);
		Assert.AreEqual(1, up.Position.TargetKey);
		Assert.AreEqual(1, up.InsertIndex);
	}

	[TestMethod]
	public void CreateMove_OfAnItemTheListLacksOrByNoPlaces_ReturnsNull()
	{
		List<string> list = ["a", "b"];

		Assert.IsNull(DropRequest.CreateMove(list, ["zzz"], delta: 1));
		Assert.IsNull(DropRequest.CreateMove(list, ["a"], delta: 0));
		Assert.IsNull(DropRequest.CreateMove(list, [], delta: 1));
	}

	[TestMethod]
	public void CreateMove_RejectsMissingArguments()
	{
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = DropRequest.CreateMove(list: null!, ["a"], delta: 1));
		Assert.ThrowsExactly<ArgumentNullException>(() => _ = DropRequest.CreateMove(new List<string> { "a" }, items: null!, delta: 1));

		Assert.ThrowsExactly<ArgumentNullException>(() =>
			_ = DropRequest.CreateMove(list: new List<string> { "a" }, items: ["a"], delta: 1, sourceKind: null!)
		);
	}

	[TestMethod]
	public async Task MoveAsync_ThroughAPolicyThatRefuses_ChangesNothing()
	{
		List<string> list = ["a", "b", "c"];

		TransferResult result = await ListDropKernel.MoveAsync(
			policy: new RefusingPolicy(),
			list,
			items: ["a"],
			delta: 1,
			cancellationToken: CancellationToken.None
		);

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.AreSequenceEqual(["a", "b", "c"], list);
	}

	[TestMethod]
	public async Task DropAsync_WithACanceledToken_ReportsCanceledBeforeChangingTheList()
	{
		List<string> list = ["a", "b", "c"];
		ListDropPolicy policy = new();
		DropRequest request = Drop(Dragging(list, items: "a"), list, insertIndex: 3);

		DropDecision decision = policy.Decide(request);

		TransferResult result = await policy.DropAsync(request, decision, new CancellationToken(canceled: true));

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.AreSequenceEqual(["a", "b", "c"], list);
	}

	[TestMethod]
	public async Task DropAsync_OfThePolicyForListsOfDifferentTypes_WithACanceledToken_ReportsCanceledBeforeChangingTheList()
	{
		List<string> origin = ["a", "b"];
		System.Collections.ObjectModel.ObservableCollection<string> target = ["x"];
		ListDropPolicy<string> policy = new();
		DropRequest request = Drop(Dragging(origin, items: "a"), target, insertIndex: 1);

		DropDecision decision = policy.Decide(request);

		Assert.IsTrue(decision.IsAccepted);

		TransferResult result = await policy.DropAsync(request, decision, new CancellationToken(canceled: true));

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.AreSequenceEqual(["x"], target);
		Assert.AreSequenceEqual(["a", "b"], origin);
	}

	[TestMethod]
	public async Task MoveAsync_WithACanceledToken_ReportsCanceledAndLeavesTheList()
	{
		List<string> list = ["a", "b", "c"];

		TransferResult result = await new ListDropPolicy().MoveAsync(list, ["a"], delta: 1, new CancellationToken(canceled: true));

		Assert.AreEqual(TransferOutcome.Canceled, result.Outcome);
		Assert.AreSequenceEqual(["a", "b", "c"], list);
	}

	[TestMethod]
	public void TheSourcePolicy_DragsWhatTheControlFoundAndOffersACopyOnlyWhereItemsClone()
	{
		ListDragSourcePolicy moveOnly = new("rows");
		ListDragSourcePolicy withClone = new(options: ListDropOptions.Default with { CloneItem = item => item });

		DragSourceRequest request = new("list", ["a", "b"]);

		Assert.AreEqual("rows", moveOnly.SourceKind);
		Assert.AreSame(request.Items, moveOnly.GetItems(request));
		Assert.AreEqual(TransferEffects.Move, moveOnly.GetAllowedEffects(request.Items));
		Assert.AreEqual(Both, withClone.GetAllowedEffects(request.Items));
		Assert.IsNull(moveOnly.GetDragLabel(request.Items));
		Assert.IsEmpty(moveOnly.GetFilePaths(request.Items));
	}

	[TestMethod]
	public async Task AReorderOfOneOfTwoEqualItems_MovesTheItemTheSourceNamed()
	{
		Step first = new("a");
		Step second = new("a");

		List<Step> list = [first, new("b"), new("c"), second];

		DragPayload payload = DraggingEqual(list, items: [second], originIndexes: [3]);

		_ = await RunAsync(new ListDropPolicy(), Drop(payload, list, insertIndex: 2));

		Assert.AreSame(first, list[0]);
		Assert.AreSame(second, list[2]);
		Assert.AreSequenceEqual(["a", "b", "a", "c"], [.. list.Select(step => step.Name)]);
	}

	[TestMethod]
	public async Task AReorderAfterAnEqualItemLeftTheList_MovesTheItemTheSourceNamed_NotTheEqualOneAtItsOldIndex()
	{
		Step first = new("a");
		Step second = new("a");
		Step third = new("a");

		List<Step> list = [first, second, third];

		DragPayload payload = DraggingEqual(list, items: [second], originIndexes: [1]);

		// The list changed during the drag, so the index that the source named holds the equal item behind the one that was dragged.
		list.RemoveAt(0);

		_ = await RunAsync(new ListDropPolicy(), Drop(payload, list, insertIndex: 2));

		Assert.AreSame(third, list[0]);
		Assert.AreSame(second, list[1]);
	}

	[TestMethod]
	public async Task AMoveOutOfOneOfTwoEqualItems_RemovesTheItemTheSourceNamedFromTheOrigin()
	{
		Step first = new("a");
		Step second = new("a");

		List<Step> origin = [first, second];
		List<Step> target = [];

		DragPayload payload = DraggingEqual(origin, items: [second], originIndexes: [1]);

		_ = await RunAsync(new ListDropPolicy(), Drop(payload, target, insertIndex: 0, allowed: TransferEffects.Move));

		Assert.AreSame(first, origin.Single());
		Assert.AreSame(second, target.Single());
	}

	[TestMethod]
	public async Task OriginIndexesThatTheOriginNoLongerHolds_FallBackToTheLookupByValue()
	{
		List<string> list = ["a", "b", "c", "d"];
		DragHub hub = new();

		SystemDragRequest request = new DragSourceCoordinator(hub, new ListDragSourcePolicy()).StartDrag(
			source: "list",
			items: ["d"],
			itemType: typeof(string),
			firstItemLabel: "d",
			keys: null,
			origin: list,
			originIndexes: [0]
		)!;

		_ = await RunAsync(new ListDropPolicy(), Drop(hub.ReadPayload(request.DescriptorText, [], null), list, insertIndex: 1));

		Assert.AreSequenceEqual(["a", "d", "b", "c"], list);
	}

	[TestMethod]
	public void CreateMove_WithTheIndexesOfTheItems_NamesTheNeighborOfTheItemAtThatIndex()
	{
		Step first = new("a");
		Step second = new("a");

		List<Step> list = [first, new("b"), new("c"), second];

		DropRequest request = DropRequest.CreateMove(list, items: [second], delta: -1, itemIndexes: [3])!;

		Assert.AreEqual(2, request.Position.TargetKey);
		Assert.AreEqual(2, request.InsertIndex);
		Assert.AreSequenceEqual([3], [.. request.Payload.Session!.OriginIndexes!]);
	}

	[TestMethod]
	public void Begin_KeepsTheOriginIndexesOnlyWhileThePolicyDragsTheItemsAsFound()
	{
		DragHub hub = new();

		SystemDragRequest asFound = new DragSourceCoordinator(hub, new ListDragSourcePolicy()).StartDrag(
			source: "list",
			items: ["x", "y"],
			itemType: typeof(string),
			firstItemLabel: "x",
			keys: null,
			origin: new List<string>(),
			originIndexes: [2, 5]
		)!;

		Assert.AreSequenceEqual([2, 5], [.. asFound.Session.OriginIndexes!]);

		DragHub other = new();

		SystemDragRequest replaced = new DragSourceCoordinator(other, new ReplacingSourcePolicy()).StartDrag(
			source: "list",
			items: ["x", "y"],
			itemType: typeof(string),
			firstItemLabel: "x",
			keys: null,
			origin: new List<string>(),
			originIndexes: [2, 5]
		)!;

		Assert.IsNull(replaced.Session.OriginIndexes);
	}

	private sealed record Step(string Name);

	private static DragPayload DraggingEqual(IList origin, IReadOnlyList<object> items, IReadOnlyList<int> originIndexes)
	{
		DragHub hub = new();

		SystemDragRequest request = new DragSourceCoordinator(hub, new ListDragSourcePolicy("things")).StartDrag(
			source: "list",
			items,
			itemType: typeof(Step),
			firstItemLabel: "first",
			keys: null,
			origin,
			originIndexes
		)!;

		return hub.ReadPayload(request.DescriptorText, [], null);
	}

	private sealed class ReplacingSourcePolicy : IDragSourcePolicy
	{
		public string SourceKind => "things";

		public IReadOnlyList<object> GetItems(DragSourceRequest request) => [.. request.Items];

		public TransferEffects GetAllowedEffects(IReadOnlyList<object> items) => TransferEffects.Move;

		public string? GetDragLabel(IReadOnlyList<object> items) => null;

		public IReadOnlyList<string> GetFilePaths(IReadOnlyList<object> items) => [];

		public void OnDragCompleted(DragSession session, TransferResult result) { }
	}

	private sealed class RefusingPolicy : IDropPolicy
	{
		public DropDecision Decide(DropRequest request) => DropDecision.Reject();

		public Task<TransferResult> DropAsync(DropRequest request, DropDecision decision, CancellationToken cancellationToken) =>
			throw new InvalidOperationException("A refused drop is never carried out.");
	}
}
