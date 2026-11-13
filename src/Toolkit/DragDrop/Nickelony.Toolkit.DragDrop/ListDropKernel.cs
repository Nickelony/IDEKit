using System.Collections;

namespace Nickelony.Toolkit.DragDrop;

/// <summary>
/// The work of the list policies on plain lists: the effect of a drop, the reorder inside one list and the transfer between two lists.
/// </summary>
/// <remarks>
/// The members change a list on the thread that calls them, and name no engine type, so a test drives them without a window.
/// </remarks>
internal static class ListDropKernel
{
	/// <summary>Decides a drop on a list for items that the caller found acceptable.</summary>
	/// <param name="options">The hooks and the keys of the policy.</param>
	/// <param name="request">The request of the target.</param>
	/// <param name="target">The list that receives the items.</param>
	/// <param name="items">The dragged items in visual order.</param>
	/// <param name="origin">The list the items come from, or <see langword="null"/> when the source names none.</param>
	internal static DropDecision Decide(ListDropOptions options, DropRequest request, IList target, IReadOnlyList<object> items, IList? origin)
	{
		if (ReferenceEquals(origin, target))
		{
			int[] indexes = GetIndexes(target, items);

			if (indexes.Length != items.Count || DropIndexOperations.IsNoOp(GetInsertIndex(request, target), indexes))
				return DropDecision.Reject();

			return (request.AllowedEffects & TransferEffects.Move) == TransferEffects.None ? DropDecision.Reject() : DropDecision.Accept(TransferEffects.Move);
		}

		TransferEffects allowed = request.AllowedEffects & (TransferEffects.Move | TransferEffects.Copy);

		if (options.CloneItem is null)
			allowed &= ~TransferEffects.Copy;

		TransferEffects effect = TransferEffectOperations.Choose(allowed, modifiers: request.Modifiers, preferred: TransferEffects.Move, options: options.Drag);
		return effect == TransferEffects.None ? DropDecision.Reject() : DropDecision.Accept(effect);
	}

	/// <summary>Carries out an accepted drop on a list.</summary>
	/// <param name="options">The hooks of the policy.</param>
	/// <param name="request">The request that the decision accepted.</param>
	/// <param name="decision">The accepted decision.</param>
	/// <param name="target">The list that receives the items.</param>
	/// <param name="items">The dragged items in visual order.</param>
	/// <param name="origin">The list the items come from, or <see langword="null"/> when the source names none.</param>
	internal static TransferResult Drop(
		ListDropOptions options,
		DropRequest request,
		DropDecision decision,
		IList target,
		IReadOnlyList<object> items,
		IList? origin
	)
	{
		int insertIndex = GetInsertIndex(request, target);

		if (ReferenceEquals(origin, target))
			return Reorder(options, list: target, items, insertIndex);

		object[] arriving = decision.Effect == TransferEffects.Copy && options.CloneItem is { } clone ? [.. items.Select(clone)] : [.. items];

		for (int index = 0; index < arriving.Length; index++)
			options.Insert(target, insertIndex + index, arriving[index]);

		// The items arrived before they leave their origin, so a failure in between loses none of them. A move reported by another application
		// has no origin here, and its source removes the originals once the drop reports the move.
		if (decision.Effect == TransferEffects.Move && origin is not null)
		{
			foreach (int index in GetIndexes(origin, items).Reverse())
				options.Remove(origin, index);
		}

		return TransferResult.Completed(decision.Effect, [.. arriving]);
	}

	/// <summary>Moves items of a list by an offset through the decision and the work of a policy.</summary>
	/// <param name="policy">The policy that decides and carries out the move.</param>
	/// <param name="list">The list that holds the items.</param>
	/// <param name="items">The items to move.</param>
	/// <param name="offset">How many places to move them: negative toward the start, positive toward the end.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>What the move did; a canceled result when the items cannot move that way or the policy refuses.</returns>
	internal static Task<TransferResult> MoveAsync(IDropPolicy policy, IList list, IReadOnlyList<object> items, int offset, CancellationToken cancellationToken)
	{
		DropRequest? request = CreateMoveRequest(list, items, offset, sourceKind: "items");

		if (request is null)
			return Task.FromResult(TransferResult.Canceled());

		DropDecision decision = policy.Decide(request);
		return decision.IsAccepted ? policy.DropAsync(request, decision, cancellationToken) : Task.FromResult(TransferResult.Canceled());
	}

	/// <summary>Builds the request of a move by an offset, as if the user dropped the items beside the neighbor that the offset names.</summary>
	/// <param name="list">The list that holds the items.</param>
	/// <param name="items">The items to move.</param>
	/// <param name="offset">How many places to move them: negative toward the start, positive toward the end.</param>
	/// <param name="sourceKind">The kind of the items, for the session of the request.</param>
	/// <returns>The request, or <see langword="null"/> when the items are not all in the list or the offset is zero.</returns>
	internal static DropRequest? CreateMoveRequest(IList list, IReadOnlyList<object> items, int offset, string sourceKind)
	{
		int[] indexes = GetIndexes(list, items);

		if (indexes.Length == 0 || indexes.Length != items.Count || offset == 0)
			return null;

		int neighbor = Math.Clamp(offset < 0 ? indexes[0] + offset : indexes[^1] + offset, 0, list.Count - 1);
		bool before = offset < 0;

		DragSession session = new(
			sourceId: Guid.NewGuid(),
			sourceKind,
			itemType: items[0].GetType(),
			items: [.. items],
			keys: [.. items],
			allowedEffects: TransferEffects.Move,
			label: string.Empty,
			filePaths: [],
			origin: list,
			completed: null
		);

		return new DropRequest(
			Payload: new DragPayload(session, foreign: null, files: [], text: null),
			Position: new DropPosition(list[neighbor], before ? DropPlacementKind.Before : DropPlacementKind.After, Level: 0),
			Modifiers: InputModifiers.None,
			AllowedEffects: TransferEffects.Move
		)
		{
			TargetItem = list[neighbor],
			TargetList = list,
			InsertIndex = before ? neighbor : neighbor + 1,
			IsSameTarget = true,
		};
	}

	private static TransferResult Reorder(ListDropOptions options, IList list, IReadOnlyList<object> items, int insertIndex)
	{
		int[] indexes = GetIndexes(list, items);

		if (indexes.Length != items.Count || DropIndexOperations.IsNoOp(insertIndex, indexes))
			return TransferResult.Canceled();

		object[] moved = [.. indexes.Select(index => list[index]).OfType<object>()];
		int at = DropIndexOperations.GetInsertionIndex(insertIndex, indexes);

		if (moved.Length == 1 && options.Move is { } move)
		{
			move(list, indexes[0], at);
		}
		else
		{
			foreach (int index in indexes.Reverse())
				options.Remove(list, index);

			for (int index = 0; index < moved.Length; index++)
				options.Insert(list, at + index, moved[index]);
		}

		return TransferResult.Completed(TransferEffects.Move, [.. moved]);
	}

	// The indexes of the items in a list in ascending order, one for each distinct item that the list holds.
	private static int[] GetIndexes(IList list, IReadOnlyList<object> items) =>
		[.. items.Select(list.IndexOf).Where(index => index >= 0).Distinct().Order()];

	private static int GetInsertIndex(DropRequest request, IList target) =>
		request.InsertIndex < 0 ? target.Count : Math.Min(request.InsertIndex, target.Count);
}
