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

	/// <summary>
	/// The item that is renamed, or the parent of the new item; <see langword="default"/> when <see cref="HasItem"/> is
	/// <see langword="false"/> (a creation at the top level).
	/// </summary>
	/// <remarks>
	/// The value is <see langword="default"/> and not <see langword="null"/>, because <typeparamref name="TItem"/> and
	/// <typeparamref name="TKey"/> may be value types.
	/// </remarks>
	public TItem? Item { get; init; }

	/// <summary>
	/// The key of <see cref="Item"/>; <see langword="default"/> when <see cref="HasItem"/> is <see langword="false"/>.
	/// </summary>
	public TKey? Key { get; init; }

	/// <summary>For a creation, whether the new item is a container such as a folder.</summary>
	public bool IsContainer { get; init; }
}
