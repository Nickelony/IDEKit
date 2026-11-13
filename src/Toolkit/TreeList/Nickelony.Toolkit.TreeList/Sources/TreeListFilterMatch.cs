namespace Nickelony.Toolkit.TreeList;

/// <summary>An item that matches a filter text, with the keys of the items above it.</summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <param name="Key">The key of the item.</param>
/// <param name="AncestorKeys">
/// The keys of the ancestors of the item from the top of the tree down to its parent, which the controller loads in that order;
/// a key that names no row, such as a folder inside a compact row, is skipped.
/// </param>
public sealed record TreeListFilterMatch<TKey>(TKey Key, IReadOnlyList<TKey> AncestorKeys)
	where TKey : notnull;
