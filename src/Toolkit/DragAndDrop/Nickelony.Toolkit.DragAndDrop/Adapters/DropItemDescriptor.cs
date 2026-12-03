namespace Nickelony.Toolkit.DragAndDrop.Adapters;

/// <summary>What the zone calculator and the coordinator need to know of the item under the pointer.</summary>
/// <param name="Key">The key of the item.</param>
/// <param name="Depth">The number of ancestors.</param>
/// <param name="IsContainer">Whether the item can hold items.</param>
/// <param name="IsExpanded">Whether the item shows its children.</param>
public sealed record DropItemDescriptor(object Key, int Depth, bool IsContainer, bool IsExpanded)
{
	/// <summary>Whether the item shows an expander, so hovering it can expand it.</summary>
	public bool IsExpandable { get; init; }

	/// <summary>Whether the item has a parent item; a top-level item has none.</summary>
	public bool HasParent { get; init; }

	/// <summary>
	/// The key of the parent item; meaningful when <see cref="HasParent"/> is <see langword="true"/>.
	/// </summary>
	public object? ParentKey { get; init; }

	/// <summary>
	/// The ancestors whose subtree ends with this item, the nearest first, which a drop after this item
	/// can land beside.
	/// </summary>
	public IReadOnlyList<(object Key, int Depth)> EndingAncestors { get; init; } = [];
}
