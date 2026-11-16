namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// A source over delegates, for a host whose items live in memory: a list, a tree of objects, a model.
/// </summary>
/// <typeparam name="TItem">The type of the items.</typeparam>
/// <typeparam name="TKey">The type of the key of an item.</typeparam>
/// <remarks>
/// The delegates run on the controller's thread and may be called again after <see cref="RaiseItemsChanged"/>.
/// A host reports every change of its data through <see cref="RaiseItemsChanged"/>, because the source cannot see
/// a change of a model it does not own.
/// </remarks>
public sealed class DelegateTreeListSource<TItem, TKey> : ITreeListSource<TItem, TKey>
	where TKey : notnull
{
	private readonly Func<TItem, TKey> _getKey;
	private readonly Func<IReadOnlyList<TItem>> _getRoots;
	private readonly Func<TItem, IReadOnlyList<TItem>>? _getChildren;

	/// <summary>Creates a source whose items may have children.</summary>
	/// <param name="getKey">The function that returns the key of an item.</param>
	/// <param name="getRoots">The function that returns the items at the top level.</param>
	/// <param name="getChildren">
	/// The function that returns the children of an item, or <see langword="null"/> for a flat list.
	/// </param>
	/// <param name="keyComparer">
	/// The comparer of the keys, or <see langword="null"/> for the default comparer of the key type.
	/// </param>
	public DelegateTreeListSource(
		Func<TItem, TKey> getKey,
		Func<IReadOnlyList<TItem>> getRoots,
		Func<TItem, IReadOnlyList<TItem>>? getChildren = null,
		IEqualityComparer<TKey>? keyComparer = null
	)
	{
		ArgumentNullException.ThrowIfNull(getKey);
		ArgumentNullException.ThrowIfNull(getRoots);

		_getKey = getKey;
		_getRoots = getRoots;
		_getChildren = getChildren;

		KeyComparer = keyComparer ?? EqualityComparer<TKey>.Default;
	}

	/// <inheritdoc/>
	public IEqualityComparer<TKey> KeyComparer { get; }

	/// <inheritdoc/>
	public event EventHandler<ItemsChangedEventArgs<TKey>>? ItemsChanged;

	/// <inheritdoc/>
	public TKey GetKey(TItem item) => _getKey(item);

	/// <inheritdoc/>
	public IReadOnlyList<TItem> GetRoots() => _getRoots();

	/// <inheritdoc/>
	public bool HasChildren(TItem item) => _getChildren is not null && _getChildren(item).Count > 0;

	/// <inheritdoc/>
	public bool TryGetChildren(TItem item, out IReadOnlyList<TItem> children)
	{
		children = _getChildren is null ? [] : _getChildren(item);
		return true;
	}

	/// <inheritdoc/>
	public ValueTask<IReadOnlyList<TItem>> GetChildrenAsync(TItem item, CancellationToken cancellationToken)
	{
		_ = TryGetChildren(item, out IReadOnlyList<TItem> children);
		return new ValueTask<IReadOnlyList<TItem>>(children);
	}

	/// <summary>Tells the controller that the data changed.</summary>
	/// <param name="change">What changed.</param>
	public void RaiseItemsChanged(ItemsChangedEventArgs<TKey> change)
	{
		ArgumentNullException.ThrowIfNull(change);
		ItemsChanged?.Invoke(this, change);
	}
}
