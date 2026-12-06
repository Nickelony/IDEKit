using System.Collections;
using System.Diagnostics.CodeAnalysis;

namespace Nickelony.Toolkit.DragAndDrop;

/// <summary>
/// What a target puts before its policy when the pointer is over it: the payload, the place and the keys held down.
/// </summary>
/// <param name="Payload">What the drag carries.</param>
/// <param name="Position">Where the drop lands.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="AllowedEffects">The effects that both the source and the operating system allow.</param>
/// <remarks>
/// The coordinator builds a request only when the position, the modifiers or the session changed, so a policy is asked
/// once for each place. The record compares <see cref="TargetList"/> by reference.
/// </remarks>
public sealed record DropRequest(DragPayload Payload, DropPosition Position, InputModifiers Modifiers, TransferEffects AllowedEffects)
{
	/// <summary>The horizontal position of the pointer relative to the target, in device-independent units.</summary>
	public double PointerX { get; init; }

	/// <summary>The vertical position of the pointer relative to the target, in device-independent units.</summary>
	public double PointerY { get; init; }

	/// <summary>
	/// The item that <see cref="DropPosition.TargetKey"/> names, or <see langword="null"/> over the top level.
	/// </summary>
	public object? TargetItem { get; init; }

	/// <summary>The list that receives the items, or <see langword="null"/> when the target holds none.</summary>
	public IList? TargetList { get; init; }

	/// <summary>
	/// The index in <see cref="TargetList"/> before the removal of the moved items where the drop lands, or -1.
	/// </summary>
	public int InsertIndex { get; init; } = -1;

	/// <summary>Whether the items come from the control that they are dropped on.</summary>
	public bool IsFromTarget { get; init; }

	/// <summary>
	/// The keys and texts of the control that is dropped on, which a policy reads for the copy and link keys;
	/// defaults to <see cref="DragOptions.Default"/>.
	/// </summary>
	/// <remarks>
	/// The target coordinator fills it from the options of the control, so the control and its policy answer to one
	/// <see cref="DragOptions"/> value.
	/// </remarks>
	public DragOptions Options { get; init; } = DragOptions.Default;

	/// <summary>
	/// Builds the request of a move by a delta, as if the user dropped the items beside the neighbor
	/// that the delta names.
	/// </summary>
	/// <param name="list">The list that holds the items.</param>
	/// <param name="items">The items to move.</param>
	/// <param name="delta">How many places to move them: negative toward the start, positive toward the end.</param>
	/// <param name="sourceKind">The kind of the items, for the session of the request.</param>
	/// <param name="itemIndexes">
	/// The index of each of <paramref name="items"/> in <paramref name="list"/>, or <see langword="null"/> to look
	/// each item up by instance, then by value. A list with equal items needs them, because a lookup by value finds
	/// the first of the equal ones.
	/// </param>
	/// <returns>
	/// The request, or <see langword="null"/> when an item is not in the list or the delta is zero. Its position names
	/// the neighbor by its index, boxed as the key, because two items of a list can be equal.
	/// </returns>
	/// <exception cref="ArgumentNullException">
	/// <paramref name="list"/>, <paramref name="items"/> or <paramref name="sourceKind"/> is <see langword="null"/>.
	/// </exception>
	/// <remarks>
	/// A key can reorder a list through the policy of the target this way, as a drag does.
	/// </remarks>
	public static DropRequest? CreateMove(
		IList list,
		IReadOnlyList<object> items,
		int delta,
		string sourceKind = "items",
		IReadOnlyList<int>? itemIndexes = null
	)
	{
		ArgumentNullException.ThrowIfNull(list);
		ArgumentNullException.ThrowIfNull(items);
		ArgumentNullException.ThrowIfNull(sourceKind);

		int[] indexes = ListDropKernel.GetIndexes(list, items, itemIndexes);

		if (indexes.Length == 0 || indexes.Length != items.Count || delta == 0)
			return null;

		int neighbor = Math.Clamp(delta < 0 ? indexes[0] + delta : indexes[^1] + delta, 0, list.Count - 1);
		bool before = delta < 0;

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
			completed: null,
			originIndexes: itemIndexes is null ? null : [.. itemIndexes]
		);

		return new DropRequest(
			Payload: new DragPayload(session, foreign: null, filePaths: [], text: null),
			Position: new DropPosition(neighbor, before ? DropPlacementKind.Before : DropPlacementKind.After, Level: 0),
			Modifiers: InputModifiers.None,
			AllowedEffects: TransferEffects.Move
		)
		{
			TargetItem = list[neighbor],
			TargetList = list,
			InsertIndex = before ? neighbor : neighbor + 1,
			IsFromTarget = true,
		};
	}

	/// <summary>Returns the target item when it is of a type.</summary>
	/// <typeparam name="TItem">The type of the item the caller expects.</typeparam>
	/// <param name="item">The target item when the call returns <see langword="true"/>.</param>
	/// <returns>
	/// <see langword="true"/> when the target item is of the type; otherwise, <see langword="false"/>.
	/// </returns>
	public bool TryGetTargetItem<TItem>([NotNullWhen(true)] out TItem? item)
	{
		if (TargetItem is TItem typed)
		{
			item = typed;
			return true;
		}

		item = default;
		return false;
	}
}
