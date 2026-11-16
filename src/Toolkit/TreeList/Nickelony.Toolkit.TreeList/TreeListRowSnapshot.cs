namespace Nickelony.Toolkit.TreeList;

/// <summary>What the controller knows of one item row, with the typed item and key.</summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <param name="Index">The zero-based index of the row.</param>
/// <param name="Item">The item of the row.</param>
/// <param name="Key">The key of the item.</param>
/// <param name="Depth">The number of ancestors.</param>
/// <param name="Descriptor">What the row shows.</param>
public sealed record TreeListRowSnapshot<TItem, TKey>(int Index, TItem Item, TKey Key, int Depth, TreeListItemDescriptor Descriptor)
	where TKey : notnull
{
	/// <summary>Whether the item has a parent item; a top-level item has none.</summary>
	public bool HasParent { get; init; }

	/// <summary>
	/// The key of the parent item; meaningful when <see cref="HasParent"/> is <see langword="true"/>.
	/// </summary>
	public TKey? ParentKey { get; init; }

	/// <summary>Whether the row shows an expander.</summary>
	public bool IsExpandable { get; init; }

	/// <summary>Whether the row is expanded.</summary>
	public bool IsExpanded { get; init; }

	/// <summary>
	/// Whether the item can take a drop inside it: its descriptor says it is a container, or it has children.
	/// </summary>
	public bool IsContainer => Descriptor.IsContainer || IsExpandable;
}
