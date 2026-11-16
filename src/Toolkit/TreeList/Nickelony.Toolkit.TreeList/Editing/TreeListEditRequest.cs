namespace Nickelony.Toolkit.TreeList;

/// <summary>What a host validates or commits when the user finishes typing a name.</summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <param name="Kind">Whether the name renames an item or creates one.</param>
/// <param name="Text">The typed name.</param>
public sealed record TreeListEditRequest<TItem, TKey>(TreeListEditKind Kind, string Text)
	where TKey : notnull
{
	/// <summary>
	/// Whether <see cref="Item"/> and <see cref="Key"/> are set; a creation at the top level has no parent item.
	/// </summary>
	public bool HasItem { get; init; }

	/// <summary>The item that is renamed, or the parent of the new item.</summary>
	public TItem? Item { get; init; }

	/// <summary>The key of <see cref="Item"/>.</summary>
	public TKey? Key { get; init; }

	/// <summary>For a creation, whether the new item is a container such as a folder.</summary>
	public bool IsContainer { get; init; }
}
