using System.Collections;

namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// The work of the list policies on plain lists: the effect of a drop, the reorder inside one list and the transfer
/// between two lists.
/// </summary>
/// <remarks>
/// The members change a list on the thread that calls them, and name no engine type, so a test drives
/// them without a window.
/// </remarks>
internal static class ListDropKernel
{
	/// <summary>Decides a drop on a list for items that the caller found acceptable.</summary>
	/// <param name="options">The hooks and the keys of the policy.</param>
	/// <param name="request">The request of the target.</param>
	/// <param name="target">The list that receives the items.</param>
	/// <param name="items">The dragged items in visual order.</param>
	/// <param name="origin">The list the items come from, or <see langword="null"/> when the source names none.</param>
	/// <param name="originIndexes">
	/// The indexes of the items in the origin, or <see langword="null"/> when the source knows none.
	/// </param>
	internal static DropDecision Decide(
		ListDropOptions options,
		DropRequest request,
		IList target,
		IReadOnlyList<object> items,
		IList? origin,
		IReadOnlyList<int>? originIndexes = null
	)
	{
		if (ReferenceEquals(origin, target))
		{
			int[] indexes = GetIndexes(target, items, originIndexes);

			if (indexes.Length != items.Count || DropIndexOperations.IsNoOp(GetInsertIndex(request, target), indexes))
				return DropDecision.Reject();

			return (request.AllowedEffects & TransferEffects.Move) == TransferEffects.None
				? DropDecision.Reject()
				: Accept(TransferEffects.Move, request);
		}

		TransferEffects allowed = request.AllowedEffects & (TransferEffects.Move | TransferEffects.Copy);

		if (options.CloneItem is null)
			allowed &= ~TransferEffects.Copy;

		TransferEffects effect = TransferEffectResolver.Resolve(
			allowed,
			modifiers: request.Modifiers,
			preferred: TransferEffects.Move,
			options: request.Options
		);

		return effect == TransferEffects.None ? DropDecision.Reject() : Accept(effect, request);
	}

	// A drop inside a node asks the tree to expand it when the pointer rests there, so the user can drop deeper.
	private static DropDecision Accept(TransferEffects effect, DropRequest request)
	{
		return DropDecision.Accept(effect) with { ExpandTarget = request.Position.Placement == DropPlacementKind.Inside };
	}

	/// <summary>Carries out an accepted drop on a list.</summary>
	/// <param name="options">The hooks of the policy.</param>
	/// <param name="request">The request that the decision accepted.</param>
	/// <param name="decision">The accepted decision.</param>
	/// <param name="target">The list that receives the items.</param>
	/// <param name="items">The dragged items in visual order.</param>
	/// <param name="origin">The list the items come from, or <see langword="null"/> when the source names none.</param>
	/// <param name="originIndexes">
	/// The indexes of the items in the origin, or <see langword="null"/> when the source knows none.
	/// </param>
	internal static TransferResult Drop(
		ListDropOptions options,
		DropRequest request,
		DropDecision decision,
		IList target,
		IReadOnlyList<object> items,
		IList? origin,
		IReadOnlyList<int>? originIndexes = null
	)
	{
		int insertIndex = GetInsertIndex(request, target);

		if (ReferenceEquals(origin, target))
			return Reorder(options, list: target, items, insertIndex, originIndexes);

		object[] arriving = decision.Effect == TransferEffects.Copy && options.CloneItem is { } clone ? [.. items.Select(clone)] : [.. items];

		for (int index = 0; index < arriving.Length; index++)
			options.Insert(target, insertIndex + index, arriving[index]);

		// The items arrived before they leave their origin, so a failure in between loses none of them. A session whose source names no list as its
		// origin has no origin here, and that source removes its originals itself once the drop completed.
		if (decision.Effect == TransferEffects.Move && origin is not null)
		{
			foreach (int index in GetIndexes(origin, items, originIndexes).Reverse())
				options.Remove(origin, index);
		}

		return TransferResult.Completed(decision.Effect, [.. arriving]);
	}

	/// <summary>Moves items of a list by a delta through the decision and the work of a policy.</summary>
	/// <param name="policy">The policy that decides and carries out the move.</param>
	/// <param name="list">The list that holds the items.</param>
	/// <param name="items">The items to move.</param>
	/// <param name="delta">How many places to move them: negative toward the start, positive toward the end.</param>
	/// <param name="cancellationToken">A token that can cancel the move.</param>
	/// <returns>
	/// What the move did; a canceled result when nothing moved and nothing failed, because the items cannot move that way
	/// or the policy refuses.
	/// </returns>
	internal static Task<TransferResult> MoveAsync(
		IDropPolicy policy,
		IList list,
		IReadOnlyList<object> items,
		int delta,
		CancellationToken cancellationToken
	)
	{
		var request = DropRequest.CreateMove(list, items, delta);

		if (request is null)
			return Task.FromResult(TransferResult.Canceled());

		DropDecision decision = policy.Decide(request);
		return decision.IsAccepted ? policy.DropAsync(request, decision, cancellationToken) : Task.FromResult(TransferResult.Canceled());
	}

	private static TransferResult Reorder(
		ListDropOptions options,
		IList list,
		IReadOnlyList<object> items,
		int insertIndex,
		IReadOnlyList<int>? originIndexes
	)
	{
		int[] indexes = GetIndexes(list, items, originIndexes);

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

	// The indexes of the items in a list in ascending order. The indexes that the source named win while the list still holds
	// each item there, because a search by value would find the first of two equal items. Without them, each distinct item
	// counts once, at the place of the same instance, and only then at the first place it equals.
	internal static int[] GetIndexes(IList list, IReadOnlyList<object> items, IReadOnlyList<int>? originIndexes = null)
	{
		if (originIndexes is not null && originIndexes.Count == items.Count && AreHeldAt(list, items, originIndexes))
			return [.. originIndexes.Order()];

		return [.. items.Select(item => IndexOf(list, item)).Where(index => index >= 0).Distinct().Order()];
	}

	// An item of a reference type is held where the list holds that instance, because an equal item is another item.
	private static bool IsSameItem(object? held, object item) => item.GetType().IsValueType ? Equals(held, item) : ReferenceEquals(held, item);

	private static int IndexOf(IList list, object item)
	{
		for (int index = 0; index < list.Count; index++)
		{
			if (IsSameItem(list[index], item))
				return index;
		}

		return list.IndexOf(item);
	}

	private static bool AreHeldAt(IList list, IReadOnlyList<object> items, IReadOnlyList<int> indexes)
	{
		HashSet<int> seen = [];

		for (int position = 0; position < indexes.Count; position++)
		{
			int index = indexes[position];

			if (index < 0 || index >= list.Count || !seen.Add(index) || !IsSameItem(list[index], items[position]))
				return false;
		}

		return true;
	}

	private static int GetInsertIndex(DropRequest request, IList target) =>
		request.InsertIndex < 0 ? target.Count : Math.Min(request.InsertIndex, target.Count);
}
