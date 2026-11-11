namespace Nickelony.Toolkit.TreeList;

/// <summary>What a tree puts before its policy when the pointer is over it: the payload, the placement and the keys held down.</summary>
/// <typeparam name="TItem">The type of the items of the target tree.</typeparam>
/// <typeparam name="TKey">The type of the key of an item of the target tree.</typeparam>
/// <param name="Payload">What the drag carries.</param>
/// <param name="Position">Where the drop lands.</param>
/// <param name="Modifiers">The modifier keys held down.</param>
/// <param name="AllowedEffects">The effects that both the source and the operating system allow.</param>
public sealed record DropOffer<TItem, TKey>(TreeListDragPayload Payload, DropPosition Position, InputModifiers Modifiers, TransferEffects AllowedEffects)
	where TKey : notnull
{
	/// <summary>Whether <see cref="TargetItem"/> and <see cref="TargetKey"/> are set; a drop on the top level has no target item.</summary>
	public bool HasTarget { get; init; }

	/// <summary>The item that <see cref="DropPosition.TargetKey"/> names.</summary>
	public TItem? TargetItem { get; init; }

	/// <summary>The key of <see cref="TargetItem"/>.</summary>
	public TKey? TargetKey { get; init; }

	/// <summary>Whether the items come from the tree that they are dropped on.</summary>
	public bool IsSameTree { get; init; }
}
