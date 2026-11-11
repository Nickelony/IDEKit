namespace Nickelony.Toolkit.TreeList;

/// <summary>
/// The selected keys, the anchor of a range and the focused key; it knows no rows, so the controller turns a range of rows into keys.
/// </summary>
internal sealed class TreeListSelectionTracker<TKey>
	where TKey : notnull
{
	private readonly HashSet<TKey> _selected;
	private readonly IEqualityComparer<TKey> _comparer;

	private TKey? _anchor;
	private TKey? _focus;

	internal TreeListSelectionTracker(IEqualityComparer<TKey> comparer)
	{
		_comparer = comparer;
		_selected = new HashSet<TKey>(comparer);
	}

	internal int Count => _selected.Count;

	internal IEnumerable<TKey> Keys => _selected;

	internal bool HasAnchor { get; private set; }

	internal bool HasFocus { get; private set; }

	internal TKey? Anchor => _anchor;

	internal TKey? Focus => _focus;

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
		_anchor = key;
		HasAnchor = true;
	}

	internal void SetFocus(TKey key)
	{
		_focus = key;
		HasFocus = true;
	}

	internal void ClearFocus()
	{
		_focus = default;
		HasFocus = false;
	}

	internal void ClearAnchor()
	{
		_anchor = default;
		HasAnchor = false;
	}

	internal bool IsFocus(TKey key) => HasFocus && _focus is { } focus && _comparer.Equals(focus, key);

	internal bool IsAnchor(TKey key) => HasAnchor && _anchor is { } anchor && _comparer.Equals(anchor, key);

	/// <summary>Moves the selection, the anchor and the focus to the keys that a map gives, which maps a key that did not change to itself.</summary>
	internal void Rekey(Func<TKey, TKey> map)
	{
		TKey[] mapped = [.. _selected.Select(map)];

		_selected.Clear();
		_selected.UnionWith(mapped);

		if (HasAnchor && _anchor is { } anchor)
			SetAnchor(map(anchor));

		if (HasFocus && _focus is { } focus)
			SetFocus(map(focus));
	}
}
