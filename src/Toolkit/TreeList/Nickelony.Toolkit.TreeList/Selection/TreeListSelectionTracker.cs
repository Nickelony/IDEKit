namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The selected keys, the anchor of a range and the current key; it knows no rows, so the controller turns a range
/// of rows into keys.
/// </summary>
internal sealed class TreeListSelectionTracker<TKey>
	where TKey : notnull
{
	private readonly HashSet<TKey> _selected;
	private readonly IEqualityComparer<TKey> _comparer;

	internal TreeListSelectionTracker(IEqualityComparer<TKey> comparer)
	{
		_comparer = comparer;
		_selected = new HashSet<TKey>(comparer);
	}

	internal int Count => _selected.Count;

	internal IEnumerable<TKey> Keys => _selected;

	internal bool HasAnchor { get; private set; }

	internal bool HasCurrent { get; private set; }

	internal TKey? Anchor { get; private set; }

	internal TKey? Current { get; private set; }

	internal bool IsSelected(TKey key) => _selected.Contains(key);

	internal void Clear() => _selected.Clear();

	internal void Select(TKey key, bool additive)
	{
		if (!additive)
			_selected.Clear();

		_ = _selected.Add(key);
	}

	internal void Toggle(TKey key)
	{
		if (!_selected.Remove(key))
			_ = _selected.Add(key);
	}

	internal void SelectRange(IEnumerable<TKey> keys, bool additive)
	{
		if (!additive)
			_selected.Clear();

		_selected.UnionWith(keys);
	}

	internal bool Remove(TKey key) => _selected.Remove(key);

	internal void SetAnchor(TKey key)
	{
		Anchor = key;
		HasAnchor = true;
	}

	internal void SetCurrent(TKey key)
	{
		Current = key;
		HasCurrent = true;
	}

	internal void ClearCurrent()
	{
		Current = default;
		HasCurrent = false;
	}

	internal void ClearAnchor()
	{
		Anchor = default;
		HasAnchor = false;
	}

	internal bool IsCurrent(TKey key) => HasCurrent && Current is { } current && _comparer.Equals(current, key);

	internal bool IsAnchor(TKey key) => HasAnchor && Anchor is { } anchor && _comparer.Equals(anchor, key);

	/// <summary>
	/// Moves the selection, the anchor and the current key to the keys that a map gives, which maps a key that did not change
	/// to itself.
	/// </summary>
	internal void Rekey(Func<TKey, TKey> map)
	{
		TKey[] mapped = [.. _selected.Select(map)];

		_selected.Clear();
		_selected.UnionWith(mapped);

		if (HasAnchor && Anchor is { } anchor)
			SetAnchor(map(anchor));

		if (HasCurrent && Current is { } current)
			SetCurrent(map(current));
	}
}
