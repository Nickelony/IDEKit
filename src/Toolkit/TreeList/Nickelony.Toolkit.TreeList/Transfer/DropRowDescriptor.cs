namespace Nickelony.Toolkit.TreeList;

/// <summary>What the zone calculator needs to know of the row under the pointer.</summary>
/// <param name="Key">The key of the row's item.</param>
/// <param name="Depth">The number of ancestors.</param>
/// <param name="IsContainer">Whether the row can hold items.</param>
/// <param name="IsExpanded">Whether the row shows its children.</param>
internal sealed record DropRowDescriptor(object Key, int Depth, bool IsContainer, bool IsExpanded)
{
	/// <summary>Whether the item has a parent item; a top-level item has none.</summary>
	internal bool HasParent { get; init; }

	/// <summary>The key of the parent item; meaningful when <see cref="HasParent"/> is <see langword="true"/>.</summary>
	internal object? ParentKey { get; init; }

	/// <summary>The ancestors whose subtree ends with this row, the nearest first, which a drop after this row can land beside.</summary>
	internal IReadOnlyList<(object Key, int Depth)> ClosedAncestors { get; init; } = [];
}
