namespace Nickelony.Toolkit.TreeList;

/// <summary>The payload of <see cref="ITreeListSource{TItem, TKey}.ItemsChanged"/>.</summary>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
public sealed class ItemsChangedEventArgs<TKey> : EventArgs
	where TKey : notnull
{
	private readonly TKey? _key;
	private readonly TKey? _newKey;

	/// <summary>Creates the report of a change of the whole tree.</summary>
	public ItemsChangedEventArgs() => Kind = TreeListChangeKind.Reset;

	/// <summary>Creates the report of a change of the children of one item.</summary>
	/// <param name="invalidatedKey">The key of the item whose children changed.</param>
	/// <exception cref="ArgumentNullException"><paramref name="invalidatedKey"/> is <see langword="null"/>.</exception>
	public ItemsChangedEventArgs(TKey invalidatedKey)
	{
		if (invalidatedKey is null)
			throw new ArgumentNullException(nameof(invalidatedKey));

		Kind = TreeListChangeKind.Invalidated;
		_key = invalidatedKey;
	}

	/// <summary>Creates the report of an item that got a new key.</summary>
	/// <param name="oldKey">The key the item had.</param>
	/// <param name="newKey">The key the item has now.</param>
	/// <exception cref="ArgumentNullException"><paramref name="oldKey"/> or <paramref name="newKey"/> is <see langword="null"/>.</exception>
	public ItemsChangedEventArgs(TKey oldKey, TKey newKey)
	{
		if (oldKey is null)
			throw new ArgumentNullException(nameof(oldKey));

		if (newKey is null)
			throw new ArgumentNullException(nameof(newKey));

		Kind = TreeListChangeKind.Replaced;

		_key = oldKey;
		_newKey = newKey;
	}

	/// <summary>What changed.</summary>
	public TreeListChangeKind Kind { get; }

	/// <summary>The key of the item whose children changed, or the old key of a replaced item.</summary>
	/// <exception cref="InvalidOperationException">The change is a reset, which names no key.</exception>
	public TKey Key => _key ?? throw new InvalidOperationException("A reset names no key.");

	/// <summary>The new key of a replaced item.</summary>
	/// <exception cref="InvalidOperationException">The change is no replacement.</exception>
	public TKey NewKey => _newKey ?? throw new InvalidOperationException("Only a replacement names a new key.");
}
